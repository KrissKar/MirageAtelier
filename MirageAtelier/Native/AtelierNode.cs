using System;
using System.Collections.Generic;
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
    private readonly Atelier atelier;
    private readonly TextNode notice;
    private readonly PartNode header;
    private readonly PartNode[] pages;
    private readonly CollisionNode outside;
    private readonly PartNode slots;
    private readonly PartNode bodySlots;
    private readonly (PartNode Node, Menu Menu)[] menus;

    // All of the above.
    private readonly List<PartNode> parts = [];

    private (int Atelier, int Look, uint Job, byte Race, byte Sex, string? Message)? shown;
    private int moves;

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
    }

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

        // While a slider moves, only values change. Leave the mouse alone then.
        return moved || !(sameState && pages[(int)atelier.Page].Part is CharacterPage { Rearranged: false });
    }

    /// <summary>Every frame, after <see cref="Refresh"/>.</summary>
    public void OnFrame()
    {
        foreach (var part in parts) part.OnFrame();
    }

    /// <summary>Call when the window closes, and the game deletes all that's in it.</summary>
    public void GiveUp()
    {
        foreach (var part in parts) part.GiveUp();
    }
}
