using System;
using System.Collections.Generic;
using Dalamud.Configuration;
using MirageAtelier.Gear;

namespace MirageAtelier;

public enum SortOrder
{
    Newest,
    Oldest,
    ItemLevel,
    Name,
}

[Serializable]
public class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    /// <summary>Starred items (rows of the Item sheet).</summary>
    public HashSet<uint> Favorites { get; set; } = [];

    /// <summary>Starred facewear, apart because its row numbers overlap with the items'.</summary>
    public HashSet<uint> FavoriteFacewear { get; set; } = [];

    public SortOrder Sort { get; set; } = SortOrder.Newest;

    /// <summary>Of pieces that look exactly the same, the grid shows only one.</summary>
    public bool HideDuplicates { get; set; }

    public PeopleSort PeopleSort { get; set; } = PeopleSort.Nearest;

    /// <summary>The list of characters is on the left of the window, and not on the right.</summary>
    public bool PeopleOnLeft { get; set; }

    /// <summary>The game's character window has a button for Mirage Atelier.</summary>
    public bool CharacterButton { get; set; } = true;

    /// <summary>
    /// The window got its first size and place. From then on the game's own window scale and where
    /// you leave it count.
    /// </summary>
    public bool WindowPlaced { get; set; }
}
