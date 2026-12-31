using System.Collections.Generic;
using System.Linq;

namespace MirageAtelier.Gear;

/// <summary>A dye: a row of the game's Stain sheet, with its colour ready for ImGui (0xAABBGGRR).</summary>
public sealed record DyeColor(byte Id, string Name, uint Color, byte Shade, byte Order, bool Metallic);

/// <summary>A job for the filter: its row in ClassJob, its icon, and the line of the filter it sits on.</summary>
public sealed record JobInfo(uint Id, string Name, string Abbreviation, uint Icon, int Line);

/// <summary>
/// Every wearable item in the game, by slot, with the dyes and jobs. Built once from the game's data
/// (<see cref="GameData"/>), then only read.
/// </summary>
public sealed class ItemCatalog
{
    private readonly GearItem[][] bySlot = new GearItem[GearSlots.Count][];
    private readonly Dictionary<uint, GearItem> items = [];
    private readonly Dictionary<uint, GearItem> facewear = [];
    private readonly Dictionary<(GearSlot Slot, ulong Model), GearItem> byModel = [];
    private readonly Dictionary<ulong, GearItem> byOffHandModel = [];
    private readonly Dictionary<byte, DyeColor> dyes;

    /// <summary>The dyes in the game's own order, grouped by shade.</summary>
    public IReadOnlyList<DyeColor> Dyes { get; }

    public IReadOnlyList<JobInfo> Jobs { get; }

    /// <param name="gear">Which slot each item goes in. Rings go in as RightRing and end up in both.</param>
    public ItemCatalog(IEnumerable<(GearSlot Slot, GearItem Item)> gear, IEnumerable<DyeColor> dyes, IEnumerable<JobInfo> jobs)
    {
        var lists = new List<GearItem>[GearSlots.Count];
        for (var i = 0; i < lists.Length; i++) lists[i] = [];

        foreach (var (slot, item) in gear)
        {
            var home = Home(slot);
            lists[(int)home].Add(item);
            if (home == GearSlot.Facewear) facewear[item.Id] = item;
            else items[item.Id] = item;

            // Many items share a model. The oldest one speaks for it.
            var key = (home, item.Model);
            if (!byModel.TryGetValue(key, out var first) || item.Id < first.Id) byModel[key] = item;
            if (home == GearSlot.MainHand && item.OffHandModel != 0 &&
                (!byOffHandModel.TryGetValue(item.OffHandModel, out first) || item.Id < first.Id))
                byOffHandModel[item.OffHandModel] = item;
        }

        for (var i = 0; i < lists.Length; i++) bySlot[i] = lists[i].ToArray();
        bySlot[(int)GearSlot.LeftRing] = bySlot[(int)GearSlot.RightRing];

        Dyes = dyes.OrderBy(d => d.Shade).ThenBy(d => d.Order).ThenBy(d => d.Id).ToArray();
        this.dyes = Dyes.ToDictionary(d => d.Id);
        Jobs = jobs.OrderBy(j => j.Line).ThenBy(j => j.Id).ToArray();
    }

    /// <summary>Both ring slots share one list, kept under the right one.</summary>
    private static GearSlot Home(GearSlot slot) => slot == GearSlot.LeftRing ? GearSlot.RightRing : slot;

    public IReadOnlyList<GearItem> For(GearSlot slot) => bySlot[(int)slot];

    public DyeColor? Dye(byte id) => id == 0 ? null : dyes.GetValueOrDefault(id);

    /// <summary>The item with this id, or null. The slot tells items and facewear apart.</summary>
    public GearItem? Find(GearSlot slot, uint id)
        => (slot == GearSlot.Facewear ? facewear : items).GetValueOrDefault(id);

    /// <summary>
    /// The item a model in a slot belongs to: <paramref name="likely"/> if that one has this model,
    /// otherwise the oldest item that does. A model no item uses gets a nameless stand-in.
    /// </summary>
    public GearItem Identify(GearSlot slot, ulong model, uint likely = 0)
    {
        if (model == 0) return GearItem.Nothing;

        var home = Home(slot);
        if (likely != 0 && Find(slot, likely) is { } item)
        {
            if (item.Model == model) return item;
            if (home == GearSlot.OffHand && item.OffHandModel == model) return item;
        }

        if (byModel.TryGetValue((home, model), out var known)) return known;
        if (home == GearSlot.OffHand && byOffHandModel.TryGetValue(model, out known)) return known;
        return new GearItem { Name = "Unknown piece", EnglishName = "Unknown piece", Model = model, DyeChannels = 2 };
    }
}
