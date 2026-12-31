using System.Numerics;
using Lumina.Excel.Sheets;

namespace MirageAtelier.Sources;

/// <summary>A spot in the world: rows of the TerritoryType and Map sheets, and where in there.</summary>
public readonly record struct Place(uint Territory, uint Map, Vector3 Position)
{
    /// <param name="x">As the map shows it, from 1 to 42.</param>
    /// <param name="y">As the map shows it, from 1 to 42.</param>
    public static Place OnMap(uint territory, Map map, float x, float y)
        => new(territory, map.RowId, new Vector3(World(x, map.SizeFactor, map.OffsetX), 0f, World(y, map.SizeFactor, map.OffsetY)));

    private static float World(float shown, ushort size, short offset) => (shown - 1f - 2048f / size) / 0.02f - offset;
}
