using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using MirageAtelier.Body;

namespace MirageAtelier.Native;

/// <summary>The menu of the race button: every race, with a tab for each of its two tribes. Choosing one closes it.</summary>
public sealed class RaceMenuNode : SlicedNode, IPart
{
    // The longest are "Roegadyn" with 62 and "Keeper of the Moon" with 124. The game needs a bit more than that.
    private const float NameWidth = 74f;
    private const float TabWidth = 154f;
    private const float Pitch = 28f;
    private const float Inset = PlatePanelNode.Margin + 9f;

    private readonly Atelier atelier;
    private readonly List<(PlateTabNode Node, byte Tribe)> tabs = [];

    public RaceMenuNode(Atelier atelier)
    {
        this.atelier = atelier;
        var panel = new DensePanelNode();
        panel.AttachNode(this);

        var y = Inset;
        foreach (var race in atelier.Bodies.Tribes.GroupBy(BodyCatalog.RaceOf))
        {
            var name = Art.Text(new Vector2(Inset + 2f, y), new Vector2(NameWidth, 24f), 12, Layout.Ink);
            name.String = atelier.Bodies[race.First(), 0].Race;
            name.AttachNode(this);

            var x = Inset + NameWidth;
            foreach (var tribe in race)
            {
                var place = new Vector2(x, y);
                Later(() =>
                {
                    var tab = new PlateTabNode(atelier.Bodies[tribe, 0].Tribe, TabWidth)
                    {
                        Position = place,
                        OnClick = () => atelier.Become(tribe),
                    };
                    tab.AttachNode(this);
                    tabs.Add((tab, tribe));
                });
                x += TabWidth - PlateTabNode.Overlap;
            }

            y += Pitch;
        }

        Size = new Vector2(Inset * 2f + NameWidth + TabWidth * 2f - PlateTabNode.Overlap, y - 4f + Inset);
        panel.Size = Size;
        Position = new Vector2(HeaderNode.RaceStart, Layout.Top - PlatePanelNode.Margin - 2f);
    }

    public void Refresh()
    {
        foreach (var (node, tribe) in tabs) node.IsOpen = tribe == atelier.Look.Appearance.Tribe;
    }
}
