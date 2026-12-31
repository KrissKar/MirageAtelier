namespace MirageAtelier.Gear;

/// <summary>One thing that can be worn: an item from the game's data, or a pair of glasses.</summary>
public sealed class GearItem
{
    /// <summary>Row in the Item sheet (Glasses sheet for facewear). 0 for "nothing" and for models no item uses.</summary>
    public uint Id { get; init; }

    public string Name { get; init; } = string.Empty;

    /// <summary>The English name when the game runs in another language, otherwise the same as Name.</summary>
    public string EnglishName { get; init; } = string.Empty;

    public uint Icon { get; init; }

    /// <summary>
    /// The model as the game stores it. Armour and facewear: set in the low 16 bits, variant in the
    /// next 8. Weapons: set, type and variant, 16 bits each.
    /// </summary>
    public ulong Model { get; init; }

    /// <summary>A weapon's second model: the other dagger, a quiver, a monk's gauntlets. 0 if it has none.</summary>
    public ulong SubModel { get; init; }

    /// <summary>How many dyes it takes (0 to 2).</summary>
    public byte DyeChannels { get; init; }

    public byte EquipLevel { get; init; }
    public uint ItemLevel { get; init; }

    /// <summary>The jobs that can equip it, one bit per row of the ClassJob sheet.</summary>
    public ulong Jobs { get; init; }

    /// <summary>What kind of thing it is, as the game writes it ("Body", "Gladiator's Arm").</summary>
    public string Kind { get; init; } = string.Empty;

    /// <summary>1 for what everyone has, 2 green, 3 blue, 4 purple, 7 pink.</summary>
    public byte Rarity { get; init; } = 1;

    /// <summary>
    /// The item to get for it, a row in the Item sheet. The same as <see cref="Id"/>, except for facewear, which
    /// is learned from an item. 0 if there's none.
    /// </summary>
    public uint Origin { get; init; }

    /// <summary>Whether players can sell it (or for facewear, what it's learned from) to each other.</summary>
    public bool IsOnMarket { get; init; }

    /// <summary>The jobs as the game writes them ("All Classes", "WHM SCH AST SGE").</summary>
    public string JobsText { get; init; } = string.Empty;

    /// <summary>Who has a model for it: one bit per race (Hyur first), then male and female.</summary>
    public ushort Wearers { get; init; } = Everyone;

    /// <summary>Slots it covers besides its own (a robe that includes the legs), one bit per <see cref="GearSlot"/>.</summary>
    public ushort Covers { get; init; }

    public const ushort Everyone = 0x3FF;
    private const int MaleBit = 8;
    private const int FemaleBit = 9;

    /// <summary>An empty slot. For the body, hands, legs and feet the game shows smallclothes.</summary>
    public static readonly GearItem Nothing = new() { Name = "Nothing" };

    public bool IsNothing => Model == 0;

    public bool UsableBy(uint job) => job < 64 && (Jobs & (1UL << (int)job)) != 0;

    /// <summary>Whether the game has a model of it for this race and sex. Without one it would be invisible.</summary>
    public bool Fits(byte race, byte sex)
    {
        if (race is < 1 or > 8) return true;
        return (Wearers & (1 << (race - 1))) != 0
            && (Wearers & (1 << (sex == 0 ? MaleBit : FemaleBit))) != 0;
    }

    /// <summary>Everything that decides how it looks when worn. Two pieces with the same are copies of each other.</summary>
    public (ulong Model, ulong SubModel, ushort Covers) Appearance => (Model, SubModel, Covers);

    public bool CoversSlot(GearSlot slot) => (Covers & (1 << (int)slot)) != 0;

    // Monk's older weapons are a special case hardcoded in the game: the second fist is the first
    // one's set + 50, and the second model is a pair of gauntlets worn in the hands slot.

    private bool IsGauntletWeapon => IsGauntletSet((ushort)Model) && SubModel is > 0 and < 0x1_0000_0000;

    public static bool IsGauntletSet(ushort set) => set is > 1600 and <= 1650;

    /// <summary>What this main hand weapon puts in the off hand. 0 if it leaves the off hand alone.</summary>
    public ulong OffHandModel => IsGauntletWeapon ? Model + 50 : SubModel;

    /// <summary>The gauntlets this weapon puts on the hands. 0 for nearly every weapon.</summary>
    public ulong GauntletModel => IsGauntletWeapon ? SubModel & 0xFFFFFF : 0;

    /// <summary>The model it shows in a slot. A weapon has other ones for the off hand and the hands.</summary>
    public ulong ModelIn(GearSlot slot) => slot switch
    {
        GearSlot.OffHand when OffHandModel != 0 => OffHandModel,
        GearSlot.Hands when GauntletModel != 0 => GauntletModel,
        _ => Model,
    };
}

/// <summary>An item in a slot, with its two dyes (rows of the Stain sheet, 0 = undyed).</summary>
public sealed record Piece(GearItem Item, byte Dye1 = 0, byte Dye2 = 0)
{
    public static readonly Piece Empty = new(GearItem.Nothing);

    public byte Dye(int channel) => channel == 0 ? Dye1 : Dye2;

    /// <summary>The dye you can see: none in a channel the item doesn't have.</summary>
    public byte ShownDye(int channel) => channel < Item.DyeChannels ? Dye(channel) : (byte)0;

    public Piece WithDye(int channel, byte dye) => channel == 0 ? this with { Dye1 = dye } : this with { Dye2 = dye };

    /// <summary>What the game wants to draw this in a slot.</summary>
    public ulong ValueIn(GearSlot slot)
    {
        var model = Item.ModelIn(slot);
        return slot.IsWeapon() ? WeaponValue(model, ShownDye(0), ShownDye(1)) : ArmorValue(model, ShownDye(0), ShownDye(1));
    }

    /// <summary>The value the game wants for armour and facewear: set, variant, then the two dyes.</summary>
    public static ulong ArmorValue(ulong model, byte dye1, byte dye2)
        => (model & 0xFFFFFF) == 0 ? 0 : (model & 0xFFFFFF) | ((ulong)dye1 << 24) | ((ulong)dye2 << 32);

    /// <summary>
    /// The value the game wants for weapons: set, type, variant, then the two dyes. An empty hand must
    /// stay completely 0 (the game can crash on a dyed nothing).
    /// </summary>
    public static ulong WeaponValue(ulong model, byte dye1, byte dye2)
        => (model & 0xFFFF_FFFF_FFFF) == 0 ? 0 : (model & 0xFFFF_FFFF_FFFF) | ((ulong)dye1 << 48) | ((ulong)dye2 << 56);
}
