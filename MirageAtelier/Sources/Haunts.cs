using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;

namespace MirageAtelier.Sources;

/// <summary>Where the monsters and fates are that have something.</summary>
public sealed class Haunts
{
    private readonly Dictionary<uint, (Place Place, int Others)> monsters = [];

    // The number of a fate's place, and the place itself once it's found. That is swapped as a whole, because this
    // is read while it happens.
    private readonly Dictionary<uint, uint> numbers = [];
    private volatile Dictionary<uint, Place> places = [];

    /// <param name="names">Rows of BNpcName.</param>
    /// <param name="fates">Rows of Fate.</param>
    /// <param name="vendors">Knows which territories are outside.</param>
    public Haunts(IDataManager data, HashSet<uint> names, IEnumerable<uint> fates, Vendors vendors)
    {
        var spots = new Dictionary<uint, Dictionary<uint, (int Count, string First)>>();
        foreach (var line in Lists.Read("MobSpawn"))
        {
            var name = uint.Parse(line[1]);
            if (!names.Contains(name)) continue;
            if (!spots.TryGetValue(name, out var territories)) spots[name] = territories = [];
            var territory = uint.Parse(line[2]);
            var (count, first) = territories.GetValueOrDefault(territory, (0, line[3]));
            territories[territory] = (count + 1, first);
        }

        // Where the most of them are, and rather not inside a duty.
        var sheet = data.GetExcelSheet<TerritoryType>();
        foreach (var (name, territories) in spots)
        {
            var (territory, (_, first)) = territories.OrderByDescending(t => vendors.IsOutside(t.Key)).ThenByDescending(t => t.Value.Count).First();
            if (sheet.GetRowOrDefault(territory)?.Map.ValueNullable is not { RowId: > 0 } map) continue;
            var at = first.Split(';').Select(n => float.Parse(n, CultureInfo.InvariantCulture)).ToArray();
            monsters[name] = (Place.OnMap(territory, map, at[0], at[1]), territories.Count - 1);
        }

        foreach (var fate in fates)
            if (data.GetExcelSheet<Fate>().GetRowOrDefault(fate) is { Location: > 0 and var number }) numbers[fate] = number;
    }

    /// <summary>For the fates, found in the files of the territories. Returns how many are known now.</summary>
    public int Learn(IEnumerable<(uint Number, Place Place)> found)
    {
        var wanted = numbers.Values.ToHashSet();
        var known = new Dictionary<uint, Place>();
        foreach (var (number, place) in found)
            if (wanted.Contains(number)) known.TryAdd(number, place);
        places = known;
        return numbers.Values.Count(known.ContainsKey);
    }

    public int FateCount => numbers.Count;

    /// <summary>Where they are, and in how many other territories too. Null when that isn't known.</summary>
    public (Place Place, int Others)? OfMonster(uint name) => monsters.TryGetValue(name, out var found) ? found : null;

    public Place? OfFate(uint fate) => numbers.TryGetValue(fate, out var number) && places.TryGetValue(number, out var place) ? place : null;
}
