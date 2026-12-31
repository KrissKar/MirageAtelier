using System;
using System.Numerics;
using FFXIVClientStructs.FFXIV.Component.GUI;
using KamiToolKit.Core.Extensions;
using KamiToolKit.UI.Nodes;
using KamiToolKit.UI.Nodes.Components;
using KamiToolKit.UI.Nodes.Simplified;
using Lumina.Text.ReadOnly;
using MirageAtelier.Gear;

namespace MirageAtelier.Native;

/// <summary>
/// A piece of gear you can click, with its dye circles in the corner like on a mirage plate, and the
/// golden glow while the mouse is on it or it's the chosen one. The glow's outer rim is a
/// <see cref="GlowRimNode"/> of whoever holds the tiles.
/// </summary>
public abstract unsafe class GearTileNode : ButtonBase
{
    private readonly SimpleImageNode glow;
    private readonly DyeCirclesNode? dyes;
    private bool hovered;
    private bool lit;

    protected GearPictureNode Picture { get; }

    /// <summary>Holds everything the button shows, so the game's press animation moves it as one.</summary>
    protected ResNode Body { get; }

    public Action? OnRightClick { get; set; }

    /// <param name="hasDyes">Whether it can show the dyes of a piece.</param>
    /// <param name="hasSymbol">Whether it can show the symbol of an empty slot.</param>
    protected GearTileNode(float tileSize, bool hasDyes = true, bool hasSymbol = false)
    {
        // Laid out like the plate's own slots, then scaled as a whole.
        var size = new Vector2(Layout.SlotSize);
        Body = new ResNode { Size = size, Scale = new Vector2(tileSize / Layout.SlotSize) };
        Body.AttachNode(this);

        Picture = new GearPictureNode(hasSymbol) { Size = size };
        Picture.AttachNode(Body);

        glow = Art.Image(Art.Frames, Art.Glow + new Vector2(GlowRimNode.Reach), size);
        glow.IsVisible = false;
        glow.AttachNode(Body);

        if (hasDyes)
        {
            dyes = new DyeCirclesNode { Position = new Vector2(29f, -2f) };
            dyes.AttachNode(Body);
        }

        LoadTwoPartTimelines(this, Body);
        InitializeComponentEvents();
        Size = new Vector2(tileSize);

        AddEvent(AtkEventType.MouseOver, () => SetHovered(true));
        AddEvent(AtkEventType.MouseOut, () => SetHovered(false));
        CollisionNode.AddEvent(AtkEventType.MouseClick, OnMouseClick);
    }

    private void OnMouseClick(AtkEventListener* listener, AtkEventType type, int param, AtkEvent* atkEvent, AtkEventData* data)
    {
        if (data->IsRightClick) OnRightClick?.Invoke();
    }

    /// <summary>The mouse is on it.</summary>
    public bool IsHovered => hovered && IsVisible;

    /// <summary>Keeps the glow on: it's the chosen one.</summary>
    public bool IsLit
    {
        get => lit;
        set
        {
            lit = value;
            glow.IsVisible = lit || hovered;
        }
    }

    private void SetHovered(bool value)
    {
        hovered = value;
        glow.IsVisible = lit || hovered;
    }

    /// <summary>Shows the circles of a piece's dyes. None at all for null.</summary>
    protected void ShowDyes(ItemCatalog catalog, Piece? piece) => dyes?.Show(catalog, piece);

    /// <summary>Leaves the place empty.</summary>
    public void Hide()
    {
        IsVisible = false;
        LoseMouse();
    }

    /// <summary>A node that is hidden or somewhere else isn't always told that the mouse left.</summary>
    public void LoseMouse()
    {
        if (hovered) SetHovered(false);
    }
}

/// <summary>One circle for every dye a piece takes: in the dye's colour, or an empty ring.</summary>
public sealed class DyeCirclesNode : ResNode
{
    private readonly SimpleImageNode[] circles = new SimpleImageNode[2];

    public DyeCirclesNode()
    {
        for (var channel = 0; channel < circles.Length; channel++)
        {
            circles[channel] = Art.Image(Art.Frames, Art.DyeRing, new Vector2(18f));
            circles[channel].Position = new Vector2(0f, 13f * channel);
            circles[channel].AttachNode(this);
        }
    }

    public void Show(ItemCatalog catalog, Piece? piece)
    {
        for (var channel = 0; channel < circles.Length; channel++)
        {
            var circle = circles[channel];
            circle.IsVisible = piece != null && channel < piece.Item.DyeChannels;
            if (!circle.IsVisible) continue;

            var dye = catalog.Dye(piece!.Dye(channel));
            circle.TextureCoordinates = dye == null ? Art.DyeRing : Art.DyeFilled;
            circle.MultiplyColor = dye == null ? Vector3.One : Art.Tint(dye.Color);
        }
    }
}

/// <summary>
/// The part of the golden glow outside its tile. The tiles are close together, so this belongs to
/// their holder and lies over all of them: inside a tile, the next one would cover half of it.
/// </summary>
public sealed class GlowRimNode : ResNode
{
    /// <summary>How far the glow reaches past a tile of the plate's size on every side.</summary>
    public const float Reach = 12f;

    private readonly float scale;

    public GlowRimNode(float tileSize)
    {
        IsVisible = false;
        scale = tileSize / Layout.SlotSize;
        Scale = new Vector2(scale);
        const float size = Layout.SlotSize;
        Strip(0f, 0f, size + Reach * 2f, Reach);
        Strip(0f, size + Reach, size + Reach * 2f, Reach);
        Strip(0f, Reach, Reach, size);
        Strip(size + Reach, Reach, Reach, size);
    }

    private void Strip(float x, float y, float width, float height)
    {
        var strip = Art.Image(Art.Frames, Art.Glow + new Vector2(x, y), new Vector2(width, height));
        strip.Position = new Vector2(x, y);
        strip.AttachNode(this);
    }

    /// <summary>Puts it around the tile at this place, or hides it for null.</summary>
    public void Around(Vector2? tile)
    {
        IsVisible = tile != null;
        if (tile is not { } place) return;

        place -= new Vector2(Reach * scale);
        if (Position != place) Position = place;
    }
}

/// <summary>A star: gold when on. In the corner of every tile, and as the "favorites only" button.</summary>
public sealed class StarNode : ButtonBase
{
    private readonly TextNode label;
    private bool on;

    public StarNode()
    {
        label = new TextNode
        {
            TextFlags = TextFlags.Edge,
            AlignmentType = AlignmentType.Center,
            TextOutlineColor = Layout.StarEdge,
            TextColor = Layout.StarOff,
            String = "★",
        };
        label.AttachNode(this);

        LoadTwoPartTimelines(this, label);
        InitializeComponentEvents();
    }

    public uint FontSize
    {
        set => label.FontSize = value;
    }

    public bool IsOn
    {
        set
        {
            on = value;
            label.TextColor = on ? Layout.StarOn : Layout.StarOff;
        }
    }

    public override void ShowTooltip()
    {
        TextTooltip = on ? "Remove from favorites" : "Add to favorites";
        base.ShowTooltip();
    }

    protected override void OnSizeChanged()
    {
        base.OnSizeChanged();
        label.Size = Size;
    }
}

/// <summary>The game's dye pot, in the corner of a slot. Opens its colours, with a gold ring while they are.</summary>
public sealed class DyeButtonNode : ButtonBase
{
    private const float ButtonSize = 20f;

    private readonly SimpleImageNode ring;

    public DyeButtonNode()
    {
        // Laid out like the plate's toggles, then scaled as a whole.
        var body = new ResNode { Size = new Vector2(28f), Scale = new Vector2(ButtonSize / 28f) };
        body.AttachNode(this);

        ring = Art.Image(Art.CircleButtons, Art.ToggleRing, new Vector2(28f));
        ring.IsVisible = false;
        ring.AttachNode(body);
        var pot = Art.Image(Art.CircleButtons, Art.DyePot, new Vector2(24f));
        pot.Position = new Vector2(2f, 1f);
        pot.AttachNode(body);

        LoadTwoPartTimelines(this, body);
        InitializeComponentEvents();
        Size = new Vector2(ButtonSize);
    }

    public bool IsOpen
    {
        set => ring.IsVisible = value;
    }
}

/// <summary>A dye as a flat square, a shiny one if it's metallic. No dye is a square with a line through it.</summary>
public sealed class DyeSquareNode : ButtonBase
{
    // The plain square is 28 wide in the middle of its art.
    private const float ArtSize = 40f;
    private const float FlatSize = 28f;

    private readonly ResNode body;
    private readonly SimpleImageNode chosen;

    public DyeSquareNode(DyeColor? dye, float squareSize)
    {
        body = new ResNode { Size = new Vector2(FlatSize), Scale = new Vector2(squareSize / FlatSize) };
        body.AttachNode(this);

        if (dye == null)
        {
            Square(Art.NoDye).MultiplyColor = new Vector3(0.45f);
        }
        else if (dye.Metallic)
        {
            // The game lays a gradient over the flat colour, lighter at the top left and darker at the
            // bottom right. This is that gradient (white to black), brought around the dye's colour.
            var shine = Square(Art.Shine);
            shine.ImageNodeFlags = ImageNodeFlags.FlipH | ImageNodeFlags.FlipV;
            shine.MultiplyColor = new Vector3(0.62f);
            shine.AddColor = Art.Tint(dye.Color) - new Vector3(0.30f);
        }
        else
        {
            Square(Art.SquareFill).MultiplyColor = Art.Tint(dye.Color);
        }

        chosen = Square(Art.SquareChosen);
        chosen.IsVisible = false;

        LoadTwoPartTimelines(this, body);
        InitializeComponentEvents();
        Size = new Vector2(squareSize);
    }

    private SimpleImageNode Square(Vector2 at)
    {
        var node = Art.Image(Art.DyeSquares, at, new Vector2(ArtSize));
        node.Position = new Vector2(FlatSize - ArtSize) / 2f;
        node.AttachNode(body);
        return node;
    }

    public bool IsChosen
    {
        set => chosen.IsVisible = value;
    }
}

/// <summary>One of the mirage plate's number tabs, with a picture or a word in place of the number.</summary>
public sealed class PlateTabNode : ButtonBase
{
    /// <summary>How much of a tab lies over the one before it, like the plate's.</summary>
    public const float Overlap = 5f;

    private const float SmallWidth = 42f;
    private const float TabHeight = 26f;

    /// <summary>From one small tab to the next.</summary>
    public const float Pitch = SmallWidth - Overlap;

    private readonly ResNode body;
    private readonly SimpleNineGridNode off;
    private readonly SimpleNineGridNode on;
    private TextNode? label;
    private TextNode? detail;

    public PlateTabNode(SimpleImageNode picture) : this(SmallWidth)
    {
        picture.Size = new Vector2(20f);
        picture.Position = new Vector2(11f, 1f);
        picture.AttachNode(body);
    }

    public PlateTabNode(string text, float width) : this(width)
    {
        const float slant = 9f;
        label = Art.Text(new Vector2(slant, 1f), new Vector2(width - slant * 2f, 20f), 12, Layout.Ink, AlignmentType.Center);
        label.String = text;
        label.AttachNode(body);
    }

    /// <summary>For a line of a list, see <see cref="ShowLine"/>.</summary>
    public static PlateTabNode Line(float width)
    {
        var line = new PlateTabNode(width)
        {
            label = Art.Text(new Vector2(19f, 1f), new Vector2(width, 20f), 12, Layout.Ink),
            detail = Art.Text(new Vector2(0f, 1f), new Vector2(width, 20f), 11, Layout.Ink, AlignmentType.Right),
        };
        line.label.AttachNode(line.body);
        line.detail.AttachNode(line.body);
        return line;
    }

    /// <summary>A text on the left, and something short on the right.</summary>
    /// <param name="shortWidth">The room for the short one. The other gets all the rest.</param>
    public void ShowLine(string text, string shortText, float shortWidth)
    {
        if (label == null || detail == null) return;

        const float end = 13f;
        detail.X = Width - end - shortWidth;
        detail.Width = shortWidth;
        detail.String = shortText;
        label.Width = detail.X - label.X - 4f;
        label.String = text;
    }

    private PlateTabNode(float width)
    {
        var size = new Vector2(width, TabHeight);
        body = new ResNode { Size = size };
        body.AttachNode(this);

        off = Tab(new Vector2(0f, 26f), width);
        off.MultiplyColor = new Vector3(0.94f);
        off.AttachNode(body);
        on = Tab(new Vector2(56f, 26f), width);
        on.IsVisible = false;
        on.AttachNode(body);

        LoadTwoPartTimelines(this, body);
        InitializeComponentEvents();
        Size = size;
    }

    /// <summary>The word on it, for one that was made with a word.</summary>
    public string Text
    {
        set
        {
            if (label != null) label.String = value;
        }
    }

    /// <summary>The open tab has the gold marker.</summary>
    public bool IsOpen
    {
        set
        {
            on.IsVisible = value;
            off.IsVisible = !value;
        }
    }

    private static SimpleNineGridNode Tab(Vector2 at, float width) => new()
    {
        TexturePath = Art.PlateParts,
        TextureCoordinates = at,
        TextureSize = new Vector2(56f, 26f),
        LeftOffset = 16f,
        RightOffset = 16f,
        Position = new Vector2(-2f, -1f),
        Size = new Vector2(width + 4f, TabHeight),
    };
}

/// <summary>
/// One of the mirage plate's round buttons, with a gold ring while it's on or its menu is open. The game's art
/// has them in several sizes. Here they are all as big, and in the middle of the button, so a row is even.
/// </summary>
public sealed class PlateToggleNode : ButtonBase
{
    /// <summary>As wide as the gold ring. Next to each other with this in between, two rings just touch.</summary>
    public const float ButtonSize = 22f;

    private const float DiscSize = 17f;
    private const float SmallArt = 24f;
    private const float BigArt = 28f;

    // The arrow isn't quite in the middle of its art.
    private const float ArrowDisc = 18.5f;
    private static readonly Vector2 ArrowMiddle = new(14.25f, 13.75f);

    private readonly SimpleImageNode ring;
    private readonly SimpleImageNode picture;
    private readonly SimpleImageNode? gold;
    private bool on;

    /// <summary>Writes the tooltip when the mouse is on the button. Needs <see cref="Art.TooltipLater"/>.</summary>
    public Func<ReadOnlySeString>? Describe { get; set; }

    /// <param name="art">How big the icon is in the art: 24 for the plate's own, 28 for the bigger buttons.</param>
    /// <param name="golden">The icon's golden version, which has a ring of its own.</param>
    public PlateToggleNode(Vector2 icon, float art = SmallArt, Vector2? golden = null)
        : this(Art.Image(Art.CircleButtons, icon, new Vector2(art)), null, golden)
    {
        // Both have a shadow of 4 around them.
        Fit(picture, new Vector2(art / 2f), art - 8f, DiscSize);
    }

    /// <summary>A button that isn't in the game's art: a blank one with a symbol in the middle.</summary>
    public PlateToggleNode(SimpleImageNode symbol)
        : this(Art.Image(Art.BlankButton, Art.Blank, new Vector2(68f, 70f)), symbol, null)
    {
        Fit(picture, new Vector2(33.5f, 31f), 56f, DiscSize);
        symbol.Position = (new Vector2(ButtonSize) - symbol.Size) / 2f;
    }

    private PlateToggleNode(SimpleImageNode picture, SimpleImageNode? symbol, Vector2? golden)
    {
        var size = new Vector2(ButtonSize);
        var body = new ResNode { Size = size };
        body.AttachNode(this);

        ring = Ring(Art.ToggleRing, 24f);
        ring.AddColor = new Vector3(16f / 255f);
        ring.AttachNode(body);
        this.picture = picture;
        picture.AttachNode(body);
        symbol?.AttachNode(body);
        if (golden is { } at)
        {
            gold = Ring(at, 21f);
            gold.AttachNode(body);
        }

        LoadTwoPartTimelines(this, body);
        InitializeComponentEvents();
        Size = size;
    }

    /// <summary>A button with an arrow, see <see cref="PointsLeft"/>.</summary>
    public static PlateToggleNode Arrow() => new(Art.Image(Art.CircleButtons, Art.Arrow, new Vector2(BigArt)), null, null) { PointsLeft = false };

    /// <summary>Which way the arrow points: left, or right as in the art.</summary>
    public bool PointsLeft
    {
        set
        {
            picture.ImageNodeFlags = value ? ImageNodeFlags.FlipH : 0;
            Fit(picture, value ? ArrowMiddle with { X = BigArt - ArrowMiddle.X } : ArrowMiddle, ArrowDisc, DiscSize);
        }
    }

    public override void ShowTooltip()
    {
        if (Describe != null) TextTooltip = Describe();
        base.ShowTooltip();
    }

    private static SimpleImageNode Ring(Vector2 at, float width)
    {
        var image = Art.Image(Art.CircleButtons, at, new Vector2(BigArt));
        Fit(image, new Vector2(BigArt / 2f), width, ButtonSize);
        image.IsVisible = false;
        return image;
    }

    /// <summary>Puts something round in the middle of the button, scaled to the size it should have.</summary>
    private static void Fit(SimpleImageNode image, Vector2 middle, float width, float wanted)
    {
        var scale = wanted / width;
        image.Scale = new Vector2(scale);
        image.Position = new Vector2(ButtonSize / 2f) - middle * scale;
    }

    public bool IsOn
    {
        set
        {
            on = value;
            ring.IsVisible = on && gold is not { IsVisible: true };
        }
    }

    public bool IsGolden
    {
        set
        {
            if (gold == null) return;
            gold.IsVisible = value;
            picture.IsVisible = !value;
            IsOn = on;
        }
    }
}

/// <summary>A dark button with a picture, as the mirage plate has them.</summary>
public sealed class PlateButtonNode : ButtonBase
{
    public const float ArtWidth = 50f;

    public PlateButtonNode(Vector2 art)
    {
        var size = new Vector2(ArtWidth, 26f);
        var picture = Art.Image(Art.PlateParts, art, size);
        picture.AttachNode(this);

        LoadTwoPartTimelines(this, picture);
        InitializeComponentEvents();
        Size = size;
    }
}
