using ItWorx.KnowledgeHub.Domain.Knowledge;

namespace ItWorx.KnowledgeHub.Domain.Tests;

/// <summary>
/// Sources that mention the region markers themselves (ADR-045 rule 5, amended
/// 2026-11-14). Found in production: <c>docs/11-markdown-and-linking.md</c> documents the
/// markers in a fenced block and was skipped on every sync.
/// </summary>
public sealed class ManagedMarkdownTests
{
    private static readonly string MarkerDocumentation = string.Join('\n',
        "# Markdown",
        "",
        $"Beheerde pagina's gebruiken `{ManagedMarkdown.ManagedStart}` en `{ManagedMarkdown.NotesEnd}`:",
        "",
        "```text",
        ManagedMarkdown.ManagedStart,
        ManagedMarkdown.ManagedEnd,
        ManagedMarkdown.NotesStart,
        ManagedMarkdown.NotesEnd,
        "```",
        "",
        "Einde.");

    [Fact]
    public void Markers_inside_a_fenced_block_or_inline_code_do_not_count_as_regions()
    {
        var document = ManagedMarkdown.Create(MarkerDocumentation);

        Assert.Equal(ManagedMarkdown.Normalize(MarkerDocumentation), ManagedMarkdown.GetManagedContent(document));
        Assert.NotNull(ManagedMarkdown.HashManaged(document));
    }

    [Fact]
    public void Such_a_document_updates_only_its_managed_region_and_keeps_user_notes()
    {
        var withNotes = ManagedMarkdown.Create(MarkerDocumentation).Replace(
            $"{ManagedMarkdown.NotesStart}\n\n{ManagedMarkdown.NotesEnd}",
            $"{ManagedMarkdown.NotesStart}\nMijn notitie.\n{ManagedMarkdown.NotesEnd}",
            StringComparison.Ordinal);
        var hash = ManagedMarkdown.HashManaged(withNotes);

        var updated = ManagedMarkdown.ReplaceManaged(withNotes, MarkerDocumentation + "\n\nNieuwe alinea.")!;

        Assert.EndsWith($"{ManagedMarkdown.NotesStart}\nMijn notitie.\n{ManagedMarkdown.NotesEnd}\n", updated, StringComparison.Ordinal);
        Assert.Equal(ManagedMarkdown.Normalize(MarkerDocumentation + "\n\nNieuwe alinea."), ManagedMarkdown.GetManagedContent(updated));
        Assert.NotEqual(hash, ManagedMarkdown.HashManaged(updated));
        Assert.Equal(updated, ManagedMarkdown.ReplaceManaged(updated, MarkerDocumentation + "\n\nNieuwe alinea."));
    }

    [Theory]
    [InlineData("~~~\n{0}\n~~~")]
    [InlineData("````markdown\n```\n{0}\n```\n````")]
    [InlineData("   ```\n{0}\n   ```")]
    public void Other_fence_forms_also_hide_markers(string block)
    {
        var source = "# Titel\n\n" + string.Format(System.Globalization.CultureInfo.InvariantCulture, block, ManagedMarkdown.NotesStart);

        Assert.Equal(ManagedMarkdown.Normalize(source), ManagedMarkdown.GetManagedContent(ManagedMarkdown.Create(source)));
    }

    [Fact]
    public void A_bare_marker_line_outside_code_still_makes_the_document_invalid()
    {
        var document = ManagedMarkdown.Create($"# Titel\n\n{ManagedMarkdown.NotesEnd}\n\nTekst.");

        Assert.Null(ManagedMarkdown.HashManaged(document));
        Assert.Null(ManagedMarkdown.ReplaceManaged(document, "x"));
    }

    [Fact]
    public void An_unclosed_fence_that_swallows_the_real_markers_makes_the_document_invalid()
    {
        var document = ManagedMarkdown.Create($"# Titel\n\n```\n{ManagedMarkdown.ManagedStart}");

        Assert.Null(ManagedMarkdown.HashManaged(document));
    }

    [Fact]
    public void An_indented_code_block_is_not_a_fence_so_its_markers_still_count()
    {
        // Four spaces: an indented code block, which this rule does not recognise. The
        // marker line is then ambiguous, and the safe answer is to refuse.
        var document = ManagedMarkdown.Create($"# Titel\n\n    ```\n{ManagedMarkdown.ManagedEnd}\n    ```");

        Assert.Null(ManagedMarkdown.HashManaged(document));
    }

    [Fact]
    public void Documents_that_the_strict_rule_accepts_keep_exactly_the_same_regions()
    {
        // Inline markers without newlines, as the server-folder intake tool allows.
        var inline = $"{ManagedMarkdown.ManagedStart}oud{ManagedMarkdown.ManagedEnd}{ManagedMarkdown.NotesStart}notitie{ManagedMarkdown.NotesEnd}";

        Assert.Equal("oud", ManagedMarkdown.GetManagedContent(inline));
        Assert.Equal(
            $"{ManagedMarkdown.ManagedStart}\nnieuw\n{ManagedMarkdown.ManagedEnd}{ManagedMarkdown.NotesStart}notitie{ManagedMarkdown.NotesEnd}",
            ManagedMarkdown.ReplaceManaged(inline, "nieuw"));
    }

    [Fact]
    public void Regions_out_of_order_are_refused()
    {
        var swapped = string.Join('\n', ManagedMarkdown.NotesStart, ManagedMarkdown.NotesEnd, ManagedMarkdown.ManagedStart, "x", ManagedMarkdown.ManagedEnd, $"`{ManagedMarkdown.ManagedEnd}`");

        Assert.Null(ManagedMarkdown.HashManaged(swapped));
    }
}
