using System;
using System.Numerics;
using FFXIVClientStructs.FFXIV.Component.GUI;
using KamiToolKit.Core.Extensions;
using KamiToolKit.UI.Nodes;
using KamiToolKit.UI.Nodes.Simplified;
using Lumina.Text.ReadOnly;
using MirageAtelier.Gear;

namespace MirageAtelier.Native;

/// <summary>
/// A piece of gear as the mirage plates show it: the item's icon in their flat grey frame, or the
/// slot's symbol when it's empty. Any size, and good for other pictures too.
/// </summary>
public sealed class GearPictureNode : ResNode
{
    // The mirage plate's own proportions: a 40 icon inside a 48 frame.
    private const float FullSize = 48f;

    private readonly IconImageNode icon;
    private readonly SimpleImageNode frame;
    private readonly SimpleImageNode? symbol;

    private bool hovered;

    /// <summary>The mouse is on it. It only knows after <see cref="WatchMouse"/>.</summary>
    public bool IsHovered => hovered && IsVisible;

    /// <summary>Writes the tooltip when the mouse is on the picture. Needs <see cref="Art.TooltipLater"/>.</summary>
    public Func<ReadOnlySeString>? Describe { get; set; }

    /// <param name="hasSymbol">Whether it can show the symbol of an empty slot.</param>
    public GearPictureNode(bool hasSymbol = false)
    {
        icon = new IconImageNode { Size = new Vector2(40f), IsVisible = false };
        icon.AttachNode(this);

        frame = Art.Image(Art.PlateSlots, Art.PlateFrame, new Vector2(FullSize));
        frame.AttachNode(this);

        if (!hasSymbol) return;
        symbol = Art.Image(Art.Character, Vector2.Zero, new Vector2(32f));
        symbol.IsVisible = false;
        symbol.AttachNode(this);
    }

    public void Show(GearItem item, bool faded = false) => ShowIcon(item.Icon, faded);

    /// <param name="id">The icon's number, or 0 for only the frame.</param>
    public void ShowIcon(uint id, bool faded = false)
    {
        symbol?.IsVisible = false;
        icon.IsVisible = id != 0;
        if (id != 0) icon.IconId = id;
        icon.Alpha = faded ? 0.45f : 1f;
    }

    public void ShowEmpty(GearSlot slot)
    {
        icon.IsVisible = false;
        symbol?.IsVisible = true;
        symbol?.TextureCoordinates = SymbolOf(slot);
    }

    /// <summary>Call it before it's hidden for the first time, or it never reacts to the mouse.</summary>
    public unsafe void WatchMouse(Action onRightClick)
    {
        AddEvent(AtkEventType.MouseOver, () => hovered = true);
        AddEvent(AtkEventType.MouseOut, LoseMouse);
        AddEvent(AtkEventType.MouseClick, (_, _, _, _, data) =>
        {
            if (data->IsRightClick) onRightClick();
        });
    }

    /// <summary>A node that is hidden or somewhere else isn't always told that the mouse left.</summary>
    public void LoseMouse() => hovered = false;

    public override void ShowTooltip()
    {
        if (Describe != null) TextTooltip = Describe();
        base.ShowTooltip();
    }

    protected override void OnSizeChanged()
    {
        base.OnSizeChanged();

        var scale = Width / FullSize;
        icon.Position = new Vector2(4f, 3f) * scale;
        icon.Size = new Vector2(40f) * scale;
        frame.Size = Size;
        symbol?.Position = new Vector2(8f, 7f) * scale;
        symbol?.Size = new Vector2(32f) * scale;
    }

    private static Vector2 SymbolOf(GearSlot slot) => slot switch
    {
        GearSlot.MainHand => new Vector2(0f, 72f),
        GearSlot.OffHand => new Vector2(32f, 72f),
        GearSlot.Head => new Vector2(64f, 72f),
        GearSlot.Body => new Vector2(96f, 72f),
        GearSlot.Hands => new Vector2(128f, 72f),
        GearSlot.Legs => new Vector2(192f, 72f),
        GearSlot.Feet => new Vector2(0f, 104f),
        GearSlot.Ears => new Vector2(32f, 104f),
        GearSlot.Neck => new Vector2(64f, 104f),
        GearSlot.Wrists => new Vector2(96f, 104f),
        GearSlot.Facewear => new Vector2(0f, 188f),
        _ => new Vector2(128f, 104f), // both rings
    };
}
