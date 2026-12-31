using System;
using System.Collections.Generic;
using System.Linq;

namespace MirageAtelier.Gear;

public enum PeopleFilter
{
    Everyone,
    Players,
    Npcs,
    Party,
    Friends,
}

public enum PeopleSort
{
    Nearest,
    Furthest,
    PlayersFirst,
    NpcsFirst,
    Name,
}

/// <summary>One line of the list.</summary>
public sealed class PersonRow(ulong id, bool isYou, bool isPlayer, string name)
{
    public ulong Id { get; } = id;
    public bool IsYou { get; } = isYou;
    public bool IsPlayer { get; } = isPlayer;
    public string Name { get; } = name;
    public float Distance { get; set; }
}

/// <summary>
/// The characters around you as the list shows them: searched, filtered and sorted, with you always on top.
/// People move all the time, so it looks again twice a second.
/// </summary>
public sealed class PeopleList(ICrowd crowd, Configuration config, Action saveConfig)
{
    private const long PauseMs = 500;

    private long nextLook;
    private bool isStale = true;

    public IReadOnlyList<PersonRow> Rows { get; private set; } = [];

    /// <summary>Goes up when a setting changes.</summary>
    public int Version { get; private set; }

    public string Search
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            Change();
        }
    } = string.Empty;

    public PeopleFilter Filter
    {
        get;
        set
        {
            field = value;
            Change();
        }
    }

    public PeopleSort Sort
    {
        get => config.PeopleSort;
        set
        {
            config.PeopleSort = value;
            saveConfig();
            Change();
        }
    }

    private void Change()
    {
        isStale = true;
        Version++;
    }

    /// <summary>Call every frame while the list is open. Returns true when it did look again.</summary>
    /// <param name="isPointedAt">The mouse is on the list. Then no one changes places, or you'd click on someone else.</param>
    public bool Update(long now, bool isPointedAt)
    {
        if (!isStale && now < nextLook) return false;
        nextLook = now + PauseMs;

        // Some NPCs share their id with others of the same kind. Of those the nearest one counts.
        var around = crowd.FindNeighbors().OrderBy(n => n.Distance).DistinctBy(n => n.Id).ToList();
        if (isPointedAt && !isStale)
        {
            var distances = around.ToDictionary(n => n.Id, n => n.Distance);
            foreach (var row in Rows)
                if (distances.TryGetValue(row.Id, out var distance)) row.Distance = distance;
            return true;
        }

        isStale = false;
        var words = Search.Split([' ', '\u3000'], StringSplitOptions.RemoveEmptyEntries);
        var found = around.Where(n => IsWanted(n) && words.All(word => n.Name.Contains(word, StringComparison.CurrentCultureIgnoreCase)));
        IEnumerable<Neighbor> sorted = Sort switch
        {
            PeopleSort.Furthest => found.OrderByDescending(n => n.Distance),
            PeopleSort.PlayersFirst => found.OrderByDescending(n => n.IsPlayer).ThenBy(n => n.Distance),
            PeopleSort.NpcsFirst => found.OrderBy(n => n.IsPlayer).ThenBy(n => n.Distance),
            // Those without one come last.
            PeopleSort.Name => found.OrderBy(n => n.Name.Length == 0).ThenBy(n => n.Name, StringComparer.CurrentCulture).ThenBy(n => n.Distance),
            _ => found.OrderBy(n => n.Distance),
        };

        // The rows of those who were there already stay, so only what really changed is drawn again.
        var before = Rows.ToDictionary(r => r.Id);
        List<PersonRow> rows = [Row(before, crowd.You.Id, true, true, crowd.You.Name, 0f)];
        rows.AddRange(sorted.Select(n => Row(before, n.Id, false, n.IsPlayer, n.Name, n.Distance)));
        if (!Rows.SequenceEqual(rows)) Rows = rows;
        return true;
    }

    private static PersonRow Row(Dictionary<ulong, PersonRow> before, ulong id, bool isYou, bool isPlayer, string name, float distance)
    {
        if (!before.TryGetValue(id, out var row) || row.Name != name || row.IsYou != isYou) row = new PersonRow(id, isYou, isPlayer, name);
        row.Distance = distance;
        return row;
    }

    private bool IsWanted(Neighbor neighbor) => Filter switch
    {
        PeopleFilter.Players => neighbor.IsPlayer,
        PeopleFilter.Npcs => !neighbor.IsPlayer,
        PeopleFilter.Party => neighbor.IsParty,
        PeopleFilter.Friends => neighbor.IsFriend,
        _ => true,
    };
}
