using System.Numerics;
using KamiToolKit.UI.Nodes.Simplified;
using MirageAtelier.Gear;

namespace MirageAtelier.Native;

/// <summary>A row of gear, with a star on every piece.</summary>
public sealed class GearRowNode : TileRowNode<GearItem, GridTileNode>
{
    private const float StarSize = 21f;

    private readonly Atelier atelier;
    private readonly StarNode[] stars = new StarNode[Layout.Columns];

    public GearRowNode(Atelier atelier) : base(_ => new GridTileNode())
    {
        this.atelier = atelier;

        // Top left: the dye circles are on the right. After all the tiles, so the stars take the clicks.
        for (var i = 0; i < stars.Length; i++)
        {
            var column = i;
            Later(() =>
            {
                Tiles[column].OnClick = () => Wear(column);
                Tiles[column].OnRightClick = atelier.KeepItem;
                stars[column] = new StarNode
                {
                    Position = new Vector2(column * Layout.TilePitch + 1f, 0f),
                    Size = new Vector2(StarSize),
                    FontSize = 14,
                    TextTooltip = Art.TooltipLater,
                    OnClick = () => ToggleFavorite(column),
                };
                stars[column].AttachNode(this);
            });
        }
    }

    protected override void Fill(TileRow<GearItem> row)
    {
        var worn = atelier.Piece;
        for (var i = 0; i < Tiles.Length; i++)
        {
            var item = row[i];
            stars[i].IsVisible = item != null;
            if (item == null)
            {
                Tiles[i].Hide();
                continue;
            }

            Tiles[i].IsVisible = true;
            Tiles[i].Show(atelier, item, atelier.Filter.IsWorn(item, worn.Item) ? worn : null);
            stars[i].IsOn = atelier.Filter.IsFavorite(atelier.Slot, item);
        }
    }

    private void Wear(int column)
    {
        if (Item?[column] is { } item) atelier.Look.Wear(atelier.Slot, item);
    }

    private void ToggleFavorite(int column)
    {
        if (Item?[column] is { } item) atelier.ToggleFavorite(item);
    }
}

/// <summary>A piece in the grid. The one you're wearing glows, has a check mark and shows its dyes.</summary>
public sealed class GridTileNode : GearTileNode
{
    private readonly SimpleImageNode check;

    public GridTileNode() : base(Layout.TileSize)
    {
        check = Art.Image(Art.ListIcons, Art.Check, new Vector2(24f));
        check.Size = new Vector2(20f);
        check.Position = new Vector2(27f, 26f);
        check.IsVisible = false;
        check.AttachNode(Body);
    }

    /// <summary>The piece in it, with its dyes when it's worn.</summary>
    public Piece? Shown { get; private set; }

    /// <param name="worn">The piece as it's worn, with its dyes, or null when it isn't.</param>
    public void Show(Atelier atelier, GearItem item, Piece? worn)
    {
        Shown = worn ?? new Piece(item);
        IsLit = worn != null;
        Picture.Show(item);
        ShowDyes(atelier.Catalog, Shown);
        check.IsVisible = worn != null;
    }
}
