using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Interface.Textures;
using Dalamud.Plugin.Services;
using KamiToolKit.Core.Enums;
using KamiToolKit.UI.Nodes;

namespace MirageAtelier.Native;

/// <summary>What the game has no picture of.</summary>
public enum Symbol
{
    Lips,
    Drop,
}

/// <summary>
/// A symbol for a round button that isn't in the game's art, in the colour of those that are, drawn right here
/// from an outline.
/// </summary>
public sealed class SymbolNode : ImGuiImageNode
{
    private const int Pixels = 48;

    /// <summary>What makes textures. Set once, before the window opens.</summary>
    public static ITextureProvider? Textures { get; set; }

    // Every node has a texture of its own, but the pixels are drawn only once.
    private static readonly byte[]?[] Drawn = new byte[]?[Enum.GetValues<Symbol>().Length];

    public SymbolNode(Symbol symbol, float size)
    {
        Symbol = symbol;
        WrapMode = WrapMode.Stretch;
        TextureSize = new Vector2(Pixels);
        Size = new Vector2(size);
        if (Textures is { } textures)
            LoadTexture(textures.CreateFromRaw(RawImageSpecification.Rgba32(Pixels, Pixels), Drawn[(int)symbol] ??= Draw(symbol), $"MirageAtelier {symbol}"));
    }

    public Symbol Symbol { get; }

    // The eye next to them has this colour, and the round button behind it this one.
    private static readonly Vector3 Light = new(222f, 206f, 180f);
    private static readonly Vector3 Dark = new(60f, 58f, 60f);

    /// <summary>The symbol as 48x48 pixels of red, green, blue and alpha.</summary>
    public static byte[] Draw(Symbol symbol)
    {
        var pixels = new byte[Pixels * Pixels * 4];
        foreach (var (outline, color) in Shapes(symbol))
        {
            var covers = Coverage(outline);
            for (var i = 0; i < covers.Length; i++)
            {
                var cover = covers[i];
                if (cover <= 0f) continue;

                var at = i * 4;
                var under = pixels[at + 3] / 255f;
                var alpha = cover + under * (1f - cover);
                var mixed = (color * cover + new Vector3(pixels[at], pixels[at + 1], pixels[at + 2]) * under * (1f - cover)) / alpha;
                pixels[at] = (byte)MathF.Round(mixed.X);
                pixels[at + 1] = (byte)MathF.Round(mixed.Y);
                pixels[at + 2] = (byte)MathF.Round(mixed.Z);
                pixels[at + 3] = (byte)MathF.Round(alpha * 255f);
            }
        }

        return pixels;
    }

    /// <summary>How much of every pixel is inside the outline: the share of 8x8 points in it.</summary>
    private static float[] Coverage(Vector2[] outline)
    {
        const int points = 8;
        var cover = new float[Pixels * Pixels];
        var crossings = new List<float>();
        for (var line = 0; line < Pixels * points; line++)
        {
            // Where the outline crosses this line of points. Between the first two is inside, and so on.
            var y = (line + 0.5f) / points;
            crossings.Clear();
            for (int a = 0, b = outline.Length - 1; a < outline.Length; b = a++)
                if (outline[a].Y > y != outline[b].Y > y)
                    crossings.Add((outline[b].X - outline[a].X) * (y - outline[a].Y) / (outline[b].Y - outline[a].Y) + outline[a].X);

            crossings.Sort();
            for (var i = 1; i < crossings.Count; i += 2)
            {
                var from = Math.Max((int)MathF.Ceiling(crossings[i - 1] * points - 0.5f), 0);
                var to = Math.Min((int)MathF.Ceiling(crossings[i] * points - 0.5f), Pixels * points);
                for (var x = from; x < to; x++) cover[line / points * Pixels + x / points] += 1f / (points * points);
            }
        }

        return cover;
    }

    private static IEnumerable<(Vector2[] Outline, Vector3 Color)> Shapes(Symbol symbol)
    {
        if (symbol == Symbol.Drop)
        {
            var side = Line(24, 8, 26, 15, 35, 21, 35, 29.5f).Concat(Line(35, 29.5f, 35, 36, 30, 40, 24, 40)).ToArray();
            yield return ([.. side, .. Mirrored(side)], Light);
            yield return ([.. Line(17.2f, 29, 17.2f, 33, 20, 35.8f, 23.5f, 36), .. Line(23.5f, 36, 21, 34, 19.9f, 32, 19.6f, 29)], Dark);
            yield break;
        }

        // The upper lip and the lower one, with a gap for the mouth between them.
        var top = Line(9, 24, 14, 21, 17, 15.5f, 20.5f, 15.5f).Concat(Line(20.5f, 15.5f, 22.3f, 15.5f, 23.2f, 16.8f, 24, 17.4f)).ToArray();
        var mouth = Line(9, 24, 16, 22.5f, 20, 24.6f, 24, 24).ToArray();
        yield return ([.. top, .. Mirrored(top), .. Mirrored(mouth).Reverse(), .. mouth.Reverse()], Light);

        var gap = Line(10.5f, 25.2f, 16, 24.2f, 20, 26.4f, 24, 25.8f).ToArray();
        var chin = Line(10.5f, 25.2f, 15, 31, 19, 33.5f, 24, 33.5f).ToArray();
        yield return ([.. gap, .. Mirrored(gap), .. Mirrored(chin).Reverse(), .. chin.Reverse()], Light);
    }

    /// <summary>The same line on the right side, the other way round.</summary>
    private static IEnumerable<Vector2> Mirrored(IEnumerable<Vector2> line) => line.Reverse().Select(p => p with { X = Pixels - p.X });

    /// <summary>A curve as points: from the first of the four towards the second, and to the last from the third.</summary>
    private static IEnumerable<Vector2> Line(float ax, float ay, float bx, float by, float cx, float cy, float dx, float dy)
    {
        const int steps = 24;
        for (var i = 0; i <= steps; i++)
        {
            var t = i / (float)steps;
            var u = 1f - t;
            yield return u * u * u * new Vector2(ax, ay) + 3f * u * u * t * new Vector2(bx, by) + 3f * u * t * t * new Vector2(cx, cy) + t * t * t * new Vector2(dx, dy);
        }
    }
}
