using System.Collections.Generic;
using System.Numerics;
using MirageAtelier.Gear;

namespace MirageAtelier.Native;

/// <summary>The gear for the chosen slot as a grid of icons.</summary>
public sealed class EquipmentPage : SlicedNode, IPart
{
    private readonly Atelier atelier;
    private readonly TileGridNode<GearItem, GearRowNode> grid;

    // What's in the grid. Nothing at all while there is a message about the weapon.
    private IReadOnlyList<GearItem>? shown;

    public EquipmentPage(Atelier atelier)
    {
        this.atelier = atelier;
        grid = new TileGridNode<GearItem, GearRowNode>(Layout.Rows, () => new GearRowNode(atelier), atelier.Moved)
        {
            Position = new Vector2(Layout.AreaX, Layout.Top),
        };
        grid.AttachNode(this);
        // So that the rows can load their pictures as they are made.
        Later(Refresh);
        Later(grid.MakeMore);
    }

    public void Refresh()
    {
        var filter = atelier.Filter;
        if (atelier.Look.ComesWith(atelier.Slot) is { } weapon)
        {
            grid.Message = $"This comes with {weapon.Item.Name}.\nChange the main hand to change it.";
            if (shown is not { Count: 0 }) grid.Show([], samePlace: false);
            shown = [];
            return;
        }

        var samePlace = filter.Update(atelier.Slot);
        if (ReferenceEquals(shown, filter.Items))
        {
            // Which piece is worn and which are starred.
            grid.Refresh();
            return;
        }

        grid.Message = filter.OnlyFavorites ? "None of your favorites here.\nStar a piece to keep it here."
            : atelier.Slot.IsWeapon() && filter.Search.Length == 0 ? "This character can't hold any other weapon."
            : "Nothing matches.";
        grid.Show(filter.Items, samePlace && shown != null);
        shown = filter.Items;
    }

    public void OnFrame() => grid.OnFrame();

    public Pointed? PointedAt => grid.Hovered is { Tile: GridTileNode { Shown: { } piece } } ? new Pointed(piece) : null;
}
