using System.Linq;
using System.Numerics;
using FFXIVClientStructs.FFXIV.Component.GUI;
using KamiToolKit.Core.Enums;
using KamiToolKit.UI;
using KamiToolKit.UI.Nodes;
using KamiToolKit.UI.Nodes.Simplified;
using Lumina.Text;
using Lumina.Text.ReadOnly;

namespace MirageAtelier.Native;

/// <summary>
/// The window's measurements, in the game's own units (a mirage plate slot is 48), and its colours.
/// What the mirage plate window has too is taken from its layout file.
/// </summary>
internal static class Layout
{
    public static readonly Vector2 Window = new(582f, 692f);

    // The row under the title.
    public const float HeaderY = 42f;

    // Where the slots and the grid start.
    public const float Top = 74f;

    // The two columns of slots on the left, as big as the plate's. The frame's art is 42 inside its 48,
    // which leaves 4 between two of them, both across and down.
    public const float SlotX = 16f;
    public const float SlotSize = 48f;
    public const float SlotPitch = 46f;

    // The area on the right: the grid, or one of the other pages. The grid's icons are a fifth bigger
    // than the slots, and end at about the same height.
    public const float AreaX = 116f;
    public const float TileSize = 58f;
    public const float TilePitch = 54f;
    public const int Columns = 8;
    public const int Rows = 11;
    public const float TilesWidth = (Columns - 1) * TilePitch + TileSize;
    public const float AreaHeight = Rows * TilePitch;

    /// <summary>The list keeps 16 units on its right for the scroll bar and the space before it.</summary>
    public const float AreaWidth = TilesWidth + 16f;

    /// <summary>Where things start and end, in line with the frames of the grid.</summary>
    public const float Left = AreaX + 3f;
    public const float Right = AreaX + TilesWidth - 3f;

    /// <summary>The colour of the mirage plate's title and numbers.</summary>
    public static Vector4 Ink => ColorHelper.GetColor(5);

    // Fixed colours: the plate's background is light in every theme of the game.
    public static readonly Vector4 Warning = new(0.72f, 0.36f, 0.05f, 1f);
    public static readonly Vector4 StarOn = new(1f, 0.81f, 0.29f, 1f);
    public static readonly Vector4 StarOff = new(0.80f, 0.80f, 0.82f, 1f);
    public static readonly Vector4 StarEdge = new(0.16f, 0.16f, 0.18f, 1f);
}

/// <summary>
/// Pieces of the game's own art, named. The coordinates come from the mirage plate window's layout
/// file (MiragePrismPlate.uld).
/// </summary>
internal static class Art
{
    public const string Frames = "ui/uld/IconA_Frame.tex";
    public const string Character = "ui/uld/Character.tex";
    public const string Plate = "ui/uld/MiragePrismPlate.tex";
    public const string PlateParts = "ui/uld/MiragePrismPlate2.tex";
    public const string PlateSlots = "ui/uld/MiragePrismBoxIcon.tex";
    public const string DyeSquares = "ui/uld/ListColorChooser.tex";
    public const string ListIcons = "ui/uld/ListIcon.tex";
    public const string CircleButtons = "ui/uld/CircleButtons.tex";
    public const string Parts = "ui/uld/BgParts.tex";
    public const string AreaMap = "ui/uld/AreaMap.tex";
    public const string BlankButton = "ui/uld/Qte_Button.tex";
    public const string Couple = "ui/uld/BreedCoupling.tex";
    public const string Metronome = "ui/uld/PerformanceMetronome.tex";
    public const string Synthesis = "ui/uld/Synthesis2.tex";
    public const string ItemDetail = "ui/uld/ItemDetail.tex";
    public const string ListItem = "ui/uld/ListItemA.tex";

    public const uint GilIcon = 65002;

    // MiragePrismBoxIcon: the plates' flat frame, not the inventory's glossy one
    public static readonly Vector2 PlateFrame = new(0f, 48f);

    // IconA_Frame
    public static readonly Vector2 Glow = new(240f, 0f);
    public static readonly Vector2 DyeFilled = new(192f, 114f);
    public static readonly Vector2 DyeRing = new(210f, 114f);

    // ListColorChooser: the circles are 48 big with their empty space, the squares 40
    public const float CircleArt = 48f;
    public const float SquareArt = 40f;

    /// <summary>How big the plain square itself is, in the middle of its art.</summary>
    public const float SquareFlat = 28f;
    public static readonly Vector2 Circle = new(0f, 0f);
    public static readonly Vector2 RainbowCircle = new(0f, 88f);
    public static readonly Vector2 SquareFill = new(0f, 48f);
    public static readonly Vector2 SquareChosen = new(80f, 48f);
    public static readonly Vector2 Shine = new(48f, 88f);
    public static readonly Vector2 NoDye = new(88f, 88f);
    public static readonly Vector2 GreenCheck = new(120f, 64f);

    // ListIcon, Character
    public static readonly Vector2 Check = new(0f, 24f);
    public static readonly Vector2 Armor = new(96f, 72f);
    public static readonly Vector2 Bust = new(24f, 24f);

    // More of CircleButtons: the plate's three toggles, and the gold ring for one that is on
    public static readonly Vector2 Weapon = new(96f, 112f);
    public static readonly Vector2 Hat = new(72f, 112f);
    public static readonly Vector2 Visor = new(120f, 112f);
    public static readonly Vector2 ToggleRing = new(84f, 84f);
    public static readonly Vector2 DyePot = new(0f, 136f);
    public static readonly Vector2 Target = new(144f, 112f);
    public static readonly Vector2 Search = new(0f, 112f);
    public static readonly Vector2 Sort = new(56f, 0f);
    public static readonly Vector2 Funnel = new(28f, 0f);
    public static readonly Vector2 GoldenFunnel = new(28f, 84f);
    public static readonly Vector2 Eye = new(24f, 136f);
    public static readonly Vector2 Flip = new(112f, 0f);
    public static readonly Vector2 Revert = new(56f, 84f);
    public static readonly Vector2 Arrow = new(84f, 28f);

    // The symbols of the character page, from all over the game
    public static readonly Vector2 Blank = new(1f, 1f);
    public static readonly Vector2 Male = new(16f, 0f);
    public static readonly Vector2 Female = new(40f, 0f);
    public static readonly Vector2 People = new(48f, 56f);
    public static readonly Vector2 Sparkle = new(8f, 52f);

    // ItemDetail: the bar behind the item level, and the padlock of what can't be traded
    public static readonly Vector2 DarkBar = new(133f, 61f);
    public static readonly Vector2 Padlock = new(68f, 60f);

    // MiragePrismPlate2 (a button with two plates, a glamour dispeller) and AreaMap (the gold ring
    // around the close button)
    public static readonly Vector2 Plates = new(50f, 0f);
    public static readonly Vector2 Prism = new(140f, 0f);
    public static readonly Vector2 Ring = new(200f, 0f);

    /// <summary>One piece of a texture, stretched to the node's size.</summary>
    public static SimpleImageNode Image(string texture, Vector2 at, Vector2 size) => new()
    {
        TexturePath = texture,
        TextureCoordinates = at,
        TextureSize = size,
        Size = size,
        WrapMode = WrapMode.Stretch,
    };

    /// <summary>Text for the white background: no outline or emboss, cut with "..." when it doesn't fit.</summary>
    public static TextNode Text(Vector2 position, Vector2 size, uint fontSize, Vector4 color, AlignmentType alignment = AlignmentType.Left) => new()
    {
        TextFlags = TextFlags.Ellipsis,
        FontSize = fontSize,
        TextColor = color,
        AlignmentType = alignment,
        Position = position,
        Size = size,
    };

    /// <summary>
    /// For nodes that write their tooltip only when the mouse is on them. Changing a tooltip makes the
    /// game look for everything clickable again, too much to do for a whole grid at every scroll step.
    /// They still need one from the start: a node that is hidden before it has a tooltip never reacts
    /// to the mouse.
    /// </summary>
    public const string TooltipLater = "-";

    /// <summary>A tooltip of several lines. Empty ones are left out.</summary>
    public static ReadOnlySeString Lines(params string?[] lines)
    {
        var builder = new SeStringBuilder();
        var first = true;
        foreach (var line in lines.Where(l => !string.IsNullOrEmpty(l)))
        {
            if (!first) builder.AppendNewLine();
            first = false;
            builder.Append(line!);
        }

        return builder.ToReadOnlySeString();
    }

    /// <summary>Two texts in a row, each in its own colour (0xRRGGBB).</summary>
    public static ReadOnlySeString TwoColors(string first, uint firstColor, string second, uint secondColor)
    {
        var builder = new SeStringBuilder();
        builder.PushColorBgra(0xFF000000 | firstColor);
        builder.Append(first);
        builder.PopColor();
        builder.PushColorBgra(0xFF000000 | secondColor);
        builder.Append(second);
        builder.PopColor();
        return builder.ToReadOnlySeString();
    }

    /// <summary>A dye's colour (0xAABBGGRR) for tinting white art.</summary>
    public static Vector3 Tint(uint color) => new((color & 0xFF) / 255f, ((color >> 8) & 0xFF) / 255f, ((color >> 16) & 0xFF) / 255f);
}
