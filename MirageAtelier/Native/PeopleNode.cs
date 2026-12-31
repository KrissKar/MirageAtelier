using System;
using System.Collections.Generic;
using System.Numerics;
using FFXIVClientStructs.FFXIV.Component.GUI;
using KamiToolKit.Core.Enums;
using KamiToolKit.UI.Nodes;
using KamiToolKit.UI.Nodes.Components;
using Lumina.Text.ReadOnly;
using MirageAtelier.Gear;

namespace MirageAtelier.Native;

/// <summary>
/// Everything inside the window with the characters around you: five round buttons and one on the right that
/// puts the window on the other side, the search under them, and the list. A click on a name makes the other
/// window about that character.
/// </summary>
public sealed class PeopleNode : SlicedNode
{
    /// <summary>As high as the window next to it.</summary>
    public static readonly Vector2 WindowSize = new(248f, Layout.Window.Y);

    private const float Edge = 16f;
    private const float SearchX = Edge - 2f;

    // As high as the round close button of the window, and up to there.
    private const float ButtonsY = 11f;
    private const float SideX = 189f;
    private const float SearchY = 42f;
    private const float ListY = 76f;

    /// <summary>What can be open over the list. One at a time.</summary>
    private enum Menu
    {
        None,
        Filter,
        Sort,
    }

    private readonly Atelier atelier;
    private readonly PlateToggleNode revert;
    private readonly PlateToggleNode you;
    private readonly PlateToggleNode target;
    private readonly PlateToggleNode filter;
    private readonly PlateToggleNode sort;
    private readonly PlateToggleNode side;
    private readonly TextInputNode search;
    private readonly StackListNode<PersonRow, PersonRowNode> list;
    private readonly CollisionNode outside;
    private readonly ChoiceMenuNode<PeopleFilter> filterMenu;
    private readonly ChoiceMenuNode<PeopleSort> sortMenu;

    private IReadOnlyList<PersonRow>? rows;
    private (int Atelier, int Look, int People, Menu Menu, bool HasTarget)? shown;
    private Menu menu;
    private bool scrolled;

    public PeopleNode(Atelier atelier)
    {
        this.atelier = atelier;
        Size = WindowSize;
        var people = atelier.People;

        revert = Add(new PlateToggleNode(Art.Revert, 28f), 0, "Revert to Game", () => atelier.Look.RestoreAll());
        var bust = Art.Image(Art.Character, Art.Bust, new Vector2(24f));
        bust.Size = new Vector2(18f);
        you = Add(new PlateToggleNode(bust), 1, ApplyHint("Apply to yourself"), atelier.ApplyToYou);
        target = Add(new PlateToggleNode(Art.Target), 2, ApplyHint("Apply to target"), atelier.ApplyToTarget);
        filter = Add(new PlateToggleNode(Art.Funnel, 28f, Art.GoldenFunnel), 3, "Filter", () => Toggle(Menu.Filter));
        sort = Add(new PlateToggleNode(Art.Sort, 28f), 4, "Sort", () => Toggle(Menu.Sort));
        side = Add(PlateToggleNode.Arrow(), 5, "Move to the other side", atelier.SwitchListSide);
        side.X = SideX;

        search = new TextInputNode
        {
            Position = new Vector2(SearchX, SearchY),
            Size = new Vector2(WindowSize.X - SearchX * 2f, 28f),
            PlaceholderString = "Search a name",
            OnInputReceived = text => people.Search = text.ExtractText().Trim(),
        };
        search.OnEscapeEntered = () =>
        {
            search.SetValueSilent(string.Empty);
            people.Search = string.Empty;
            search.ClearFocus();
        };
        search.SetValueSilent(people.Search);
        search.AttachNode(this);

        var size = new Vector2(PersonRowNode.TabWidth + StackListNode<PersonRow, PersonRowNode>.BarSpace, WindowSize.Y - ListY - Edge);
        list = new StackListNode<PersonRow, PersonRowNode>(size, PersonRowNode.RowHeight, _ => PersonRowNode.RowHeight, () => new PersonRowNode(atelier))
        {
            Position = new Vector2(Edge, ListY),
            OnScrolled = () => scrolled = true,
        };
        list.AttachNode(this);
        Later(list.MakeMore);

        // While a menu is open, a click anywhere else closes it.
        outside = new CollisionNode
        {
            Position = new Vector2(PlatePanelNode.Margin, SearchY),
            Size = new Vector2(WindowSize.X - PlatePanelNode.Margin * 2f, WindowSize.Y - SearchY - PlatePanelNode.Margin),
            IsVisible = false,
        };
        outside.AddEvent(AtkEventType.MouseClick, () => Toggle(Menu.None));
        outside.AttachNode(this);

        filterMenu = new ChoiceMenuNode<PeopleFilter>(NameOf, choice => Choose(() => people.Filter = choice));
        sortMenu = new ChoiceMenuNode<PeopleSort>(NameOf, choice => Choose(() => people.Sort = choice));
        foreach (var node in new ResNode[] { filterMenu, sortMenu })
        {
            // Under the buttons, in the middle.
            node.Position = new Vector2((WindowSize.X - node.Width) / 2f, SearchY - PlatePanelNode.Margin - 4f);
            node.AttachNode(this);
        }
    }

    private PlateToggleNode Add(PlateToggleNode button, int place, ReadOnlySeString tooltip, Action onClick)
    {
        button.Position = new Vector2(SearchX + place * PlateToggleNode.ButtonSize, ButtonsY);
        button.TextTooltip = tooltip;
        button.OnClick = onClick;
        button.AttachNode(this);
        return button;
    }

    private static ReadOnlySeString ApplyHint(string what)
        => Art.Lines(what, "Ctrl-click: only the gear", "Shift-click: only the appearance");

    private void Toggle(Menu which) => menu = menu == which ? Menu.None : which;

    private void Choose(Action set)
    {
        set();
        menu = Menu.None;
    }

    /// <summary>Call every frame. Returns true when something changed that can be clicked.</summary>
    public bool Refresh(long now)
    {
        atelier.LeaveMissingPerson();
        var people = atelier.People;
        var looked = people.Update(now, IsPointedAt());

        var state = (atelier.Version, atelier.Look.Version, people.Version, menu, atelier.HasTarget);
        var moved = scrolled;
        scrolled = false;
        if (!looked && shown == state) return moved;
        var sameState = shown == state && ReferenceEquals(rows, people.Rows);
        // Someone new to look for: from the top.
        var samePlace = shown?.People == people.Version;
        shown = state;

        revert.IsEnabled = atelier.Look.HasCharacter;
        you.IsEnabled = !atelier.Person.IsYou;
        target.IsEnabled = state.HasTarget;
        filter.IsOn = menu == Menu.Filter;
        filter.IsGolden = people.Filter != PeopleFilter.Everyone;
        sort.IsOn = menu == Menu.Sort;
        // To where it would go.
        side.PointsLeft = !atelier.IsListOnLeft;
        if (!sameState)
        {
            filter.TextTooltip = $"Filter: {NameOf(people.Filter)}";
            sort.TextTooltip = $"Sort: {NameOf(people.Sort)}";
        }

        if (!ReferenceEquals(rows, people.Rows))
        {
            rows = people.Rows;
            list.Show(rows, samePlace);
        }
        else
        {
            list.Refresh();
        }

        outside.IsVisible = menu != Menu.None;
        filterMenu.Show(menu == Menu.Filter, people.Filter);
        sortMenu.Show(menu == Menu.Sort, people.Sort);
        return moved || !sameState;
    }

    private bool IsPointedAt()
    {
        foreach (var row in list.InView)
            if (row.IsPointedAt) return true;
        return false;
    }

    public static string NameOf(PeopleFilter filter) => filter switch
    {
        PeopleFilter.Players => "Players only",
        PeopleFilter.Npcs => "NPCs only",
        PeopleFilter.Party => "Party members",
        PeopleFilter.Friends => "Friends",
        _ => "Everyone",
    };

    public static string NameOf(PeopleSort sort) => sort switch
    {
        PeopleSort.Furthest => "Furthest first",
        PeopleSort.PlayersFirst => "Players first",
        PeopleSort.NpcsFirst => "NPCs first",
        PeopleSort.Name => "Name",
        _ => "Nearest first",
    };
}

/// <summary>A small menu with one tab for every choice. The current one has the gold marker.</summary>
public sealed class ChoiceMenuNode<T> : ResNode where T : struct, Enum
{
    private const float TabWidth = 132f;
    private const float Pitch = 28f;
    private const float Inset = PlatePanelNode.Margin + 9f;

    private readonly List<(PlateTabNode Node, T Choice)> tabs = [];

    public ChoiceMenuNode(Func<T, string> nameOf, Action<T> onChoose)
    {
        var panel = new DensePanelNode();
        panel.AttachNode(this);
        foreach (var choice in Enum.GetValues<T>())
        {
            var tab = new PlateTabNode(nameOf(choice), TabWidth)
            {
                Position = new Vector2(Inset, Inset + tabs.Count * Pitch),
                OnClick = () => onChoose(choice),
            };
            tab.AttachNode(this);
            tabs.Add((tab, choice));
        }

        Size = new Vector2(Inset * 2f + TabWidth, Inset * 2f + tabs.Count * Pitch - 4f);
        panel.Size = Size;
        IsVisible = false;
    }

    public void Show(bool isOpen, T current)
    {
        IsVisible = isOpen;
        foreach (var (node, choice) in tabs) node.IsOpen = choice.Equals(current);
    }
}
