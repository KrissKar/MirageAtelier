using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using MirageAtelier.Gear;

namespace MirageAtelier.Native;

/// <summary>
/// What a slot's dye button opens, next to the slot: a tab for each dye the piece takes, and under them
/// every colour, one block per shade with a circle of that shade above it.
/// </summary>
public sealed class DyePopupNode : SlicedNode, IPart
{
    private const int Columns = 12;
    private const float SquareSize = 19f;
    private const float Pitch = 22f;
    private const float CircleSize = 15f;
    private const float CirclePitch = 18f;
    private const float ShadeGap = 4f;
    private const float Inset = PlatePanelNode.Margin + 10f;
    private const float TabsHeight = 33f;
    private const float ColorsWidth = (Columns - 1) * Pitch + SquareSize;

    private readonly Atelier atelier;
    private readonly PlateTabNode[] tabs = new PlateTabNode[2];
    private readonly List<(DyeSquareNode Node, byte Dye)> squares = [];

    public DyePopupNode(Atelier atelier)
    {
        this.atelier = atelier;
        var panel = new PlatePanelNode();
        panel.AttachNode(this);

        // As wide as the colours, together.
        const float tabWidth = (ColorsWidth + PlateTabNode.Overlap) / 2f;
        for (var i = 0; i < tabs.Length; i++)
        {
            var channel = i;
            tabs[i] = new PlateTabNode($"Color {channel + 1}", tabWidth)
            {
                Position = new Vector2(Inset + i * (tabWidth - PlateTabNode.Overlap), Inset - 4f),
                OnClick = () => atelier.OpenDye(channel),
            };
            tabs[i].AttachNode(this);
        }

        var y = Inset + TabsHeight;
        var isFirst = true;
        foreach (var shade in atelier.Catalog.Dyes.GroupBy(dye => dye.Shade))
        {
            var circle = Art.Image(Art.DyeSquares, shade.Key == Special ? Art.RainbowCircle : Art.Circle, new Vector2(Art.CircleArt));
            // The circle is 38 wide in the middle of its art.
            circle.Size = new Vector2(CircleSize * Art.CircleArt / 38f);
            circle.Position = new Vector2(Inset, y) + (new Vector2(CircleSize) - circle.Size) / 2f;
            if (shade.Key != Special) circle.MultiplyColor = ColorOf(shade);
            circle.AttachNode(this);
            y += CirclePitch;

            // The first block starts with "no colour".
            var dyes = isFirst ? shade.Prepend<DyeColor?>(null) : shade;
            isFirst = false;
            var count = 0;
            foreach (var dye in dyes)
            {
                var place = new Vector2(Inset + count % Columns * Pitch, y + count / Columns * Pitch);
                Later(() => AddSquare(dye, place));
                count++;
            }

            y += (count + Columns - 1) / Columns * Pitch + ShadeGap;
        }

        Size = new Vector2(Inset * 2f + ColorsWidth, y - ShadeGap - (Pitch - SquareSize) + Inset);
        panel.Size = Size;
    }

    // The game's numbers for the shades. The last one has the pure, pastel, dark and metallic dyes.
    private const byte Special = 10;

    private static Vector3 ColorOf(IGrouping<byte, DyeColor> shade) => shade.Key switch
    {
        2 => new Vector3(0.62f, 0.62f, 0.62f),
        4 => new Vector3(0.80f, 0.16f, 0.16f),
        5 => new Vector3(0.55f, 0.35f, 0.19f),
        6 => new Vector3(0.96f, 0.78f, 0.17f),
        7 => new Vector3(0.33f, 0.62f, 0.27f),
        8 => new Vector3(0.22f, 0.47f, 0.76f),
        9 => new Vector3(0.55f, 0.35f, 0.68f),
        _ => Art.Tint(shade.First().Color),
    };

    private void AddSquare(DyeColor? dye, Vector2 position)
    {
        var id = dye?.Id ?? 0;
        var square = new DyeSquareNode(dye, SquareSize)
        {
            Position = position,
            TextTooltip = dye?.Name ?? "No color",
            OnClick = () => atelier.SetDye(id),
        };
        square.AttachNode(this);
        squares.Add((square, id));
    }

    public void Refresh()
    {
        var slot = atelier.DyeSlot;
        // Next to the slot, or higher up when it would go past the end of the window.
        var next = SlotColumnNode.PlaceOf(slot) + new Vector2(Layout.SlotSize - PlatePanelNode.Margin - 1f, 1f - PlatePanelNode.Margin);
        Position = next with { Y = MathF.Min(next.Y, Layout.Top + Layout.AreaHeight + PlatePanelNode.Margin - Height) };

        for (var channel = 0; channel < tabs.Length; channel++)
        {
            tabs[channel].IsVisible = channel < atelier.DyesOf(slot);
            tabs[channel].IsOpen = channel == atelier.DyeChannel;
        }

        var current = atelier.Look.Shown(slot).Dye(atelier.DyeChannel);
        foreach (var (node, dye) in squares) node.IsChosen = dye == current;
    }
}
