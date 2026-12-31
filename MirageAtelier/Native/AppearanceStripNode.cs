using System.Collections.Generic;
using System.Numerics;
using KamiToolKit.UI.Nodes;
using MirageAtelier.Body;

namespace MirageAtelier.Native;

/// <summary>Someone in one line: the face, hair and tail as small icons, then the colours, and their race and sex.</summary>
public sealed class AppearanceStripNode : ResNode
{
    private static readonly Trait[] Pictures = [Trait.Face, Trait.Hairstyle, Trait.TailShape, Trait.FacePaint];

    private static readonly Trait[] Colors =
        [Trait.SkinColor, Trait.HairColor, Trait.HighlightsColor, Trait.RightEyeColor, Trait.LipColor, Trait.FacePaintColor];

    private readonly GearPictureNode[] pictures = new GearPictureNode[Pictures.Length];
    private readonly SwatchNode[] colors = new SwatchNode[Colors.Length];
    private readonly HintTextNode race;
    private readonly TextNode sex;
    private readonly float pitch;

    /// <param name="iconSize">How big the icons are.</param>
    /// <param name="pitch">From one icon to the next.</param>
    public AppearanceStripNode(float width, float iconSize, float pitch)
    {
        this.pitch = pitch;
        Size = new Vector2(width, iconSize);
        for (var i = 0; i < pictures.Length; i++)
        {
            pictures[i] = new GearPictureNode { Size = new Vector2(iconSize), TextTooltip = Art.TooltipLater };
            pictures[i].AttachNode(this);
        }

        for (var i = 0; i < colors.Length; i++)
        {
            colors[i] = new SwatchNode(iconSize) { TextTooltip = Art.TooltipLater };
            colors[i].AttachNode(this);
        }

        var x = pitch * (Pictures.Length + Colors.Length) + 8f;
        race = new HintTextNode
        {
            TextFlags = default,
            FontSize = 12,
            TextColor = Layout.Ink,
            Position = new Vector2(x, 1f),
            Size = new Vector2(width - x, 17f),
            TextTooltip = Art.TooltipLater,
        };
        race.AttachNode(this);
        sex = Art.Text(new Vector2(x, 17f), race.Size, 12, Layout.Ink);
        sex.AttachNode(this);
    }

    public void Show(Appearance look, BodyOptions? options)
    {
        race.String = options?.Race ?? "Unknown";
        race.Hint = options?.Tribe;
        sex.String = look.Sex == 0 ? "Male" : "Female";

        // From left to right, without gaps for what they don't have.
        var used = 0;
        for (var i = 0; i < pictures.Length; i++)
        {
            var trait = Pictures[i];
            pictures[i].IsVisible = options != null && options.HasPictures(trait) && !(trait == Trait.FacePaint && look[trait] == 0);
            if (!pictures[i].IsVisible) continue;

            pictures[i].X = used++ * pitch;
            pictures[i].ShowIcon(options!.IconOf(trait, look));
            var name = options.NameOf(trait);
            pictures[i].Describe = () => Art.Lines(name);
        }

        for (var i = 0; i < colors.Length; i++)
        {
            var trait = Colors[i];
            var palette = options?.Palettes.GetValueOrDefault(trait);
            colors[i].IsVisible = palette != null && IsSeen(trait, look);
            if (!colors[i].IsVisible) continue;

            colors[i].X = used++ * pitch;
            colors[i].Show(palette!.Color(look[trait]), trait == Trait.RightEyeColor ? "Eye color" : palette.Name);
        }
    }

    /// <summary>A colour for something that is off doesn't say anything about them.</summary>
    private static bool IsSeen(Trait trait, Appearance look) => trait switch
    {
        Trait.HighlightsColor => look.Has(Trait.Highlights),
        Trait.LipColor => look.Has(Trait.Lipstick),
        Trait.FacePaintColor => look.Has(Trait.FacePaint),
        _ => true,
    };
}

/// <summary>A colour in the frame of a slot.</summary>
public sealed class SwatchNode : ResNode
{
    private readonly ColorSquareNode color;
    private string name = string.Empty;

    public SwatchNode(float size)
    {
        // Laid out like a slot, then scaled as a whole.
        Size = new Vector2(Layout.SlotSize);
        Scale = new Vector2(size / Layout.SlotSize);
        color = new ColorSquareNode();
        color.AttachNode(this);
        Art.Image(Art.PlateSlots, Art.PlateFrame, new Vector2(Layout.SlotSize)).AttachNode(this);
    }

    /// <param name="shown">0xAABBGGRR, or null for a colour that isn't in the palette.</param>
    public void Show(uint? shown, string label)
    {
        name = label;
        color.IsVisible = shown != null;
        if (shown is { } value) color.Show(value);
    }

    public override void ShowTooltip()
    {
        TextTooltip = name;
        base.ShowTooltip();
    }
}
