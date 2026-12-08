using ItWorx.KnowledgeHub.Domain.Knowledge;

namespace ItWorx.KnowledgeHub.Domain.Tests;

public sealed class PageReviewTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 22, 9, 0, 0, TimeSpan.Zero);

    private static Page NewPage() => Page.Create(
        Guid.NewGuid(), null, SortKey.First(), PageTitle.Create("Handleiding"),
        DocumentType.Reference, "Versie een.", Guid.NewGuid(), Now);

    [Fact]
    public void A_new_page_is_never_reviewed()
    {
        var page = NewPage();

        Assert.Null(page.ReviewedBy);
        Assert.Null(page.ReviewedRevisionNumber);
        Assert.False(page.IsReviewCurrent);
    }

    [Fact]
    public void A_review_covers_revision_n_until_revision_n_plus_one_is_published()
    {
        var page = NewPage();
        var reviewer = Guid.NewGuid();
        var updatedAt = page.UpdatedAt;

        page.MarkReviewed(reviewer, Now.AddHours(1));

        Assert.Equal(reviewer, page.ReviewedBy);
        Assert.Equal(Now.AddHours(1), page.ReviewedAt);
        Assert.Equal(1, page.ReviewedRevisionNumber);
        Assert.True(page.IsReviewCurrent);
        Assert.Equal(1, page.CurrentRevisionNumber);
        Assert.Equal(updatedAt, page.UpdatedAt);

        page.Publish(PageTitle.Create("Handleiding"), "Versie twee.", DocumentType.Reference, DocumentStatus.Active, Guid.NewGuid(), Now.AddHours(2));

        Assert.False(page.IsReviewCurrent);
        Assert.Equal(1, page.ReviewedRevisionNumber);
    }

    [Fact]
    public void A_trashed_page_or_an_empty_reviewer_is_rejected()
    {
        var page = NewPage();
        Assert.Throws<ArgumentException>(() => page.MarkReviewed(Guid.Empty, Now));

        page.Trash(Guid.NewGuid(), Now, TimeSpan.FromDays(30));
        Assert.Throws<InvalidOperationException>(() => page.MarkReviewed(Guid.NewGuid(), Now));
        Assert.Null(page.ReviewedBy);
    }
}
