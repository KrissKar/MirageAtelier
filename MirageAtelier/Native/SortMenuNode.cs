using System;
using System.Collections.Generic;
using System.Numerics;

namespace MirageAtelier.Native;

/// <summary>The menu of the sort button: one tab for every order. Choosing one closes it.</summary>
public sealed class SortMenuNode : SlicedNode, IPart
{
    private const float TabWidth = 124f;
    private const float Pitch = 28f;
    private const float Inset = PlatePanelNode.Margin + 9f;

    private readonly Atelier atelier;
    private readonly List<(PlateTabNode Node, SortOrder Order)> tabs = [];

    public SortMenuNode(Atelier atelier)
    {
        this.atelier = atelier;
        var panel = new PlatePanelNode();
        panel.AttachNode(this);

        foreach (var order in Enum.GetValues<SortOrder>())
        {
            var tab = new PlateTabNode(NameOf(order), TabWidth)
            {
                Position = new Vector2(Inset, Inset + tabs.Count * Pitch),
                OnClick = () => Choose(order),
            };
            tab.AttachNode(this);
            tabs.Add((tab, order));
        }

        Size = new Vector2(Inset * 2f + TabWidth, Inset * 2f + tabs.Count * Pitch - 4f);
        panel.Size = Size;
        Position = new Vector2(HeaderNode.SortEnd - Width, Layout.Top - PlatePanelNode.Margin - 2f);
    }

    private void Choose(SortOrder order)
    {
        atelier.Sort = order;
        atelier.CloseMenu();
    }

    public void Refresh()
    {
        foreach (var (node, order) in tabs) node.IsOpen = order == atelier.Sort;
    }

    public static string NameOf(SortOrder order) => order switch
    {
        SortOrder.Oldest => "Oldest first",
        SortOrder.ItemLevel => "Item level",
        SortOrder.Name => "Name",
        _ => "Newest first",
    };
}
