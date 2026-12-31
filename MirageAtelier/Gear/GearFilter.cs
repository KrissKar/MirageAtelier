using System;
using System.Collections.Generic;
using System.Linq;

namespace MirageAtelier.Gear;

/// <summary>
/// What the grid shows for a slot: search, jobs, favourites, duplicates and sorting. The list is only
/// rebuilt when something it depends on changes.
/// </summary>
/// <param name="look">Who the gear is for. That can change.</param>
public sealed class GearFilter(ItemCatalog catalog, Func<Look> look, Configuration config)
{
    private (GearSlot Slot, string Search, bool Favorites, bool Duplicates, ulong Jobs, SortOrder Sort, byte Race, byte Sex, uint Job)? builtFor;
    private int favoritesVersion;
    private int builtFavorites;

    public string Search { get; set; } = string.Empty;
    public bool OnlyFavorites { get; set; }

    /// <summary>Show gear any of these jobs can wear, one bit per row of ClassJob. 0 for all jobs.</summary>
    public ulong Jobs { get; set; }

    public IReadOnlyList<GearItem> Items { get; private set; } = [];

    /// <summary>
    /// Brings <see cref="Items"/> up to date. They are another list when something changed. Returns true when that
    /// was only a star, so the grid shouldn't jump back to the top.
    /// </summary>
    public bool Update(GearSlot slot)
    {
        var key = (slot, Search, OnlyFavorites, config.HideDuplicates, Jobs, config.Sort, look().Race, look().Sex, look().Job);
        var samePlace = key == builtFor;
        if (samePlace && (!OnlyFavorites || favoritesVersion == builtFavorites)) return true;

        builtFor = key;
        builtFavorites = favoritesVersion;
        Items = Build(slot);
        return samePlace;
    }

    private List<GearItem> Build(GearSlot slot)
    {
        var words = Search.Split([' ', '\u3000'], StringSplitOptions.RemoveEmptyEntries);
        var weapon = slot.IsWeapon();
        var (race, sex, job) = (look().Race, look().Sex, look().Job);
        var found = catalog.For(slot).Where(item =>
            item.Fits(race, sex)
            // Weapons are always the current job's: another job's would break the animations.
            && (weapon ? item.UsableBy(job) : Jobs == 0 || (item.Jobs & Jobs) != 0)
            && (!OnlyFavorites || IsFavorite(slot, item))
            && words.All(word => item.Name.Contains(word, StringComparison.OrdinalIgnoreCase)
                || item.EnglishName.Contains(word, StringComparison.OrdinalIgnoreCase)));

        var sorted = config.Sort switch
        {
            SortOrder.Oldest => found.OrderBy(i => i.Id),
            SortOrder.ItemLevel => found.OrderByDescending(i => i.ItemLevel).ThenByDescending(i => i.Id),
            SortOrder.Name => found.OrderBy(i => i.Name, StringComparer.CurrentCulture),
            _ => found.OrderByDescending(i => i.Id),
        };
        return config.HideDuplicates ? WithoutDuplicates(slot, sorted.ToList()) : sorted.ToList();
    }

    /// <summary>
    /// Keeps one of every group of copies (a piece and its +1, +2 and +3): a favourite if there is one,
    /// then the one that takes the most dyes, then the one that comes first.
    /// </summary>
    private List<GearItem> WithoutDuplicates(GearSlot slot, List<GearItem> items)
    {
        var kept = items
            .GroupBy(item => item.Appearance)
            .Select(copies => copies.OrderByDescending(item => IsFavorite(slot, item)).ThenByDescending(item => item.DyeChannels).First())
            .ToHashSet();
        return items.Where(kept.Contains).ToList();
    }

    /// <summary>
    /// Whether this piece of the grid is the one being worn. Without duplicates it also stands for its
    /// copies, which aren't in the grid themselves.
    /// </summary>
    public bool IsWorn(GearItem item, GearItem worn)
        => ReferenceEquals(item, worn) || (config.HideDuplicates && !worn.IsNothing && item.Appearance == worn.Appearance);

    private HashSet<uint> Favorites(GearSlot slot) => slot == GearSlot.Facewear ? config.FavoriteFacewear : config.Favorites;

    public bool IsFavorite(GearSlot slot, GearItem item) => Favorites(slot).Contains(item.Id);

    public void ToggleFavorite(GearSlot slot, GearItem item)
    {
        var favorites = Favorites(slot);
        if (!favorites.Remove(item.Id)) favorites.Add(item.Id);
        favoritesVersion++;
    }
}
