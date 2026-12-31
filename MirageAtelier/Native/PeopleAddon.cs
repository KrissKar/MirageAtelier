using System;
using FFXIVClientStructs.FFXIV.Component.GUI;
using KamiToolKit.Core.Primitives;

namespace MirageAtelier.Native;

/// <summary>
/// The window with the characters around you. It can't be moved by itself: it always stands right next to the
/// Mirage Atelier window, on the side you chose, as if it were a part of that. What's in it is
/// <see cref="PeopleNode"/>.
/// </summary>
public sealed unsafe class PeopleAddon : NativeAddon
{
    private readonly Atelier atelier;
    private readonly Shelf shelf;
    private PeopleNode? content;

    /// <param name="shelf">Has the <see cref="PeopleNode"/>.</param>
    public PeopleAddon(Atelier atelier, Shelf shelf)
    {
        this.atelier = atelier;
        this.shelf = shelf;
        Size = PeopleNode.WindowSize;
        CreateWindowNode = () => new PlateWindowNode(hasTitle: false) { NodeId = 2 };
        OpenInBounds = false;
        RememberClosePosition = false;
        // Its place and its scale are those of the other window.
        EnableContextMenu = false;
    }

    /// <summary>The window this one stands next to, while that is open.</summary>
    public AtkUnitBase* Neighbor { get; set; }

    protected override void OnSetup(AtkUnitBase* addon, Span<AtkValue> atkValueSpan)
    {
        content = (PeopleNode)shelf.Take();
        content.Refresh(Environment.TickCount64);
        content.AttachNode(this);
        Follow(addon);
    }

    protected override void OnUpdate(AtkUnitBase* addon)
    {
        Follow(addon);
        // What can be clicked changes with what is shown.
        if (content != null && content.Refresh(Environment.TickCount64)) addon->UpdateCollisionNodeList(false);
    }

    // Once more when everything has its place for this frame, so the two move as one.
    protected override void OnDraw(AtkUnitBase* addon) => Follow(addon);

    protected override void OnFinalize(AtkUnitBase* addon)
    {
        // For when it was closed by its own button or with Escape.
        atelier.CloseList();
        // The game deletes the nodes with the window.
        if (content != null) shelf.Return();
        content = null;
    }

    private void Follow(AtkUnitBase* addon)
    {
        if (Neighbor == null) return;

        var scale = Neighbor->Scale;
        if (MathF.Abs(addon->Scale - scale) > 0.001f) addon->SetScale(scale / AtkUnitBase.GetGlobalUIScale(), true);

        var x = (short)(Neighbor->X + OffsetAt(scale, atelier.IsListOnLeft));
        if (addon->X != x || addon->Y != Neighbor->Y) addon->SetPosition(x, Neighbor->Y);
    }

    /// <summary>How far to the right of the other window this one starts. Less than nothing on its left side.</summary>
    public static float OffsetAt(float scale, bool onLeft)
    {
        // Both have some empty space around them, which overlaps here.
        const float overlap = PlatePanelNode.Margin * 2f - 2f;
        return MathF.Round((onLeft ? overlap - PeopleNode.WindowSize.X : Layout.Window.X - overlap) * scale);
    }
}
