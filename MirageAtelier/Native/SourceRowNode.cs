using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Game.Text;
using FFXIVClientStructs.FFXIV.Component.GUI;
using KamiToolKit.UI.Nodes;
using KamiToolKit.UI.Nodes.Simplified;
using MirageAtelier.Sources;

namespace MirageAtelier.Native;

/// <summary>
/// One row of the item popup: where something is from, and on the right what a click opens. What it takes for
/// that hangs under it, on branches.
/// </summary>
public sealed class SourceRowNode : ResNode
{
    public const float LineHeight = 24f;
    public const float TallHeight = 36f;

    private const float IconSize = 22f;
    private const float Left = 17f;
    private const float Right = ItemPopupNode.RightEdge;
    private const float Indent = 24f;

    // A branch is right of the middle of the icon it hangs from.
    private const float BranchX = Left + IconSize / 2f;

    private readonly SimpleNineGridNode glow;
    private readonly ColorImageNode down = new();
    private readonly ColorImageNode across = new();
    private readonly IconImageNode icon = new() { Size = new Vector2(IconSize) };
    private readonly SteadyTextNode text;
    private readonly SteadyTextNode detail;
    private readonly SteadyTextNode link;
    private readonly CollisionNode clicks = new();

    /// <summary>How wide each word is with its arrow. There are only a few, and measuring takes a while.</summary>
    private static readonly Dictionary<string, float> LinkWidths = [];

    private Source? source;

    /// <param name="open">Opens what's behind a link.</param>
    public SourceRowNode(Action<Link> open)
    {
        Width = ItemPopupNode.PopupWidth;
        glow = new SimpleNineGridNode
        {
            TexturePath = Art.ListItem,
            TextureSize = new Vector2(64f, 22f),
            Offsets = new Vector4(6f, 6f, 16f, 1f),
            X = 10f,
            Width = Width - 20f,
            IsVisible = false,
        };
        glow.AttachNode(this);

        var brown = TooltipInk.Vector(TooltipInk.Label) with { W = 0.55f };
        down.DisplayedColor = brown;
        across.DisplayedColor = brown;
        down.AttachNode(this);
        across.AttachNode(this);

        icon.AttachNode(this);
        text = ItemPopupNode.OutlinedText(Vector2.Zero, new Vector2(0f, 18f), 12, TooltipInk.Body);
        detail = ItemPopupNode.OutlinedText(Vector2.Zero, new Vector2(0f, 16f), 12, TooltipInk.Quiet);
        link = ItemPopupNode.OutlinedText(Vector2.Zero, new Vector2(110f, 18f), 12, TooltipInk.Label, AlignmentType.Right);
        link.TextFlags = TextFlags.Edge;
        link.X = Width - Right - link.Width;
        text.AttachNode(this);
        detail.AttachNode(this);
        link.AttachNode(this);

        clicks.ShowClickableCursor = true;
        clicks.AddEvent(AtkEventType.MouseOver, () => glow.IsVisible = true);
        clicks.AddEvent(AtkEventType.MouseOut, () => glow.IsVisible = false);
        clicks.AddEvent(AtkEventType.MouseClick, () =>
        {
            if (source?.Link is { } to) open(to);
        });
        clicks.IsVisible = false;
        clicks.AttachNode(this);
    }

    public static float HeightOf(Source source) => source.Detail == null ? LineHeight : TallHeight;

    /// <param name="depth">0 for a way to get the item itself, 1 for what that takes, and so on.</param>
    /// <param name="branch">How far up the branch goes that it hangs on.</param>
    public void Show(Source shown, int depth, float branch)
    {
        source = shown;
        Height = HeightOf(shown);
        glow.IsVisible = false;
        glow.Height = Height;

        var middle = Height / 2f;
        var x = Left + depth * Indent;
        down.IsVisible = across.IsVisible = depth > 0;
        if (depth > 0)
        {
            var branchX = BranchX + (depth - 1) * Indent;
            down.Position = new Vector2(branchX, middle - branch);
            down.Size = new Vector2(1f, branch);
            across.Position = new Vector2(branchX, middle);
            across.Size = new Vector2(x - branchX - 3f, 1f);
        }

        // The picture comes a moment later, see LoadIcon.
        icon.IsVisible = shown.Icon != 0 && shown.Icon == icon.IconId;
        icon.Position = new Vector2(x, middle - IconSize / 2f);

        var linkWidth = 0f;
        if (shown.Link is { Name: var opens })
        {
            link.Show(opens, () => Art.TwoColors(opens + " ", TooltipInk.Label, SeIconChar.LinkMarker.ToIconString(), TooltipInk.Marker));
            if (!LinkWidths.TryGetValue(opens, out linkWidth)) LinkWidths[opens] = linkWidth = link.GetTextDrawSize(false).X + 8f;
        }

        link.IsVisible = shown.Link != null;
        link.Y = middle - 9f;

        var textX = shown.Icon != 0 ? x + IconSize + 5f : x;
        var room = Width - Right - textX - linkWidth;
        text.Show(shown.Text, new Vector2(room, 18f));
        text.Position = new Vector2(textX, shown.Detail == null ? middle - 9f : 1f);
        if (shown.Detail != null) detail.Show(shown.Detail, new Vector2(room, 16f));
        detail.IsVisible = shown.Detail != null;
        detail.Position = new Vector2(textX, 17f);

        clicks.Position = new Vector2(10f, 0f);
        clicks.Size = new Vector2(Width - 20f, Height);
    }

    /// <summary>Loads its picture if it still has to. Returns false when there was nothing to do.</summary>
    public bool LoadIcon()
    {
        if (!IsVisible || source is not { Icon: > 0 and var wanted } || icon.IsVisible) return false;
        icon.IconId = wanted;
        icon.IsVisible = true;
        return true;
    }

    /// <summary>Only while the popup is kept open. Before that, the mouse belongs to what's under it.</summary>
    public bool CanBeClicked
    {
        set
        {
            clicks.IsVisible = value && source?.Link != null;
            if (!clicks.IsVisible) glow.IsVisible = false;
        }
    }
}
