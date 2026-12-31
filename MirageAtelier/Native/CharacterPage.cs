using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using FFXIVClientStructs.FFXIV.Component.GUI;
using KamiToolKit.UI.Nodes;
using MirageAtelier.Body;

namespace MirageAtelier.Native;

/// <summary>
/// The page of the person tab: the sliders on top, and under them the colours or the pictures of the slot
/// chosen on the left.
/// </summary>
public sealed class CharacterPage : SlicedNode, IPart
{
    private const float StartX = 120f;
    private const float SliderPitch = 23f;
    private const float SlidersHeight = SliderPitch * 8f;
    private const float LowerY = Layout.Top + SlidersHeight - 1f;
    private const float GridY = LowerY + 17f;
    private const int GridRows = 7;

    private readonly Atelier atelier;
    private readonly TextNode message;
    private readonly List<BodySliderNode> sliders = [];
    private readonly PaletteNode[] palettes = new PaletteNode[2];

    private readonly ResNode pictures;
    private readonly TextNode title;
    private readonly PlateToggleNode flip;
    private readonly TileGridNode<Choice, ChoiceRowNode> grid;

    // What's in the grid.
    private Trait? filled;
    private IReadOnlyList<Choice> choices = [];
    private BodyOptions? options;

    public CharacterPage(Atelier atelier)
    {
        this.atelier = atelier;
        message = Art.Text(new Vector2(Layout.Left, Layout.Top + 120f), new Vector2(Layout.Right - Layout.Left, 24f), 14, Layout.Ink, AlignmentType.Center);
        message.String = "Only for a character of one of the playable races.";
        message.AttachNode(this);

        for (var i = 0; i < palettes.Length; i++)
        {
            palettes[i] = new PaletteNode(atelier.Choose) { Position = new Vector2(StartX + i * (PaletteNode.PanelSize.X + 21.6f), LowerY) };
            palettes[i].AttachNode(this);
        }

        pictures = new ResNode();
        pictures.AttachNode(this);
        title = Art.Text(new Vector2(StartX + 3f, LowerY), new Vector2(300f, 14f), 12, Layout.Ink);
        title.AttachNode(pictures);

        grid = new TileGridNode<Choice, ChoiceRowNode>(GridRows, () => new ChoiceRowNode(atelier), atelier.Moved)
        {
            Position = new Vector2(Layout.AreaX, GridY),
        };
        grid.AttachNode(pictures);

        flip = new PlateToggleNode(Art.Flip, 28f)
        {
            Position = new Vector2(StartX + 67f, LowerY - 4f),
            TextTooltip = "Flip it to the other side",
            OnClick = () => atelier.Look.Pick((Trait.FacePaintFlipped, atelier.Look.Appearance.Has(Trait.FacePaintFlipped) ? (byte)0 : (byte)1)),
        };
        flip.AttachNode(pictures);

        // As many as there are most of the time. Anything more comes when it's needed.
        for (var i = atelier.Body?.Sliders.Count ?? 0; i > 0; i--) Later(AddSlider);
        foreach (var palette in palettes) Later(palette.MakeMore);
        Later(grid.MakeMore);
    }

    private void AddSlider()
    {
        var slider = new BodySliderNode(atelier.Choose);
        slider.AttachNode(this);
        sliders.Add(slider);
    }

    /// <summary>Whether the last <see cref="Refresh"/> changed what can be clicked, and not only the values.</summary>
    public bool Rearranged { get; private set; }

    public void Refresh()
    {
        var now = atelier.Body;
        Rearranged = !ReferenceEquals(options, now);
        options = now;
        message.IsVisible = now == null;
        ShowSliders();
        ShowPalettes();
        ShowPictures();
    }

    private void ShowSliders()
    {
        var shown = options?.Sliders ?? [];
        while (sliders.Count < shown.Count)
        {
            AddSlider();
            Rearranged = true;
        }

        // Someone with both ears and a bust to choose has one more, a little closer together.
        var pitch = MathF.Min(SliderPitch, SlidersHeight / MathF.Max(shown.Count, 1));
        for (var i = 0; i < sliders.Count; i++)
        {
            sliders[i].IsVisible = i < shown.Count;
            if (i >= shown.Count) continue;

            sliders[i].Position = new Vector2(StartX, Layout.Top + i * pitch);
            var tall = shown[i].Trait == Trait.Height ? atelier.Height : null;
            sliders[i].Show(shown[i], atelier.Look.Appearance[shown[i].Trait],
                tall is { } cm ? string.Create(CultureInfo.InvariantCulture, $"{shown[i].Name}  {cm:0.0} cm") : shown[i].Name,
                tall is { } height ? InFeet(height) : null);
        }
    }

    private static string InFeet(float cm)
    {
        var inches = (int)MathF.Round(cm / 2.54f);
        return $"{inches / 12} ft {inches % 12} in";
    }

    private void ShowPalettes()
    {
        var traits = Atelier.ShownWith(atelier.Trait);
        for (var i = 0; i < palettes.Length; i++)
        {
            // Most have just one.
            var palette = i < traits.Count ? options?.Palettes.GetValueOrDefault(traits[i]) : null;
            Rearranged |= palettes[i].IsVisible != (palette != null);
            palettes[i].IsVisible = palette != null;
            if (palette != null) palettes[i].Show(palette, atelier.Look.Appearance[palette.Trait]);
        }
    }

    private void ShowPictures()
    {
        var trait = atelier.Trait;
        var show = options?.HasPictures(trait) == true;
        Rearranged |= pictures.IsVisible != show;
        pictures.IsVisible = show;
        if (!show) return;

        title.String = options!.NameOf(trait);
        flip.IsVisible = trait == Trait.FacePaint;
        flip.IsOn = atelier.Look.Appearance.Has(Trait.FacePaintFlipped);

        var now = options.ChoicesFor(trait, atelier.Look.Appearance[Trait.Face]);
        if (filled != trait || !now.SequenceEqual(choices))
        {
            Rearranged = true;
            filled = trait;
            choices = now;
            grid.Show(now, samePlace: false);
        }
        else
        {
            // Which one is chosen.
            grid.Refresh();
        }
    }

    public void OnFrame()
    {
        foreach (var slider in sliders) slider.OnFrame();
        if (pictures.IsVisible) grid.OnFrame();
    }

    public void Leave()
    {
        foreach (var slider in sliders) slider.Leave();
    }
}
