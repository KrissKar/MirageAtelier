using System;

namespace MirageAtelier.Gear;

/// <summary>
/// The slots a character can wear something in. Head to LeftRing are in the order the game numbers
/// them on the drawn character, so <see cref="GearSlots.ModelIndex"/> is a subtraction.
/// </summary>
public enum GearSlot
{
    MainHand,
    OffHand,
    Head,
    Body,
    Hands,
    Legs,
    Feet,
    Ears,
    Neck,
    Wrists,
    RightRing,
    LeftRing,
    Facewear,
}

public static class GearSlots
{
    public static readonly GearSlot[] All = Enum.GetValues<GearSlot>();
    public static readonly int Count = All.Length;

    /// <summary>How many slots are armour or accessories (Head to LeftRing).</summary>
    public const int ArmorCount = 10;

    public static bool IsWeapon(this GearSlot slot) => slot is GearSlot.MainHand or GearSlot.OffHand;

    /// <summary>The game's number for an armour or accessory slot on the drawn character (0 = head).</summary>
    public static int ModelIndex(this GearSlot slot) => slot - GearSlot.Head;

    public static GearSlot FromModelIndex(int index) => GearSlot.Head + index;

    /// <summary>The slot's place in the "equipped items" container, or -1 for facewear.</summary>
    public static int EquippedIndex(this GearSlot slot) => slot switch
    {
        GearSlot.MainHand => 0,
        GearSlot.OffHand => 1,
        GearSlot.Head => 2,
        GearSlot.Body => 3,
        GearSlot.Hands => 4,
        // 5 was the belt.
        GearSlot.Legs => 6,
        GearSlot.Feet => 7,
        GearSlot.Ears => 8,
        GearSlot.Neck => 9,
        GearSlot.Wrists => 10,
        GearSlot.RightRing => 11,
        GearSlot.LeftRing => 12,
        _ => -1,
    };

    public static string Label(this GearSlot slot) => slot switch
    {
        GearSlot.MainHand => "Main hand",
        GearSlot.OffHand => "Off hand",
        GearSlot.RightRing => "Right ring",
        GearSlot.LeftRing => "Left ring",
        _ => slot.ToString(),
    };
}
