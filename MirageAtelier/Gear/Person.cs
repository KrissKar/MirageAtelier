namespace MirageAtelier.Gear;

/// <summary>A character the window can show and change: you, or someone around you.</summary>
public sealed class Person(bool isYou)
{
    public bool IsYou { get; } = isYou;

    /// <summary>The game's id for them.</summary>
    public ulong Id { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>What they wear and look like, and what was picked for them in the window.</summary>
    public Look Look { get; } = new();

    /// <summary>They are still around. Always, for you.</summary>
    public bool IsHere { get; set; } = true;

    /// <summary>The window shows them now, so they have to be kept up to date.</summary>
    public bool IsShown { get; set; }
}
