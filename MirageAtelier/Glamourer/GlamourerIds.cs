using MirageAtelier.Gear;

namespace MirageAtelier.Glamourer;

/// <summary>
/// Glamourer's item ids. Mostly the game's own, with special ones for an empty slot and for a model
/// that no item uses.
/// </summary>
public static class GlamourerIds
{
    // A model written into an id: this bit, the set and weapon type in the low 32 bits, then the variant.
    private const ulong CustomFlag = 1UL << 48;

    // Just under the highest 32 bit number are the ids for "nothing" and "smallclothes", one per slot.
    private const ulong FirstEmpty = uint.MaxValue - 1024;

    /// <summary>The id for an item in a slot. 0 means nothing.</summary>
    public static ulong Of(GearSlot slot, GearItem item)
    {
        var model = item.ModelIn(slot);
        if (model == 0) return 0;

        // Gauntlets that come with a weapon are no item of their own.
        var isItem = item.Id != 0 && (slot != GearSlot.Hands || item.GauntletModel == 0);
        if (isItem || slot == GearSlot.Facewear) return item.Id;
        return CustomFlag | (slot.IsWeapon() ? model & 0xFF_FFFF_FFFF : (model & 0xFFFF) | (((model >> 16) & 0xFF) << 32));
    }

    /// <summary>The item behind an id, or null for one we don't know.</summary>
    public static GearItem? Find(ItemCatalog catalog, GearSlot slot, ulong id)
    {
        if (id == 0 || id is > FirstEmpty and <= uint.MaxValue) return GearItem.Nothing;

        var custom = (id & CustomFlag) != 0;
        if (slot == GearSlot.Facewear)
        {
            if (custom) return catalog.Identify(slot, id & 0xFFFFFF);
            var row = (uint)(id & 0xFFFF);
            return row == 0 ? GearItem.Nothing : catalog.Find(slot, row);
        }

        if (custom) return catalog.Identify(slot, slot.IsWeapon() ? id & 0xFF_FFFF_FFFF : (id & 0xFFFF) | (((id >> 32) & 0xFF) << 16));
        return id < CustomFlag ? catalog.Find(slot, (uint)id) : null;
    }
}
