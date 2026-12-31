using System;
using System.Numerics;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using KamiToolKit.Core.Extensions;
using KamiToolKit.UI.Nodes;
using KamiToolKit.UI.Nodes.Simplified;
using MirageAtelier.Body;

namespace MirageAtelier.Native;

/// <summary>
/// All the colours of one trait as small squares, eight in a row like the game has them, with its name
/// above. The squares are only pictures: one node over all of them takes the clicks, because 192 buttons
/// would be a lot for the game.
/// </summary>
public sealed unsafe class PaletteNode : SlicedNode
{
    public const int Columns = 8;
    public const int Rows = 24;

    /// <summary>From one square to the next.</summary>
    public const float Pitch = 16.3f;

    private const float SquareSize = 14.5f;
    private const float Inset = 5.9f;
    private const float TitleHeight = 15f;

    public static readonly Vector2 PanelSize = new(Columns * Pitch + 10f, Rows * Pitch + 10f);

    /// <summary>Where the first square is.</summary>
    public static readonly Vector2 Start = new(Inset, TitleHeight + Inset);

    private readonly Action<Trait, byte> onPick;
    private readonly TextNode title;
    private readonly SimpleImageNode[] squares = new SimpleImageNode[Columns * Rows];
    private readonly SimpleImageNode chosen;
    private readonly SimpleImageNode hovered;
    private readonly CollisionNode mouse;
    private Palette? palette;

    public PaletteNode(Action<Trait, byte> onPick)
    {
        this.onPick = onPick;
        title = Art.Text(new Vector2(3f, 0f), new Vector2(200f, 14f), 12, Layout.Ink);
        title.AttachNode(this);

        new SimpleNineGridNode
        {
            TexturePath = Art.Character,
            TextureCoordinates = new Vector2(224f, 72f),
            TextureSize = new Vector2(16f),
            Offsets = new Vector4(6f),
            // As light as the panels of the outfits, but a little see-through.
            AddColor = new Vector3(0.45f),
            Alpha = 0.75f,
            Position = new Vector2(0f, TitleHeight),
            Size = PanelSize,
        }.AttachNode(this);

        var under = new ResNode();
        under.AttachNode(this);
        for (var row = 0; row < Rows; row++)
        {
            var start = row * Columns;
            Later(() =>
            {
                for (var i = start; i < start + Columns; i++) squares[i] = Square(under, Art.SquareFill, SquareSize, PlaceOf(i));
            });
        }

        chosen = Square(this, Art.SquareChosen, SquareSize * 1.08f, Vector2.Zero);
        hovered = Square(this, Art.SquareChosen, SquareSize * 1.08f, Vector2.Zero);
        hovered.Alpha = 0.6f;
        hovered.IsVisible = false;

        mouse = new CollisionNode
        {
            Position = Start,
            Size = new Vector2(Columns * Pitch, Rows * Pitch),
            ShowClickableCursor = true,
        };
        mouse.AddEvent(AtkEventType.MouseClick, OnMouseClick);
        mouse.AddEvent(AtkEventType.MouseMove, OnMouseMove);
        mouse.AddEvent(AtkEventType.MouseOut, () => hovered!.IsVisible = false);
        mouse.AttachNode(this);
    }

    /// <summary>A flat square or a frame. The art is 40 big, and the square itself 28 in the middle of it.</summary>
    private static SimpleImageNode Square(ResNode parent, Vector2 art, float size, Vector2 place)
    {
        var square = Art.Image(Art.DyeSquares, art, new Vector2(Art.SquareArt));
        square.Scale = new Vector2(size / Art.SquareFlat);
        square.AttachNode(parent);
        Put(square, place);
        return square;
    }

    /// <summary>Puts a square or a frame over the one at this place.</summary>
    private static void Put(SimpleImageNode square, Vector2 place)
        => square.Position = place + new Vector2(SquareSize - Art.SquareArt * square.Scale.X) / 2f;

    private static Vector2 PlaceOf(int index) => Start + new Vector2(index % Columns, index / Columns) * Pitch;

    public void Show(Palette colors, byte value)
    {
        if (!ReferenceEquals(palette, colors))
        {
            palette = colors;
            title.String = colors.Name;
            hovered.IsVisible = false;
            for (var i = 0; i < squares.Length; i++)
            {
                squares[i].IsVisible = i < colors.Colors.Count;
                if (squares[i].IsVisible) squares[i].MultiplyColor = Art.Tint(colors.Colors[i].Color);
            }
        }

        // Some characters of the story have a colour that no one can choose.
        var index = 0;
        while (index < colors.Colors.Count && colors.Colors[index].Value != value) index++;
        chosen.IsVisible = index < colors.Colors.Count;
        if (chosen.IsVisible) Put(chosen, PlaceOf(index));
    }

    /// <summary>The square at a place on the palette, or null.</summary>
    private int? SquareAt(Vector2 place)
    {
        var column = (int)MathF.Floor(place.X / Pitch);
        var row = (int)MathF.Floor(place.Y / Pitch);
        if (palette == null || column is < 0 or >= Columns || row is < 0 or >= Rows) return null;
        var index = row * Columns + column;
        return index < palette.Colors.Count ? index : null;
    }

    /// <summary>A click at a place on the palette, counted from its first square.</summary>
    public void Click(Vector2 place)
    {
        if (SquareAt(place) is { } index) onPick(palette!.Trait, palette.Colors[index].Value);
    }

    public void Hover(Vector2 place)
    {
        var index = SquareAt(place);
        hovered.IsVisible = index != null;
        if (index != null) Put(hovered, PlaceOf(index.Value));
    }

    private void OnMouseClick(AtkEventListener* listener, AtkEventType type, int param, AtkEvent* atkEvent, AtkEventData* data)
    {
        if (!data->IsRightClick) Click(PlaceOf(data));
    }

    private void OnMouseMove(AtkEventListener* listener, AtkEventType type, int param, AtkEvent* atkEvent, AtkEventData* data) => Hover(PlaceOf(data));

    /// <summary>Where the mouse is on the palette, in the window's own units.</summary>
    private Vector2 PlaceOf(AtkEventData* data)
    {
        var window = RaptureAtkUnitManager.Instance()->GetAddonByNode((AtkResNode*)mouse);
        var scale = window == null ? 1f : window->Scale;
        return (data->MousePosition - mouse.ScreenPosition) / scale;
    }
}
