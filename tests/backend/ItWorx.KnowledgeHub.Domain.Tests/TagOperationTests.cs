using ItWorx.KnowledgeHub.Domain.Knowledge;

namespace ItWorx.KnowledgeHub.Domain.Tests;

public sealed class TagOperationTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 26, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid Workspace = Guid.NewGuid();
    private static readonly Guid Actor = Guid.NewGuid();

    private static Page PageWith(params string[] tags)
    {
        var page = Page.Create(Workspace, null, SortKey.First(), PageTitle.Create("Pagina"), DocumentType.Reference, "Tekst.", Actor, Now);
        page.ReplaceTags(tags);
        return page;
    }

    [Fact]
    public void Rename_replaces_matching_labels_case_insensitively_and_keeps_position()
    {
        var page = PageWith("Linux", "docker", "Netwerk");
        var operation = TagOperation.Create(Workspace, TagOperationKind.Rename, ["Docker"], "Containers", Actor, Now);

        Assert.True(operation.ApplyTo(page));

        Assert.Equal(["Linux", "Containers", "Netwerk"], page.Tags);
        var item = Assert.Single(operation.Items);
        Assert.Equal(["Linux", "docker", "Netwerk"], item.TagsBeforeValue);
        Assert.Equal(1, operation.AffectedPageCount);
    }

    [Fact]
    public void Merging_several_labels_into_one_never_duplicates_the_target()
    {
        var page = PageWith("school", "School", "opleiding", "Examen");
        var operation = TagOperation.Create(Workspace, TagOperationKind.Rename, ["school", "opleiding"], "Opleiding", Actor, Now);

        operation.ApplyTo(page);

        Assert.Equal(["Opleiding", "Examen"], page.Tags);
    }

    [Fact]
    public void Remove_drops_the_labels_and_unaffected_pages_are_not_recorded()
    {
        var tagged = PageWith("oud", "Linux");
        var untouched = PageWith("Linux");
        var operation = TagOperation.Create(Workspace, TagOperationKind.Remove, ["OUD"], null, Actor, Now);

        Assert.True(operation.ApplyTo(tagged));
        Assert.False(operation.ApplyTo(untouched));

        Assert.Equal(["Linux"], tagged.Tags);
        Assert.Single(operation.Items);
    }

    [Fact]
    public void Changing_only_the_casing_of_a_label_is_a_valid_rename()
    {
        var page = PageWith("docker");
        var operation = TagOperation.Create(Workspace, TagOperationKind.Rename, ["docker"], "Docker", Actor, Now);

        Assert.True(operation.ApplyTo(page));
        Assert.Equal(["Docker"], page.Tags);
    }

    [Theory]
    [InlineData(TagOperationKind.Rename, new string[0], "Doel")]
    [InlineData(TagOperationKind.Rename, new[] { "  " }, "Doel")]
    [InlineData(TagOperationKind.Rename, new[] { "Bron" }, null)]
    [InlineData(TagOperationKind.Rename, new[] { "Bron" }, "Bron")]
    [InlineData(TagOperationKind.Rename, new[] { "Bron" }, "met\nregeleinde")]
    public void Invalid_requests_are_refused(TagOperationKind kind, string[] sources, string? target)
    {
        Assert.Throws<ArgumentException>(() => TagOperation.Create(Workspace, kind, sources, target, Actor, Now));
    }

    [Fact]
    public void Undo_restores_only_pages_still_in_the_state_the_operation_left()
    {
        var unchanged = PageWith("oud");
        var editedLater = PageWith("oud", "extra");
        var operation = TagOperation.Create(Workspace, TagOperationKind.Rename, ["oud"], "nieuw", Actor, Now);
        operation.ApplyTo(unchanged);
        operation.ApplyTo(editedLater);
        editedLater.ReplaceTags(["nieuw", "extra", "later"]);

        Assert.True(operation.RestorePage(unchanged, operation.Items[0]));
        Assert.False(operation.RestorePage(editedLater, operation.Items[1]));

        Assert.Equal(["oud"], unchanged.Tags);
        Assert.Equal(["nieuw", "extra", "later"], editedLater.Tags);
        operation.MarkUndone(Actor, Now.AddMinutes(1));
        Assert.Throws<InvalidOperationException>(() => operation.MarkUndone(Actor, Now.AddMinutes(2)));
    }

    [Fact]
    public void A_page_from_another_workspace_is_refused()
    {
        var foreign = Page.Create(Guid.NewGuid(), null, SortKey.First(), PageTitle.Create("Vreemd"), DocumentType.Reference, "Tekst.", Actor, Now);
        foreign.ReplaceTags(["oud"]);
        var operation = TagOperation.Create(Workspace, TagOperationKind.Remove, ["oud"], null, Actor, Now);

        Assert.Throws<InvalidOperationException>(() => operation.ApplyTo(foreign));
    }
}
