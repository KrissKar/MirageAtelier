using System;
using System.Numerics;
using Dalamud.Interface.Textures;
using KamiToolKit.Core.Enums;
using KamiToolKit.UI.Nodes;

namespace MirageAtelier.Native;

/// <summary>
/// A colour that fills a whole slot, with the round corners of its frame. The game only has smaller squares,
/// so this one is made right here. Belongs under the frame, which then draws its edge over it.
/// </summary>
public sealed class ColorSquareNode : ImGuiImageNode
{
    // Inside a frame of 48, up to the middle of its line.
    private static readonly Vector2 Start = new(3.5f, 2.5f);
    private const float Side = 41f;
    private const float Corner = 5f;

    // Two and a half pixels for every unit, for a window that is made bigger.
    private const int Pixels = 104;

    // Every node has a texture of its own, but the pixels are drawn only once.
    private static readonly byte[] Drawn = Draw();

    public ColorSquareNode()
    {
        WrapMode = WrapMode.Stretch;
        TextureSize = new Vector2(Pixels);
        Position = Start;
        Size = new Vector2(Side);
        if (SymbolNode.Textures is { } textures)
            LoadTexture(textures.CreateFromRaw(RawImageSpecification.Rgba32(Pixels, Pixels), Drawn, "MirageAtelier square"));
    }

    /// <param name="value">0xAABBGGRR</param>
    public void Show(uint value) => MultiplyColor = Art.Tint(value);

    /// <summary>A white square of 104x104 pixels of red, green, blue and alpha.</summary>
    public static byte[] Draw()
    {
        var pixels = new byte[Pixels * Pixels * 4];
        Array.Fill(pixels, byte.MaxValue);

        // How far a pixel is outside the round corner, from the middle of the circle in that corner.
        const float radius = Corner / Side * Pixels;
        const float middle = Pixels / 2f;
        for (var y = 0; y < Pixels; y++)
        {
            for (var x = 0; x < Pixels; x++)
            {
                var past = Vector2.Max(Vector2.Abs(new Vector2(x + 0.5f - middle, y + 0.5f - middle)) - new Vector2(middle - radius), Vector2.Zero);
                pixels[(y * Pixels + x) * 4 + 3] = (byte)MathF.Round(Math.Clamp(radius - past.Length() + 0.5f, 0f, 1f) * 255f);
            }
        }

        return pixels;
    }
}
