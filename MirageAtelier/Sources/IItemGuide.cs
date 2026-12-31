using System;
using System.Collections.Generic;

namespace MirageAtelier.Sources;

/// <summary>What the item popup asks: where something is from, what it costs, and to open what's behind a link.</summary>
public interface IItemGuide
{
    /// <summary>Goes up when it knows more about where things are from.</summary>
    int Version { get; }

    /// <summary>"Lv80～" or "Lv. 80", as the game writes it.</summary>
    string LevelText(int level);

    /// <summary>The ways to get an item, or null while it's still reading the game's files.</summary>
    IReadOnlyList<Source>? SourcesOf(uint item);

    /// <param name="ask">Whether to look it up when it isn't known yet.</param>
    Market PriceOf(uint item, bool ask);

    void Open(Link link);

    /// <summary>For the log: how long the popup took for a new piece.</summary>
    void Filled(TimeSpan time);
}

public enum MarketState
{
    Waiting,
    NoAnswer,
    NotForSale,
    ForSale,
}

/// <summary>The cheapest one on the market.</summary>
/// <param name="World">The name of the world it's on.</param>
public readonly record struct Market(MarketState State, long Gil = 0, string World = "");
