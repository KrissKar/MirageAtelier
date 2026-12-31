using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using FFXIVClientStructs.FFXIV.Component.GUI;
using KamiToolKit.UI.Nodes;

namespace MirageAtelier.Native;

/// <summary>
/// Everything inside the window: the row under the title, the slots on the left, one of the pages on the
/// right, and the menus over them.
/// </summary>
public sealed class AtelierNode : ResNode
{
    // The popup is there at once, except while the mouse races over the pieces: when it was on the last one for
    // less than the first of these, it has to rest on the new one for the second. The third is for the gaps.
    private const double RacingMs = 70;
    private const double RestMs = 40;
    private const double GapMs = 50;

    private readonly Atelier atelier;
    private readonly TextNode notice;
    private readonly PartNode header;
    private readonly PartNode[] pages;
    private readonly CollisionNode outside;
    private readonly PartNode slots;
    private readonly PartNode bodySlots;
    private readonly (PartNode Node, Menu Menu)[] menus;
    private readonly PartNode popup;

    // All of the above.
    private readonly List<PartNode> parts = [];

    private (int Atelier, int Look, uint Job, byte Race, byte Sex, string? Message)? shown;
    private int moves;

    // The piece the mouse is on, and the one the popup is about.
    private Pointed? pointed;
    private long pointedSince;
    private bool isRacing;
    private long? leftSince;
    private Pointed? viewed;
    private bool isKept;

    public AtelierNode(Atelier atelier, WindowParts from)
    {
        this.atelier = atelier;
        Size = Layout.Window;

        notice = Art.Text(new Vector2(0f, 11f), new Vector2(0f, 20f), 12, Layout.Warning, AlignmentType.Right);
        NoticeX = 232f;
        notice.AttachNode(this);
        header = Add(from.Header);
        pages = Array.ConvertAll(Enum.GetValues<Page>(), page => Add(from.For(page)));

        // While a menu is open, a click anywhere else closes it. Except on a slot or its dye button,
        // which do what they always do.
        outside = new CollisionNode
        {
            Position = new Vector2(PlatePanelNode.Margin, Layout.Top - 4f),
            Size = new Vector2(Layout.Window.X - PlatePanelNode.Margin * 2f, Layout.Window.Y - Layout.Top - PlatePanelNode.Margin),
        };
        outside.AddEvent(AtkEventType.MouseClick, atelier.CloseMenu);
        outside.IsVisible = false;
        outside.AttachNode(this);

        slots = Add(from.Slots);
        bodySlots = Add(from.BodySlots);
        menus =
        [
            (Add(from.Dyes), Menu.Dyes),
            (Add(from.Sort), Menu.Sort),
            (Add(from.Filter), Menu.Filter),
            (Add(from.Save), Menu.Save),
            (Add(from.Race), Menu.Race),
            (Add(from.Link), Menu.Link),
        ];
        popup = Add(from.Item);
    }

    /// <summary>Where the cursor is, as seen from the window.</summary>
    public Vector2 Mouse { get; set; }

    /// <summary>The part of the screen that the popup can use, as seen from the window.</summary>
    public (Vector2 From, Vector2 To) Room { get; set; } = (Vector2.Zero, Layout.Window);

    /// <summary>What takes clicks although it can be outside of the window's edges, or null when nothing does.</summary>
    public CollisionNode? BeyondEdges => isKept ? Popup.Clicks : null;

    /// <summary>
    /// Call when the mouse button goes down, wherever that is. Next to the window it closes the popup, as it does
    /// inside, where the nodes take care of it.
    /// </summary>
    public void OnPress()
    {
        if (BeyondEdges is not { } clicks) return;
        var onPopup = Mouse - Popup.Position;
        if (!IsWithin(Mouse, Layout.Window) && !IsWithin(onPopup, clicks.Size)) atelier.CloseMenu();
    }

    private static bool IsWithin(Vector2 place, Vector2 size) => place is { X: >= 0f, Y: >= 0f } && place.X <= size.X && place.Y <= size.Y;

    // While it's there.
    private ItemPopupNode Popup => (ItemPopupNode)popup.Part!;

    private PartNode Add(Shelf shelf)
    {
        var node = new PartNode(shelf);
        node.AttachNode(this);
        parts.Add(node);
        return node;
    }

    /// <summary>Where the message in the title bar can start: after the title and the name.</summary>
    public float NoticeX
    {
        set
        {
            notice.X = value;
            notice.Width = Layout.Window.X - 48f - value;
        }
    }

    /// <summary>
    /// Shows what changed since the last time, which is nearly always nothing. Returns true when
    /// something did that can be clicked.
    /// </summary>
    /// <param name="message">A short message for the title bar, or null when all is well.</param>
    public bool Refresh(string? message)
    {
        atelier.LeaveMissingPerson();
        atelier.CloseStaleMenu();
        atelier.CloseStaleTrait();

        var moved = moves != atelier.Moves;
        moves = atelier.Moves;
        var look = atelier.Look;
        var now = (atelier.Version, look.Version, look.Job, look.Race, look.Sex, message);
        if (shown == now) return moved;
        var sameState = shown?.Atelier == atelier.Version;
        shown = now;

        notice.String = message ?? string.Empty;
        header.Show(true);
        slots.Show(!atelier.ShowsBody);
        bodySlots.Show(atelier.ShowsBody);
        for (var page = 0; page < pages.Length; page++) pages[page].Show(page == (int)atelier.Page);
        outside.IsVisible = atelier.Menu != Menu.None;
        foreach (var (node, menu) in menus) node.Show(menu == atelier.Menu);
        KeepPopup(atelier.Menu == Menu.Item);

        // While a slider moves, only values change. Leave the mouse alone then.
        return moved || !(sameState && pages[(int)atelier.Page].Part is CharacterPage { Rearranged: false });
    }

    /// <summary>Every frame, after <see cref="Refresh"/>.</summary>
    public void OnFrame()
    {
        foreach (var part in parts) part.OnFrame();
        if (atelier.Menu != Menu.Item) FollowMouse();
    }

    private void FollowMouse()
    {
        Pointed? now = null;
        if (atelier.Menu == Menu.None)
            foreach (var part in parts) now ??= part.PointedAt;

        if (now == null)
        {
            // Between two pieces it's on none of them for a moment.
            leftSince ??= Stopwatch.GetTimestamp();
            if (atelier.Menu != Menu.None || Since(leftSince.Value) >= GapMs) Forget();
        }
        else
        {
            leftSince = null;
            if (now != pointed)
            {
                isRacing = pointed != null && Since(pointedSince) < RacingMs;
                pointed = now;
                pointedSince = Stopwatch.GetTimestamp();
            }

            // The old one is gone right away, also when it's too early for the new one.
            var isReady = !isRacing || Since(pointedSince) >= RestMs;
            if (viewed != pointed) View(isReady ? pointed : null, keep: false);
        }

        if (viewed != null) Popup.Follow(Mouse, Room);
    }

    private static double Since(long time) => Stopwatch.GetElapsedTime(time).TotalMilliseconds;

    private void Forget()
    {
        pointed = null;
        if (viewed != null) View(null, keep: false);
    }

    /// <summary>For when the popup should stay open, or not any more.</summary>
    private void KeepPopup(bool keep)
    {
        if (keep == isKept) return;
        isKept = keep;
        if (!keep)
        {
            Forget();
        }
        else if (pointed == null)
        {
            atelier.CloseMenu();
        }
        else
        {
            // Right where it is, or at the cursor when it isn't there yet.
            var isNew = viewed != pointed;
            View(pointed, keep: true);
            if (isNew) Popup.Follow(Mouse, Room);
        }
    }

    private void View(Pointed? piece, bool keep)
    {
        if (piece == null && viewed == null) return;
        viewed = piece;
        popup.Show(piece != null);
        if (piece is { } it) Popup.Show(it, keep);
    }

    /// <summary>Call when the window closes, and the game deletes all that's in it.</summary>
    public void GiveUp()
    {
        foreach (var part in parts) part.GiveUp();
    }
}
