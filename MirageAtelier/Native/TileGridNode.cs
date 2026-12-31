using System;
using System.Collections.Generic;
using System.Numerics;

namespace MirageAtelier.Native;

/// <summary>One row of a grid: the items from <paramref name="start"/> on, as many as fit across.</summary>
public sealed class TileRow<T>(IReadOnlyList<T> items, int start) where T : class
{
    public T? this[int column] => start + column < items.Count ? items[start + column] : null;
}

/// <summary>A row of tiles. The row itself does nothing, its tiles do.</summary>
public abstract class TileRowNode<T, TTile> : RowNode<TileRow<T>>, ITileRow where T : class where TTile : GearTileNode
{
    protected readonly TTile[] Tiles = new TTile[Layout.Columns];

    /// <param name="make">Makes the tile of a column.</param>
    protected TileRowNode(Func<int, TTile> make)
    {
        for (var i = 0; i < Tiles.Length; i++)
        {
            var column = i;
            Later(() =>
            {
                Tiles[column] = make(column);
                Tiles[column].X = column * Layout.TilePitch;
                Tiles[column].AttachNode(this);
            });
        }
    }

    public Vector2? PlaceOfLit
    {
        get
        {
            foreach (var tile in Tiles)
                if (tile is { IsVisible: true, IsLit: true }) return Position + tile.Position;
            return null;
        }
    }

    public (GearTileNode Tile, Vector2 Place)? Hovered
    {
        get
        {
            foreach (var tile in Tiles)
                if (tile.IsHovered) return (tile, Position + tile.Position);
            return null;
        }
    }

    public override void Moved()
    {
        foreach (var tile in Tiles) tile.LoseMouse();
    }
}

/// <summary>Where the golden glow of a row belongs.</summary>
public interface ITileRow
{
    /// <summary>The place of the chosen tile, if it's in this row.</summary>
    Vector2? PlaceOfLit { get; }

    /// <summary>The tile under the mouse and its place, if it's in this row.</summary>
    (GearTileNode Tile, Vector2 Place)? Hovered { get; }
}

/// <summary>
/// A scrolling grid of tiles. It only has the rows that fit and reuses them, so thousands of pieces need eleven
/// rows of tiles.
/// </summary>
public sealed class TileGridNode<T, TRow> : SlicedNode where T : class where TRow : RowNode<TileRow<T>>, ITileRow
{
    private readonly StackListNode<TileRow<T>, TRow> list;
    private readonly GlowRimNode chosen = new(Layout.TileSize);
    private readonly GlowRimNode hovered = new(Layout.TileSize);

    /// <param name="rows">How many rows it has.</param>
    /// <param name="onScrolled">Called when something else can be clicked.</param>
    public TileGridNode(int rows, Func<TRow> makeRow, Action onScrolled)
    {
        Size = new Vector2(Layout.AreaWidth, rows * Layout.TilePitch);
        list = new StackListNode<TileRow<T>, TRow>(Size, Layout.TilePitch, _ => Layout.TilePitch, makeRow) { OnScrolled = onScrolled };
        list.AttachNode(this);
        // Over all of the tiles.
        chosen.AttachNode(this);
        hovered.AttachNode(this);
        Later(list.MakeMore);
    }

    /// <summary>The tile under the mouse, and its place in here.</summary>
    public (GearTileNode Tile, Vector2 Place)? Hovered { get; private set; }

    /// <summary>What to say when there is nothing in it.</summary>
    public string Message
    {
        set => list.Message = value;
    }

    public void Show(IReadOnlyList<T> items, bool samePlace)
    {
        var rows = new List<TileRow<T>>(items.Count / Layout.Columns + 1);
        for (var start = 0; start < items.Count; start += Layout.Columns) rows.Add(new TileRow<T>(items, start));
        list.Show(rows, samePlace);
    }

    /// <summary>Call when something about the items changed.</summary>
    public void Refresh() => list.Refresh();

    /// <summary>Every frame: the glow follows the mouse, and the chosen one while the list scrolls.</summary>
    public void OnFrame()
    {
        Vector2? lit = null;
        Hovered = null;
        foreach (var row in list.InView)
        {
            lit ??= row.PlaceOfLit;
            Hovered ??= row.Hovered;
        }

        chosen.Around(lit);
        hovered.Around(Hovered?.Place);
    }
}
