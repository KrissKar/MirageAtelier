using System.Collections.Generic;
using System.Linq;
using Dalamud.Game;
using Dalamud.Plugin.Services;
using Lumina.Data.Structs.Excel;
using Lumina.Excel;
using Lumina.Excel.Sheets;

namespace MirageAtelier.Gear;

/// <summary>
/// Builds the <see cref="ItemCatalog"/> from the game's own data sheets, so new gear shows up by
/// itself after a patch. Takes a moment: run it in the background.
/// </summary>
public static class GameData
{
    // Icons of the ClassJob rows, without a frame.
    private const uint JobIcons = 62000;

    // Rows of ClassJobCategory that tell the kinds of job apart.
    private const uint DiscipleOfMagic = 31;
    private const uint DiscipleOfTheLand = 32;
    private const uint DiscipleOfTheHand = 33;

    // What using an item does, a row of the Action sheet that isn't really there.
    private const uint LearnGlasses = 37312;

    public static ItemCatalog Load(IDataManager data)
    {
        var gear = Items(data).Concat(Facewear(data));
        return new ItemCatalog(gear, Dyes(data), Jobs(data));
    }

    private static IEnumerable<(GearSlot Slot, GearItem Item)> Items(IDataManager data)
    {
        var english = data.Language == ClientLanguage.English ? null : data.GetExcelSheet<Item>(ClientLanguage.English);
        var jobMasks = JobMasks(data);
        // Thousands of items share these.
        var jobs = data.GetExcelSheet<ClassJobCategory>().ToDictionary(row => row.RowId, row => row.Name.ExtractText());
        var kinds = data.GetExcelSheet<ItemUICategory>().ToDictionary(row => row.RowId, row => row.Name.ExtractText());

        foreach (var row in data.GetExcelSheet<Item>())
        {
            if (row.ModelMain == 0 || row.EquipSlotCategory.RowId == 0) continue;
            var name = row.Name.ExtractText();
            if (name.Length == 0 || row.EquipSlotCategory.ValueNullable is not { } where) continue;

            var slots = SlotsOf(where);
            if (slots.Length == 0) continue;

            var item = new GearItem
            {
                Id = row.RowId,
                Name = name,
                EnglishName = english?.GetRowOrDefault(row.RowId)?.Name.ExtractText() is { Length: > 0 } text ? text : name,
                Icon = row.Icon,
                Model = slots[0].IsWeapon() ? row.ModelMain & 0xFFFF_FFFF_FFFF : row.ModelMain & 0xFFFFFF,
                SubModel = slots[0].IsWeapon() ? row.ModelSub & 0xFFFF_FFFF_FFFF : 0,
                DyeChannels = row.DyeCount,
                EquipLevel = row.LevelEquip,
                ItemLevel = row.LevelItem.RowId,
                Jobs = jobMasks.GetValueOrDefault(row.ClassJobCategory.RowId),
                JobsText = jobs.GetValueOrDefault(row.ClassJobCategory.RowId, string.Empty),
                Kind = kinds.GetValueOrDefault(row.ItemUICategory.RowId, string.Empty),
                Rarity = row.Rarity,
                Origin = row.RowId,
                IsOnMarket = row.ItemSearchCategory.RowId != 0,
                Wearers = WearersOf(row.EquipRestriction),
                Covers = CoversOf(where),
            };
            foreach (var slot in slots) yield return (slot, item);
        }
    }

    private static GearSlot[] SlotsOf(EquipSlotCategory where)
    {
        if (where.MainHand > 0) return where.OffHand > 0 ? [GearSlot.MainHand, GearSlot.OffHand] : [GearSlot.MainHand];
        if (where.OffHand > 0) return [GearSlot.OffHand];
        if (where.Head > 0) return [GearSlot.Head];
        if (where.Body > 0) return [GearSlot.Body];
        if (where.Gloves > 0) return [GearSlot.Hands];
        if (where.Legs > 0) return [GearSlot.Legs];
        if (where.Feet > 0) return [GearSlot.Feet];
        if (where.Ears > 0) return [GearSlot.Ears];
        if (where.Neck > 0) return [GearSlot.Neck];
        if (where.Wrists > 0) return [GearSlot.Wrists];
        if (where.FingerR > 0 || where.FingerL > 0) return [GearSlot.RightRing];
        return [];
    }

    /// <summary>The armour slots an item blocks (marked -1): a robe that includes the legs.</summary>
    private static ushort CoversOf(EquipSlotCategory where)
    {
        var covers = 0;
        if (where.Head < 0) covers |= 1 << (int)GearSlot.Head;
        if (where.Body < 0) covers |= 1 << (int)GearSlot.Body;
        if (where.Gloves < 0) covers |= 1 << (int)GearSlot.Hands;
        if (where.Legs < 0) covers |= 1 << (int)GearSlot.Legs;
        if (where.Feet < 0) covers |= 1 << (int)GearSlot.Feet;
        return (ushort)covers;
    }

    private static ushort WearersOf(RowRef<EquipRaceCategory> restriction)
    {
        if (restriction.RowId == 0 || restriction.ValueNullable is not { } who) return GearItem.Everyone;
        bool[] bits = [who.Hyur, who.Elezen, who.Lalafell, who.Miqote, who.Roegadyn, who.AuRa, who.Hrothgar, who.Viera, who.Male, who.Female];
        var mask = 0;
        for (var i = 0; i < bits.Length; i++)
            if (bits[i]) mask |= 1 << i;
        return (ushort)mask;
    }

    /// <summary>
    /// The jobs in each ClassJobCategory. The sheet has a yes or no for every job, in ClassJob order,
    /// and reading them by position means a new job needs no change here.
    /// </summary>
    private static Dictionary<uint, ulong> JobMasks(IDataManager data)
    {
        var sheet = data.GetExcelSheet<RawRow>(name: "ClassJobCategory");
        var offsets = sheet.Columns.Where(c => c.Type == ExcelColumnDataType.Bool).Select(c => c.Offset).Order().Take(64).ToArray();
        var masks = new Dictionary<uint, ulong>();
        foreach (var row in sheet)
        {
            var mask = 0UL;
            for (var job = 0; job < offsets.Length; job++)
                if (row.ReadBool(offsets[job])) mask |= 1UL << job;
            masks[row.RowId] = mask;
        }

        return masks;
    }

    private static IEnumerable<(GearSlot Slot, GearItem Item)> Facewear(IDataManager data)
    {
        var english = data.Language == ClientLanguage.English ? null : data.GetExcelSheet<Glasses>(ClientLanguage.English);
        var glasses = data.GetExcelSheet<Glasses>();
        // One item teaches you all the colours of a style.
        var teachers = new Dictionary<uint, Item>();
        foreach (var item in data.GetExcelSheet<Item>())
        {
            if (item.ItemAction.ValueNullable?.Action.RowId != LearnGlasses || glasses.GetRowOrDefault(item.AdditionalData.RowId) is not { } learned) continue;
            teachers.TryAdd(learned.Style.RowId, item);
        }

        foreach (var row in glasses)
        {
            var name = row.Name.ExtractText();
            if (name.Length == 0 || row.Model == 0) continue;
            Item? teacher = teachers.TryGetValue(row.Style.RowId, out var found) ? found : null;
            yield return (GearSlot.Facewear, new GearItem
            {
                Id = row.RowId,
                Name = name,
                EnglishName = english?.GetRowOrDefault(row.RowId)?.Name.ExtractText() is { Length: > 0 } text ? text : name,
                Icon = (uint)row.Icon,
                Model = row.Model & 0xFFFFFF,
                Jobs = ulong.MaxValue,
                Kind = teacher?.Name.ExtractText() ?? string.Empty,
                Origin = teacher?.RowId ?? 0,
                IsOnMarket = teacher is { ItemSearchCategory.RowId: not 0 },
            });
        }
    }

    private static IEnumerable<DyeColor> Dyes(IDataManager data)
    {
        foreach (var row in data.GetExcelSheet<Stain>())
        {
            var name = row.Name.ExtractText();
            if (row.RowId is 0 or > byte.MaxValue || row.Color == 0 || name.Length == 0) continue;

            // The sheet has 0xRRGGBB, ImGui wants 0xAABBGGRR.
            var color = 0xFF000000 | ((row.Color & 0xFF) << 16) | (row.Color & 0xFF00) | ((row.Color >> 16) & 0xFF);
            yield return new DyeColor((byte)row.RowId, name, color, row.Shade, row.SubOrder, row.IsMetallic);
        }
    }

    private static IEnumerable<JobInfo> Jobs(IDataManager data)
    {
        foreach (var row in data.GetExcelSheet<ClassJob>())
        {
            var name = row.Name.ExtractText();
            if (row.RowId is 0 or > 63 || name.Length == 0) continue;

            var kind = row.ClassJobCategory.RowId;
            var crafts = kind is DiscipleOfTheHand or DiscipleOfTheLand;
            // A starting class (Gladiator) wears what its job (Paladin) wears.
            if (row.JobIndex == 0 && !crafts) continue;

            var line = kind switch
            {
                DiscipleOfTheHand => 5,
                DiscipleOfTheLand => 6,
                _ => row.Role switch
                {
                    1 => 0, // tanks
                    4 => 1, // healers
                    2 => 2, // melee
                    _ => kind == DiscipleOfMagic ? 4 : 3,
                },
            };
            yield return new JobInfo(row.RowId, name, row.Abbreviation.ExtractText(), JobIcons + row.RowId, line);
        }
    }
}
