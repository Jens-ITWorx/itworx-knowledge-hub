using ItWorx.KnowledgeHub.Domain.PersonalKnowledge;

namespace ItWorx.KnowledgeHub.Domain.Tests;

public sealed class PersonalFavoritesTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 22, 8, 0, 0, TimeSpan.Zero);

    private static PersonalFavorites NewFavorites() => PersonalFavorites.Create(Guid.NewGuid(), Guid.NewGuid(), Now);

    [Fact]
    public void A_new_collection_starts_at_version_zero_and_each_effective_change_increments_it()
    {
        var favorites = NewFavorites();
        var pageId = Guid.NewGuid();

        Assert.Equal(0, favorites.Version);
        Assert.Equal(FavoriteMutationOutcome.Changed, favorites.Add(pageId, Now.AddMinutes(1)));
        Assert.Equal(1, favorites.Version);
        Assert.Equal(Now.AddMinutes(1), favorites.UpdatedAt);
        Assert.Equal(FavoriteMutationOutcome.Changed, favorites.Remove(pageId, Now.AddMinutes(2)));
        Assert.Equal(2, favorites.Version);
        Assert.Empty(favorites.Items);
    }

    [Fact]
    public void Repeated_add_and_absent_remove_do_not_change_the_version()
    {
        var favorites = NewFavorites();
        var pageId = Guid.NewGuid();
        favorites.Add(pageId, Now);

        Assert.Equal(FavoriteMutationOutcome.Unchanged, favorites.Add(pageId, Now.AddMinutes(1)));
        Assert.Equal(FavoriteMutationOutcome.Unchanged, favorites.Remove(Guid.NewGuid(), Now.AddMinutes(1)));
        Assert.Equal(1, favorites.Version);
        Assert.Single(favorites.Items);
    }

    [Fact]
    public void The_collection_is_bounded()
    {
        var favorites = NewFavorites();
        for (var index = 0; index < PersonalFavorites.MaximumItems; index++)
        {
            Assert.Equal(FavoriteMutationOutcome.Changed, favorites.Add(Guid.NewGuid(), Now));
        }

        Assert.Equal(FavoriteMutationOutcome.LimitReached, favorites.Add(Guid.NewGuid(), Now));
        Assert.Equal(PersonalFavorites.MaximumItems, favorites.Items.Count);
        Assert.Equal(PersonalFavorites.MaximumItems, favorites.Version);
    }

    [Fact]
    public void Empty_identifiers_are_rejected()
    {
        Assert.Throws<ArgumentException>(() => PersonalFavorites.Create(Guid.Empty, Guid.NewGuid(), Now));
        Assert.Throws<ArgumentException>(() => PersonalFavorites.Create(Guid.NewGuid(), Guid.Empty, Now));
        Assert.Throws<ArgumentException>(() => NewFavorites().Add(Guid.Empty, Now));
    }
}
