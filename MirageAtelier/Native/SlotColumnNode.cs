using System;
using System.Linq;
using System.Numerics;
using MirageAtelier.Gear;

namespace MirageAtelier.Native;

/// <summary>
/// The two columns on the left: every slot with what it shows now. What goes where is the mirage
/// plate's order, with its right column next to the left one.
/// </summary>
public sealed class SlotColumnNode : SlicedNode, IPart
{
    private static readonly GearSlot[][] Columns =
    [
        [GearSlot.MainHand, GearSlot.Head, GearSlot.Body, GearSlot.Hands, GearSlot.Legs, GearSlot.Feet, GearSlot.Facewear],
        [GearSlot.OffHand, GearSlot.Ears, GearSlot.Neck, GearSlot.Wrists, GearSlot.RightRing, GearSlot.LeftRing],
    ];

    private readonly Atelier atelier;
    private readonly SlotNode[] slots = new SlotNode[GearSlots.Count];
    private readonly DyeButtonNode[] dyeButtons = new DyeButtonNode[GearSlots.Count];
    private readonly GlowRimNode chosen = new(Layout.SlotSize);
    private readonly GlowRimNode hovered = new(Layout.SlotSize);

    public SlotColumnNode(Atelier atelier)
    {
        this.atelier = atelier;
        foreach (var slot in GearSlots.All)
        {
            Later(() =>
            {
                slots[(int)slot] = new SlotNode(atelier, slot) { Position = PlaceOf(slot) };
                slots[(int)slot].AttachNode(this);
            });
        }

        Later(() =>
        {
            chosen.AttachNode(this);
            hovered.AttachNode(this);
        });

        // After the slots, so these take the clicks, and after the glow.
        foreach (var slot in GearSlots.All)
        {
            Later(() =>
            {
                dyeButtons[(int)slot] = new DyeButtonNode
                {
                    Position = PlaceOf(slot) + new Vector2(1f, 0f),
                    TextTooltip = "Dye",
                    OnClick = () => atelier.ToggleDyes(slot),
                };
                dyeButtons[(int)slot].AttachNode(this);
            });
        }
    }

    public static Vector2 PlaceOf(GearSlot slot)
    {
        var column = Array.FindIndex(Columns, c => c.Contains(slot));
        var row = Array.IndexOf(Columns[column], slot);
        return new Vector2(Layout.SlotX, Layout.Top) + new Vector2(column, row) * Layout.SlotPitch;
    }

    public void Refresh()
    {
        foreach (var slot in GearSlots.All)
        {
            slots[(int)slot].Refresh();
            dyeButtons[(int)slot].IsVisible = atelier.DyesOf(slot) > 0;
            dyeButtons[(int)slot].IsOpen = atelier.AreDyesOpen(slot);
        }

        chosen.Around(Array.Find(slots, s => s.IsLit)?.Position);
    }

    /// <summary>Every frame: the glow follows the mouse.</summary>
    public void OnFrame() => hovered.Around(Array.Find(slots, s => s.IsHovered)?.Position);

    public Pointed? PointedAt => Array.Find(slots, s => s.IsHovered)?.PointedAt;
}

/// <summary>A mirage plate slot: the piece, with its dyes in the corner.</summary>
public sealed class SlotNode : GearTileNode
{
    private readonly Atelier atelier;
    private readonly GearSlot slot;

    public SlotNode(Atelier atelier, GearSlot slot) : base(Layout.SlotSize, hasSymbol: true)
    {
        this.atelier = atelier;
        this.slot = slot;
        TextTooltip = Art.TooltipLater;
        OnClick = () => atelier.Select(slot);
        OnRightClick = () =>
        {
            if (atelier.RemoveHint(slot) == null || atelier.IsShiftDown()) atelier.KeepItem();
            else atelier.Remove(slot);
        };
    }

    private bool ComesWithWeapon => atelier.Look.ComesWith(slot) != null;

    /// <summary>For the popup about the piece in it. Null when it has none, or one that's no item.</summary>
    public Pointed? PointedAt
    {
        get
        {
            var piece = atelier.Look.Shown(slot);
            if (piece.Item.Id == 0) return null;
            var remove = atelier.RemoveHint(slot);
            return new Pointed(piece, ComesWithWeapon ? "Comes with the main hand weapon." : remove, RightClickIsTaken: remove != null);
        }
    }

    public void Refresh()
    {
        var piece = atelier.Look.Shown(slot);
        if (piece.Item.IsNothing) Picture.ShowEmpty(slot);
        else Picture.Show(piece.Item, faded: ComesWithWeapon);
        ShowDyes(atelier.Catalog, ComesWithWeapon ? null : piece);
        IsLit = slot == atelier.Slot && atelier.Page == Page.Equipment;
    }

    public override void ShowTooltip()
    {
        // Then the popup says it all.
        var item = atelier.Look.Shown(slot).Item;
        if (item.Id != 0) return;

        TextTooltip = Art.Lines(
            slot.Label(),
            item.IsNothing ? "Empty" : item.Name,
            ComesWithWeapon ? "Comes with the main hand weapon." : atelier.RemoveHint(slot));
        base.ShowTooltip();
    }
}
