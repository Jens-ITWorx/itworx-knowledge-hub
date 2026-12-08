using ItWorx.KnowledgeHub.Domain.Knowledge;

namespace ItWorx.KnowledgeHub.Domain.Tests;

public sealed class BranchOperationTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 19, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid Workspace = Guid.NewGuid();
    private static readonly Guid Actor = Guid.NewGuid();

    private static Page NewPage(string title = "Pagina", params string[] tags)
    {
        var page = Page.Create(Workspace, null, SortKey.First(), PageTitle.Create(title), DocumentType.WikiPage, "Tekst.", Actor, Now);
        page.ReplaceTags(tags);
        return page;
    }

    [Fact]
    public void Setting_a_status_publishes_a_new_revision_and_records_both_states()
    {
        var page = NewPage();
        var operation = BranchOperation.Create(Workspace, page, BranchOperationKind.SetStatus, DocumentStatus.Active, null, Actor, Now);

        Assert.True(operation.ApplyTo(page, Now.AddMinutes(1)));

        Assert.Equal(DocumentStatus.Active, page.DocumentStatus);
        Assert.Equal(2, page.CurrentRevisionNumber);
        Assert.Equal("Tekst.", page.Markdown);
        var item = Assert.Single(operation.Items);
        Assert.Equal((DocumentStatus.Draft, DocumentStatus.Active, 2L), (item.StatusBefore, item.StatusAfter!.Value, item.RevisionAfter!.Value));
        Assert.Equal(1, operation.AffectedPageCount);
    }

    [Fact]
    public void A_page_that_already_has_the_status_or_labels_is_not_touched()
    {
        var active = NewPage();
        active.Publish(active.Title, active.Markdown, active.DocumentType, DocumentStatus.Active, Actor, Now);
        var labelled = NewPage("Gelabeld", "rag:publish");

        Assert.False(BranchOperation.Create(Workspace, active, BranchOperationKind.SetStatus, DocumentStatus.Active, null, Actor, Now).ApplyTo(active, Now));
        Assert.False(BranchOperation.Create(Workspace, labelled, BranchOperationKind.AddLabels, null, ["RAG:Publish"], Actor, Now).ApplyTo(labelled, Now));
        Assert.Equal(2, active.CurrentRevisionNumber);
    }

    [Fact]
    public void Adding_labels_keeps_existing_ones_and_skips_pages_at_the_label_limit()
    {
        var page = NewPage("Pagina", "linux");
        var full = NewPage("Vol", [.. Enumerable.Range(1, Page.MaxTagCount).Select(i => $"label-{i}")]);
        var operation = BranchOperation.Create(Workspace, page, BranchOperationKind.AddLabels, null, ["rag:publish", "rag:space:unraid", "rag:publish"], Actor, Now);

        Assert.True(operation.ApplyTo(page, Now));
        Assert.False(operation.ApplyTo(full, Now));

        Assert.Equal(["linux", "rag:publish", "rag:space:unraid"], page.Tags);
        Assert.Equal(Page.MaxTagCount, full.Tags.Count);
        Assert.Equal((1, 1), (operation.AffectedPageCount, operation.SkippedPageCount));
        Assert.Equal(1, page.CurrentRevisionNumber);
    }

    [Fact]
    public void Removing_labels_matches_case_insensitively()
    {
        var page = NewPage("Pagina", "Linux", "rag:publish");
        var operation = BranchOperation.Create(Workspace, page, BranchOperationKind.RemoveLabels, null, ["RAG:PUBLISH"], Actor, Now);

        Assert.True(operation.ApplyTo(page, Now));

        Assert.Equal(["Linux"], page.Tags);
    }

    [Fact]
    public void Undo_restores_status_as_a_new_revision_only_when_nothing_changed_since()
    {
        var untouched = NewPage("Onaangeroerd");
        var edited = NewPage("Bewerkt");
        var operation = BranchOperation.Create(Workspace, untouched, BranchOperationKind.SetStatus, DocumentStatus.Active, null, Actor, Now);
        operation.ApplyTo(untouched, Now);
        operation.ApplyTo(edited, Now);
        edited.Publish(edited.Title, "Nieuwe tekst.", edited.DocumentType, DocumentStatus.Active, Actor, Now.AddMinutes(5));

        Assert.True(operation.RestorePage(untouched, operation.Items[0], Actor, Now.AddMinutes(10)));
        Assert.False(operation.RestorePage(edited, operation.Items[1], Actor, Now.AddMinutes(10)));

        Assert.Equal((DocumentStatus.Draft, 3L), (untouched.DocumentStatus, untouched.CurrentRevisionNumber));
        Assert.Equal(("Nieuwe tekst.", DocumentStatus.Active), (edited.Markdown, edited.DocumentStatus));
    }

    [Fact]
    public void Undo_of_labels_never_overwrites_labels_changed_afterwards()
    {
        var page = NewPage("Pagina", "linux");
        var changedLater = NewPage("Later", "linux");
        var operation = BranchOperation.Create(Workspace, page, BranchOperationKind.AddLabels, null, ["rag:publish"], Actor, Now);
        operation.ApplyTo(page, Now);
        operation.ApplyTo(changedLater, Now);
        changedLater.ReplaceTags([.. changedLater.Tags, "extra"]);

        Assert.True(operation.RestorePage(page, operation.Items[0], Actor, Now));
        Assert.False(operation.RestorePage(changedLater, operation.Items[1], Actor, Now));

        Assert.Equal(["linux"], page.Tags);
        Assert.Equal(["linux", "rag:publish", "extra"], changedLater.Tags);
        operation.MarkUndone(Actor, Now);
        Assert.Throws<InvalidOperationException>(() => operation.MarkUndone(Actor, Now));
    }

    [Fact]
    public void Trashed_pages_are_never_changed()
    {
        var root = NewPage("Tak");
        var trashed = NewPage("Weg");
        trashed.Trash(Actor, Now, TimeSpan.FromDays(30));
        var operation = BranchOperation.Create(Workspace, root, BranchOperationKind.SetStatus, DocumentStatus.Active, null, Actor, Now);

        Assert.False(operation.ApplyTo(trashed, Now));
        Assert.Throws<ArgumentException>(() =>
            BranchOperation.Create(Workspace, trashed, BranchOperationKind.SetStatus, DocumentStatus.Active, null, Actor, Now));
    }

    [Theory]
    [InlineData(BranchOperationKind.SetStatus, null, null)]
    [InlineData(BranchOperationKind.SetStatus, (DocumentStatus)42, null)]
    [InlineData(BranchOperationKind.AddLabels, null, new string[0])]
    [InlineData(BranchOperationKind.RemoveLabels, null, new[] { " ", "" })]
    [InlineData((BranchOperationKind)9, null, new[] { "x" })]
    public void Invalid_requests_are_refused(BranchOperationKind kind, DocumentStatus? status, string[]? labels) =>
        Assert.Throws<ArgumentException>(() => BranchOperation.Create(Workspace, NewPage(), kind, status, labels, Actor, Now));

    [Fact]
    public void More_than_ten_labels_are_refused()
    {
        var labels = Enumerable.Range(1, BranchOperation.MaxLabels + 1).Select(i => $"l{i}");

        Assert.Throws<ArgumentException>(() => BranchOperation.Create(Workspace, NewPage(), BranchOperationKind.AddLabels, null, labels, Actor, Now));
    }
}
