using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace MirageAtelier.Native;

/// <summary>The menu of an outfit's character button: which saved character goes with it. Choosing one closes it.</summary>
public sealed class LinkMenuNode : SlicedNode, IPart
{
    private const int MostRows = 8;
    private const float Inset = PlatePanelNode.Margin + 9f;

    private readonly Atelier atelier;
    private readonly DensePanelNode panel = new();
    private readonly StackListNode<LinkChoice, LinkRowNode> list;
    private List<LinkChoice>? shown;

    public LinkMenuNode(Atelier atelier)
    {
        this.atelier = atelier;
        panel.AttachNode(this);
        list = new StackListNode<LinkChoice, LinkRowNode>(SizeFor(MostRows), LinkRowNode.RowHeight, _ => LinkRowNode.RowHeight, () => new LinkRowNode(atelier))
        {
            Position = new Vector2(Inset),
            OnScrolled = atelier.Moved,
        };
        list.AttachNode(this);
        Later(list.MakeMore);
    }

    private static Vector2 SizeFor(int rows) => new(LinkRowNode.TabWidth + StackListNode<LinkChoice, LinkRowNode>.BarSpace, rows * LinkRowNode.RowHeight);

    public void Refresh()
    {
        if (atelier.Linking is not { } outfit) return;

        var choices = atelier.LinksFor(outfit);
        if (shown == null || !shown.SequenceEqual(choices))
        {
            shown = choices;
            // As high as it needs to be. With more it scrolls, with the bar next to the rows.
            var hasBar = choices.Count > MostRows;
            list.Size = SizeFor(Math.Min(choices.Count, MostRows));
            Size = new Vector2(Inset * 2f + (hasBar ? list.Width : LinkRowNode.TabWidth), Inset * 2f + list.Height - 4f);
            panel.Size = Size;
            list.Show(choices, samePlace: false);
        }
        else
        {
            list.Refresh();
        }

        // Under the button, or as low as fits.
        var y = MathF.Min(SavedPage.ListY + atelier.LinkingY + 28f, Layout.Window.Y - PlatePanelNode.Margin - Height);
        Position = new Vector2(Layout.AreaX, y);
    }
}

/// <summary>One of the characters to choose from. The one it is now has the gold marker.</summary>
public sealed class LinkRowNode : RowNode<LinkChoice>
{
    public const float TabWidth = 190f;
    public const float RowHeight = 28f;

    private readonly Atelier atelier;
    private readonly PlateTabNode tab;

    public LinkRowNode(Atelier atelier)
    {
        this.atelier = atelier;
        tab = new PlateTabNode(string.Empty, TabWidth)
        {
            OnClick = () =>
            {
                if (Item is { } choice) atelier.Link(choice.Id);
            },
        };
        tab.AttachNode(this);
    }

    protected override void Fill(LinkChoice choice)
    {
        tab.Text = choice.Name;
        tab.IsOpen = atelier.Linking is { } outfit && atelier.LinkOf(outfit) == choice.Id;
    }
}
