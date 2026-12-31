using System;

namespace MirageAtelier.Gear;

/// <summary>What is simply on or off: the mirage plate's three round switches in its order, and being wet.</summary>
public enum Toggle
{
    /// <summary>The weapon shows while it's sheathed.</summary>
    Weapon,

    /// <summary>The headgear shows.</summary>
    Hat,

    /// <summary>The headgear's visor is in its other position.</summary>
    Visor,

    /// <summary>The character looks like they were in the water.</summary>
    Wet,
}

public static class Toggles
{
    public static readonly Toggle[] All = Enum.GetValues<Toggle>();
    public static readonly int Count = All.Length;
}
