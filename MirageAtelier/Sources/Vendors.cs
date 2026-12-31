using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;

namespace MirageAtelier.Sources;

/// <summary>Who runs each shop and who lets people into places, and where they stand.</summary>
public sealed class Vendors
{
    // The upper half of an event's number says what it is.
    private const uint GilShopKind = 0x04;
    private const uint TalkKind = 0x0B;
    private const uint CompanyShopKind = 0x16;
    private const uint SpecialShopKind = 0x1B;
    private const uint TopicKind = 0x32;
    private const uint HandlerKind = 0x36;
    private const uint InclusionShopKind = 0x3A;

    // Rows of TerritoryIntendedUse.
    private const uint Town = 0;
    private const uint Field = 1;
    private const uint Housing = 13;

    private const byte Elsewhere = 2;
    private const int MostSteps = 1000;

    // Those who aren't in the game's Level sheet, which has only some of them.
    private readonly HashSet<uint> missing;
    private readonly Dictionary<uint, List<uint>> byShop = [];
    private readonly Dictionary<uint, byte> ranks = [];

    // Swapped as a whole when there are more, because this is read while that happens.
    private volatile Dictionary<uint, Place> places = [];

    /// <param name="doorkeepers">Rows of ENpcBase that are needed besides those with a shop.</param>
    public Vendors(IDataManager data, IEnumerable<uint> doorkeepers)
    {
        ReadShops(data);

        foreach (var territory in data.GetExcelSheet<TerritoryType>())
            ranks[territory.RowId] = RankOf(territory.TerritoryIntendedUse.RowId);

        var known = new Dictionary<uint, Place>();
        var vendors = byShop.Values.SelectMany(npcs => npcs).Concat(doorkeepers).ToHashSet();
        foreach (var level in data.GetExcelSheet<Level>())
            if (vendors.Contains(level.Object.RowId))
                Add(known, level.Object.RowId, new Place(level.Territory.RowId, level.Map.RowId, new Vector3(level.X, level.Y, level.Z)));

        var maps = data.GetExcelSheet<Map>();
        foreach (var line in Lists.Read("ENpcPlace"))
        {
            var npc = uint.Parse(line[0]);
            if (!vendors.Contains(npc) || known.ContainsKey(npc) || maps.GetRowOrDefault(uint.Parse(line[2])) is not { } map) continue;
            var at = line[4].Split(';').Select(n => float.Parse(n, CultureInfo.InvariantCulture)).ToArray();
            known[npc] = Place.OnMap(uint.Parse(line[1]), map, at[0], at[1]);
        }

        missing = [.. vendors.Where(npc => !known.ContainsKey(npc))];
        places = known;
    }

    /// <summary>In a town they're the easiest to get to.</summary>
    private static byte RankOf(uint use) => use switch
    {
        Town => 0,
        Field => 1,
        Housing => Elsewhere + 1,
        _ => Elsewhere,
    };

    private void Add(Dictionary<uint, Place> known, uint npc, Place place)
    {
        if (place.Map == 0 || !ranks.TryGetValue(place.Territory, out var rank)) return;
        if (!known.TryGetValue(npc, out var old) || rank < ranks[old.Territory]) known[npc] = place;
    }

    /// <summary>For the others, found in the files of the territories.</summary>
    public void Learn(IEnumerable<(uint Npc, Place Place)> found)
    {
        var known = new Dictionary<uint, Place>(places);
        foreach (var (npc, place) in found)
            if (missing.Contains(npc)) Add(known, npc, place);
        places = known;
    }

    public Place? PlaceOf(uint npc) => places.TryGetValue(npc, out var place) ? place : null;

    /// <summary>In a town or out in the open, and not inside a duty.</summary>
    public bool IsOutside(uint territory) => ranks.GetValueOrDefault(territory, Elsewhere) < Elsewhere;

    /// <summary>Goes from everyone in the game through all they can offer to talk about, down to their shops.</summary>
    private void ReadShops(IDataManager data)
    {
        var next = new Queue<uint>();
        foreach (var npc in data.GetExcelSheet<ENpcBase>())
        {
            foreach (var topic in npc.ENpcData)
                if (topic.RowId != 0) next.Enqueue(topic.RowId);
            Follow(data, npc.RowId, next);
        }

        foreach (var line in Lists.Read("ENpcShop"))
        {
            next.Enqueue(uint.Parse(line[1]));
            Follow(data, uint.Parse(line[0]), next);
        }
    }

    /// <param name="next">What there is to talk about. It's empty afterwards.</param>
    private void Follow(IDataManager data, uint npc, Queue<uint> next)
    {
        // The steps from the topic to a shop are few, but some lead back to where they came from.
        for (var steps = 0; steps < MostSteps && next.TryDequeue(out var id); steps++)
        {
            switch (id >> 16)
            {
                case GilShopKind or SpecialShopKind or CompanyShopKind:
                    if (!byShop.TryGetValue(id, out var npcs)) byShop[id] = npcs = [];
                    if (!npcs.Contains(npc)) npcs.Add(npc);
                    break;
                case TopicKind when data.GetExcelSheet<TopicSelect>().GetRowOrDefault(id) is { } topic:
                    foreach (var shop in topic.Shop) next.Enqueue(shop.RowId);
                    break;
                case HandlerKind when data.GetExcelSheet<PreHandler>().GetRowOrDefault(id) is { } handler:
                    next.Enqueue(handler.Target.RowId);
                    break;
                case InclusionShopKind when data.GetExcelSheet<InclusionShop>().GetRowOrDefault(id) is { } inclusion:
                    foreach (var category in inclusion.Category)
                    {
                        if (category.ValueNullable is not { InclusionShopSeries.IsValid: true } kind) continue;
                        foreach (var series in kind.InclusionShopSeries.Value) next.Enqueue(series.SpecialShop.RowId);
                    }

                    break;
                case TalkKind when data.GetExcelSheet<CustomTalk>().GetRowOrDefault(id) is { } talk:
                    next.Enqueue(talk.SpecialLinks.RowId);
                    foreach (var script in talk.Script) next.Enqueue(script.ScriptArg);
                    break;
            }
        }

        next.Clear();
    }

    /// <summary>
    /// The one that's the easiest to get to, and in how many other territories there is one. Null when no one
    /// has any of these shops any more. The place is null when that isn't known.
    /// </summary>
    public (uint Npc, Place? Place, int Others)? Find(IEnumerable<uint> shops)
    {
        var known = places;
        (uint Npc, Place? Place)? best = null;
        var territories = new HashSet<uint>();
        foreach (var shop in shops)
        {
            if (!byShop.TryGetValue(shop, out var npcs)) continue;
            foreach (var npc in npcs)
            {
                Place? place = known.TryGetValue(npc, out var found) ? found : null;
                if (place is { } there) territories.Add(there.Territory);
                if (best == null || IsBetter(place, best.Value.Place)) best = (npc, place);
            }
        }

        return best is { } one ? (one.Npc, one.Place, Math.Max(0, territories.Count - 1)) : null;
    }

    private bool IsBetter(Place? place, Place? than)
    {
        if (place is not { } a) return false;
        if (than is not { } b) return true;
        var (rank, other) = (ranks[a.Territory], ranks[b.Territory]);
        // The special places come in a row, and the newest is where people are.
        return rank < other || (rank == other && rank == Elsewhere && a.Territory > b.Territory);
    }
}
