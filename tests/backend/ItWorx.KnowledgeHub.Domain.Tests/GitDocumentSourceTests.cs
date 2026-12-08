using ItWorx.KnowledgeHub.Domain.Knowledge;
using ItWorx.KnowledgeHub.Domain.Sources;

namespace ItWorx.KnowledgeHub.Domain.Tests;

public sealed class GitDocumentSourceTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 27, 9, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("README.md", "README.md", true)]
    [InlineData("README.md", "docs/README.md", false)]
    [InlineData("docs/**/*.md", "docs/a.md", true)]
    [InlineData("docs/**/*.md", "docs/adr/ADR-001.md", true)]
    [InlineData("docs/**/*.md", "src/docs/a.md", false)]
    [InlineData("**/*.md", "a/b/c/d.md", true)]
    [InlineData("**/*.md", "top.md", true)]
    [InlineData("docs/ADR-0??.md", "docs/ADR-042.md", true)]
    [InlineData("docs/ADR-0??.md", "docs/ADR-0420.md", false)]
    [InlineData("docs/*.md", "docs/sub/a.md", false)]
    public void Glob_patterns_match_repository_paths(string pattern, string path, bool expected) =>
        Assert.Equal(expected, GlobPattern.IsMatch(pattern, path));

    [Fact]
    public void A_source_selects_only_markdown_files_that_match_a_pattern()
    {
        var source = GitDocumentSource.Create(Guid.NewGuid(), " Jens/wiki ", null, null, Guid.NewGuid(), Now);

        Assert.Equal("Jens/wiki", source.Repository);
        Assert.Equal("gitea:jens:wiki", source.SourceKey);
        Assert.True(source.Includes("README.md"));
        Assert.True(source.Includes("docs/runbooks/back-up.md"));
        Assert.False(source.Includes("docs/runbooks/back-up.markdown"));
        var everything = GitDocumentSource.Create(Guid.NewGuid(), "a/b", null, ["docs/**"], Guid.NewGuid(), Now);
        Assert.True(everything.Includes("docs/runbooks/back-up.markdown"));
        Assert.False(everything.Includes("docs/runbooks/schema.png"));
        Assert.False(source.Includes("docs/diagram.png"));
        Assert.False(source.Includes("src/README.md"));
    }

    [Theory]
    [InlineData("geen-slash")]
    [InlineData("a/b/c")]
    [InlineData("../etc")]
    [InlineData("eigenaar/na am")]
    public void Invalid_repositories_are_refused(string repository) =>
        Assert.Throws<ArgumentException>(() => GitDocumentSource.Create(Guid.NewGuid(), repository, null, null, Guid.NewGuid(), Now));

    [Theory]
    [InlineData("/etc/*.md")]
    [InlineData("docs/../../secret.md")]
    public void Escaping_patterns_are_refused(string pattern) =>
        Assert.Throws<ArgumentException>(() => GitDocumentSource.Create(Guid.NewGuid(), "a/b", null, [pattern], Guid.NewGuid(), Now));

    [Fact]
    public void A_failed_sync_keeps_the_last_good_commit()
    {
        var source = GitDocumentSource.Create(Guid.NewGuid(), "a/b", "main", null, Guid.NewGuid(), Now);
        source.RecordSync(GitSyncStatus.Succeeded, "main", "abc", null, "{}", Now);
        source.RecordSync(GitSyncStatus.Failed, null, null, "unavailable", "{}", Now.AddHours(1));

        Assert.Equal("abc", source.LastCommitSha);
        Assert.Equal(GitSyncStatus.Failed, source.LastStatus);
        Assert.Equal("unavailable", source.LastErrorCode);
    }

    [Fact]
    public void After_gitea_was_unreachable_retries_follow_15m_30m_1h_2h_then_stop()
    {
        var source = GitDocumentSource.Create(Guid.NewGuid(), "a/b", "main", null, Guid.NewGuid(), Now);
        Assert.Null(source.RetryDueAt);

        TimeSpan[] expected = [TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(30), TimeSpan.FromHours(1), TimeSpan.FromHours(2)];
        var at = Now;
        foreach (var delay in expected)
        {
            source.RecordSync(GitSyncStatus.Failed, null, null, "unavailable", "{}", at);
            Assert.Equal(at + delay, source.RetryDueAt);
            at += delay;
        }

        source.RecordSync(GitSyncStatus.Failed, null, null, "unavailable", "{}", at);
        Assert.Equal(5, source.ConsecutiveFailures);
        Assert.Null(source.RetryDueAt);

        source.RecordSync(GitSyncStatus.Partial, "main", "abc", null, "{}", at.AddHours(6));
        Assert.Equal(0, source.ConsecutiveFailures);
        Assert.Null(source.RetryDueAt);
    }

    [Theory]
    [InlineData("unauthorized")]
    [InlineData("not_found")]
    [InlineData("invalid_response")]
    public void Failures_that_retrying_cannot_fix_wait_for_the_regular_interval(string code)
    {
        var source = GitDocumentSource.Create(Guid.NewGuid(), "a/b", "main", null, Guid.NewGuid(), Now);

        source.RecordSync(GitSyncStatus.Failed, null, null, code, "{}", Now);

        Assert.Null(source.RetryDueAt);
    }

    [Fact]
    public void Managed_markdown_replaces_only_the_source_region_and_detects_outside_edits()
    {
        var document = ManagedMarkdown.Create("# Titel\r\n\r\nVersie 1");
        var withNotes = document.Replace(
            $"{ManagedMarkdown.NotesStart}\n\n{ManagedMarkdown.NotesEnd}",
            $"{ManagedMarkdown.NotesStart}\nMijn notitie.\n{ManagedMarkdown.NotesEnd}",
            StringComparison.Ordinal);
        var hash = ManagedMarkdown.HashManaged(withNotes);

        var updated = ManagedMarkdown.ReplaceManaged(withNotes, "# Titel\n\nVersie 2")!;

        Assert.Contains("Versie 2", updated, StringComparison.Ordinal);
        Assert.DoesNotContain("Versie 1", updated, StringComparison.Ordinal);
        Assert.Contains("Mijn notitie.", updated, StringComparison.Ordinal);
        Assert.Equal(hash, ManagedMarkdown.HashManaged(withNotes));
        Assert.NotEqual(hash, ManagedMarkdown.HashManaged(updated));
        Assert.Equal("# Titel\n\nVersie 1\n", ManagedMarkdown.GetManagedContent(withNotes));
    }

    [Fact]
    public void A_document_without_exactly_one_region_pair_is_refused()
    {
        Assert.Null(ManagedMarkdown.ReplaceManaged("Gewone pagina.", "x"));
        var doubled = ManagedMarkdown.Create("a") + ManagedMarkdown.ManagedStart;
        Assert.Null(ManagedMarkdown.ReplaceManaged(doubled, "x"));
        Assert.Null(ManagedMarkdown.HashManaged(doubled));
    }

    [Fact]
    public void Only_a_conflict_can_be_resolved_by_taking_the_repository_version()
    {
        var link = GitDocumentLink.Create(Guid.NewGuid(), "README.md", Guid.NewGuid(), "blob", "hash", "commit", Now);
        Assert.Throws<InvalidOperationException>(() => link.AcceptSource(Now));
        link.MarkConflict(Now);
        link.AcceptSource(Now);
        Assert.Equal(GitDocumentLinkState.AcceptSource, link.State);
    }
}
