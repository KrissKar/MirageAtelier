using System.Collections.Generic;

namespace MirageAtelier.Sources;

/// <summary>One way to get an item, or one thing it takes.</summary>
/// <param name="Icon">The picture in front of it.</param>
public sealed record Source(uint Icon, string Text)
{
    /// <summary>A second, quieter line: who has it and where.</summary>
    public string? Detail { get; init; }

    public Link? Link { get; init; }

    /// <summary>What it takes and where that's from, or the places it's found in.</summary>
    public IReadOnlyList<Source> Needs { get; init; } = [];
}

/// <summary>What a click on a source opens. That's always one of the game's own windows.</summary>
/// <param name="Name">The word that says so.</param>
public abstract record Link(string Name);

/// <summary>A row of the Recipe sheet, in the crafting log.</summary>
public sealed record RecipeLink(uint Recipe) : Link("Recipe");

/// <summary>A flag on the map.</summary>
public sealed record MapLink(Place Place) : Link("Map");

/// <summary>The map of a place that is all about it, without a flag.</summary>
public sealed record WholeMapLink(uint Territory, uint Map) : Link("Map");

/// <summary>A row of the ContentFinderCondition sheet, in the duty finder.</summary>
public sealed record DutyLink(uint Duty) : Link("Duty");

public sealed record AchievementLink(uint Achievement) : Link("Achievement");

/// <summary>An item in the gathering log.</summary>
public sealed record GatheringLink(uint Item) : Link("Gathering");

/// <summary>An item in the fish guide.</summary>
public sealed record FishLink(uint Item, bool IsSpearfishing) : Link("Fishing");

/// <summary>A row of the MainCommand sheet: something in the game's main menu.</summary>
public sealed record MenuLink(uint Command) : Link("Duty");
