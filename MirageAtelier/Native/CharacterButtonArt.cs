using System;
using System.Linq;
using System.Numerics;

namespace MirageAtelier.Native;

/// <summary>
/// Draws the picture of <see cref="CharacterButton"/> from the game's own: the glamour plates button of the
/// character window, with its icon in white, on the colours of the mirage plate window.
/// </summary>
public static class CharacterButtonArt
{
    /// <summary>The glamour plates button in <see cref="Buttons"/>, and the size of the picture.</summary>
    public const int Size = 64;
    public const string Buttons = "ui/uld/CharacterGearSet_hr1.tex";
    public const string Plate = "ui/uld/MiragePrismPlate_hr1.tex";

    private const int ButtonsWidth = 192;
    private const int ButtonsHeight = 128;
    private const int PlateWidth = 432;
    private const int PlateHeight = 576;
    private const int ButtonTop = 64;

    // Where the icon is, inside the button's edges.
    private const int Left = 10;
    private const int Right = 54;
    private const int Top = 8;
    private const int Bottom = 55;

    private static readonly Vector3 Shadow = new(66f, 66f, 89f);
    private const float ShadowStrength = 0.87f;

    /// <summary>How strong the colours are. 1 is as in the window itself, and the white icon needs a little more.</summary>
    private const float Saturation = 1.375f;

    /// <param name="buttons">The pixels of <see cref="Buttons"/> as blue, green, red and alpha.</param>
    /// <param name="plate">The same for <see cref="Plate"/>.</param>
    /// <returns>Red, green, blue and alpha, or null when the game's pictures aren't what they were.</returns>
    public static byte[]? Draw(byte[] buttons, byte[] plate)
    {
        if (buttons.Length != ButtonsWidth * ButtonsHeight * 4 || plate.Length != PlateWidth * PlateHeight * 4) return null;

        var old = new Vector3[Size, Size];
        var grey = new float[Size, Size];
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                old[x, y] = ColorAt(buttons, ButtonsWidth, x, y + ButtonTop);
                grey[x, y] = Brightness(old[x, y]);
            }
        }

        var (icon, shadow) = FindIcon(grey);
        var edge = Outline(icon);
        var pixels = new byte[Size * Size * 4];
        for (var y = 0; y < Size; y++)
        {
            var color = GradientAt(plate, y);
            var middle = Enumerable.Range(20, 24).Average(x => Empty(grey, x, y));
            var white = new Vector3(255f - 9f * y / (Size - 1));
            for (var x = 0; x < Size; x++)
            {
                // The button's own light and dark edges, only softer.
                var shown = Vector3.Clamp(color + new Vector3((Empty(grey, x, y) - middle) * 0.45f), Vector3.Zero, new Vector3(255f));
                shown = Vector3.Lerp(shown, Shadow, shadow[x, y] * ShadowStrength);
                // White on white would have no outline.
                shown = Vector3.Lerp(shown, Shadow, edge[x, y] * ShadowStrength);
                shown = Vector3.Lerp(shown, white, icon[x, y]);
                // Around the button is only its shadow, which stays.
                shown = Vector3.Lerp(old[x, y], shown, Inside(x, y));

                var at = (y * Size + x) * 4;
                for (var i = 0; i < 3; i++) pixels[at + i] = (byte)Math.Clamp(shown[i], 0f, 255f);
                pixels[at + 3] = buttons[((y + ButtonTop) * ButtonsWidth + x) * 4 + 3];
            }
        }

        return pixels;
    }

    private static Vector3 ColorAt(byte[] picture, int width, int x, int y)
    {
        var at = (y * width + x) * 4;
        return new Vector3(picture[at + 2], picture[at + 1], picture[at]);
    }

    private static float Brightness(Vector3 color) => Vector3.Dot(color, new Vector3(0.30f, 0.59f, 0.11f));

    /// <summary>How bright the button would be without its icon: as it is left of that.</summary>
    private static float Empty(float[,] grey, int x, int y) => x is >= Left and < Right && y is >= 11 and < 53 ? grey[Left - 1, y] : grey[x, y];

    /// <summary>How much of the light icon and of its shadow each pixel has.</summary>
    private static (float[,] Icon, float[,] Shadow) FindIcon(float[,] grey)
    {
        var icon = new float[Size, Size];
        var shadow = new float[Size, Size];
        for (var y = Top; y < Bottom; y++)
        {
            // The icon's own brightness in this row.
            var full = MathF.Max(170f, Enumerable.Range(Left, Right - Left).Select(x => grey[x, y]).OrderDescending().ElementAt(1));
            for (var x = Left; x < Right; x++)
            {
                var empty = Empty(grey, x, y);
                icon[x, y] = Math.Clamp((grey[x, y] - empty) / MathF.Max(full - empty, 1f), 0f, 1f);
                shadow[x, y] = Math.Clamp((empty - grey[x, y]) / MathF.Max(empty, 1f), 0f, 1f);
            }
        }

        return (icon, shadow);
    }

    /// <summary>A thin soft line around the icon.</summary>
    private static float[,] Outline(float[,] icon)
    {
        var wide = Around(icon, nine => nine.Max());
        float[] weights = [0.166f, 0.668f, 0.166f];
        var soft = Around(wide, nine => nine.Select((value, i) => value * weights[i % 3] * weights[i / 3]).Sum());
        for (var y = 0; y < Size; y++)
            for (var x = 0; x < Size; x++) soft[x, y] = Math.Clamp(soft[x, y] - icon[x, y], 0f, 1f);
        return soft;
    }

    /// <summary>Makes every pixel from the nine around it.</summary>
    private static float[,] Around(float[,] from, Func<float[], float> make)
    {
        var to = new float[Size, Size];
        var nine = new float[9];
        for (var y = 1; y < Size - 1; y++)
        {
            for (var x = 1; x < Size - 1; x++)
            {
                for (var i = 0; i < 9; i++) nine[i] = from[x + i % 3 - 1, y + i / 3 - 1];
                to[x, y] = make(nine);
            }
        }

        return to;
    }

    /// <summary>The window's colours from top to bottom, on a button. Only their tint: the window is see-through.</summary>
    private static Vector3 GradientAt(byte[] plate, int y)
    {
        // Down the middle, where the window has no ornament.
        var from = Math.Clamp((y - 4f) / 53f, 0f, 1f) * 500f + 40f;
        var row = (int)from;
        var color = Vector3.Lerp(Row(row), Row(row + 1), from - row);
        var tint = color / MathF.Max(color.X, MathF.Max(color.Y, color.Z)) * 255f;
        return (new Vector3(255f) - (new Vector3(255f) - tint) * Saturation) * 0.94f;

        Vector3 Row(int at) => Enumerable.Range(200, 32).Aggregate(Vector3.Zero, (sum, x) => sum + ColorAt(plate, PlateWidth, x, at)) / 32f;
    }

    /// <summary>How much of a pixel is in the button: a square of 52 with round corners.</summary>
    private static float Inside(int x, int y)
    {
        const float radius = 9f;
        var distance = Vector2.Max(Vector2.Abs(new Vector2(x + 0.5f - 32f, y + 0.5f - 30f)) - new Vector2(26f - radius), Vector2.Zero);
        return Math.Clamp(radius + 0.5f - distance.Length(), 0f, 1f);
    }
}
