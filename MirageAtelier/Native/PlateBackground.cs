using System.Collections.Generic;
using System.Numerics;
using KamiToolKit.UI.Nodes.Simplified;

namespace MirageAtelier.Native;

/// <summary>
/// The mirage plate's art as a background of any size. With its flower borders it can't be small, so a small one
/// is the art's two sides, with its plain middle stretched between them.
/// </summary>
internal sealed class PlateBackground
{
    private const float ArtWidth = 216f;
    private const float ArtHeight = 288f;

    // With its flower borders the plate can't be smaller than this.
    private const float OrnateWidth = 160f;
    private const float OrnateHeight = 280f;

    private const float Side = 18f;
    private const float MiddleX = 72f;

    private readonly SimpleNineGridNode left = Part(0f, Side);
    private readonly SimpleNineGridNode middle = Part(MiddleX, ArtWidth - MiddleX * 2f);
    private readonly SimpleNineGridNode right = Part(ArtWidth - Side, Side);

    public PlateBackground()
    {
        Ornate = Part(0f, ArtWidth);
        Ornate.BottomOffset = 260f;
        Ornate.LeftOffset = 80f;
        Ornate.RightOffset = 80f;
        Small = [left, middle, right];
    }

    /// <summary>All of it, with the borders.</summary>
    public SimpleNineGridNode Ornate { get; }

    /// <summary>What there is instead when it's small.</summary>
    public IReadOnlyList<SimpleNineGridNode> Small { get; }

    private static SimpleNineGridNode Part(float x, float width) => new()
    {
        TexturePath = Art.Plate,
        TextureCoordinates = new Vector2(x, 0f),
        TextureSize = new Vector2(width, ArtHeight),
        TopOffset = 20f,
        BottomOffset = 20f,
    };

    /// <summary>Call it once all the parts are where they belong.</summary>
    public void Resize(Vector2 size)
    {
        var isSmall = size.X < OrnateWidth || size.Y < OrnateHeight;
        Ornate.IsVisible = !isSmall;
        Ornate.Size = size;
        foreach (var part in Small) part.IsVisible = isSmall;
        left.Size = new Vector2(Side, size.Y);
        middle.X = Side;
        middle.Size = new Vector2(size.X - Side * 2f, size.Y);
        right.X = size.X - Side;
        right.Size = new Vector2(Side, size.Y);
    }
}
