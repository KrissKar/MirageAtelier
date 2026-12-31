using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using FFXIVClientStructs.FFXIV.Component.GUI;
using KamiToolKit.Core.Enums;
using KamiToolKit.UI.Nodes;
using KamiToolKit.UI.Nodes.Simplified;
using MirageAtelier.Body;

namespace MirageAtelier.Native;

/// <summary>
/// The two columns on the left of the character page. On top what has pictures, then the facial features and
/// tattoos, which are on or off, and at the bottom the colours.
/// </summary>
public sealed class BodySlotsNode : SlicedNode, IPart
{
    private const int FeatureRow = 2;
    private const int ColorRow = 6;

    private static readonly Trait[] Pictures = [Trait.Face, Trait.Hairstyle, Trait.TailShape, Trait.FacePaint];

    // Two columns, from the top.
    private static readonly Trait[] Colors =
        [Trait.SkinColor, Trait.FeatureColor, Trait.HairColor, Trait.RightEyeColor, Trait.LipColor, Trait.FacePaintColor];

    private readonly Atelier atelier;
    private readonly Dictionary<Trait, BodySlotNode> slots = [];
    private readonly GlowRimNode chosen = new(Layout.SlotSize);
    private readonly GlowRimNode hovered = new(Layout.SlotSize);

    public BodySlotsNode(Atelier atelier)
    {
        this.atelier = atelier;
        foreach (var trait in Pictures.Concat(Traits.Features).Concat(Colors))
        {
            Later(() =>
            {
                slots[trait] = new BodySlotNode
                {
                    TextTooltip = Art.TooltipLater,
                    OnClick = () => Click(trait),
                    OnRightClick = () => atelier.Look.Restore([.. Atelier.ShownWith(trait)]),
                };
                slots[trait].AttachNode(this);
            });
        }

        Later(() =>
        {
            chosen.AttachNode(this);
            hovered.AttachNode(this);
        });
    }

    private void Click(Trait trait)
    {
        if (trait.IsSwitch()) atelier.Look.Pick((trait, atelier.Look.Appearance.Has(trait) ? (byte)0 : (byte)1));
        else atelier.Select(trait);
    }

    public void Refresh()
    {
        if (atelier.Body is not { } options)
        {
            foreach (var slot in slots.Values) slot.Hide();
            chosen.Around(null);
            return;
        }

        var look = atelier.Look.Appearance;

        // Without pictures of a tail or ears the next one moves up.
        var pictures = Pictures.Where(options.HasPictures).ToArray();
        foreach (var trait in Pictures) slots[trait].Hide();
        for (var i = 0; i < pictures.Length; i++) Put(pictures[i], i, options, look);

        for (var i = 0; i < Traits.Features.Length; i++) Put(Traits.Features[i], FeatureRow * 2 + i, options, look);
        for (var i = 0; i < Colors.Length; i++) Put(Colors[i], ColorRow * 2 + i, options, look);

        chosen.Around(slots.Values.FirstOrDefault(s => s is { IsVisible: true, IsLit: true })?.Position);
    }

    private void Put(Trait trait, int place, BodyOptions options, Appearance look)
    {
        var slot = slots[trait];
        slot.Position = new Vector2(Layout.SlotX, Layout.Top) + new Vector2(place % 2, place / 2) * Layout.SlotPitch;
        slot.IsVisible = true;
        slot.IsLit = trait == atelier.Trait;

        var changed = Atelier.ShownWith(trait).Any(t => look[t] != atelier.Look.OwnAppearance[t]) && look.SameKind(atelier.Look.OwnAppearance);
        var palette = options.Palettes.GetValueOrDefault(trait);
        slot.ShowTip(trait == Trait.RightEyeColor ? "Eye color" : palette?.Name ?? options.NameOf(trait), changed ? $"Right-click: back to {(atelier.Person.IsYou ? "your" : "their")} own" : null);

        if (trait.IsSwitch()) slot.ShowSwitch(options.IconOf(trait, look), look.Has(trait));
        else if (palette != null) slot.ShowColor(palette.Color(look[trait]), CultureInfo.InvariantCulture.TextInfo.ToTitleCase(palette.Label));
        else slot.ShowPicture(options.IconOf(trait, look));
    }

    /// <summary>Every frame: the glow follows the mouse.</summary>
    public void OnFrame()
    {
        foreach (var slot in slots.Values)
        {
            if (!slot.IsHovered) continue;
            hovered.Around(slot.Position);
            return;
        }

        hovered.Around(null);
    }
}

/// <summary>A slot of the character page: a picture, a picture that is on or off, or a colour with its name on it.</summary>
public sealed class BodySlotNode : GearTileNode
{
    private readonly ColorSquareNode color;
    private readonly SimpleImageNode none;
    private readonly SimpleImageNode check;

    // Its name, one word on each line.
    private const float WordHeight = 28f;
    private const float WordPitch = 13f;
    private const float Middle = 23f;
    private readonly TextNode[] words = new TextNode[2];
    private string? name;

    public BodySlotNode() : base(Layout.SlotSize, hasDyes: false)
    {
        // Under the frame.
        color = new ColorSquareNode();
        color.AttachNode(Picture, NodePosition.AsFirstChild);

        none = Art.Image(Art.DyeSquares, Art.NoDye, new Vector2(Art.SquareArt));
        none.Position = new Vector2(4f, 3f);
        none.MultiplyColor = new Vector3(0.45f);
        none.AttachNode(Body);

        // Every word is a text of its own: the game doesn't put several lines in the middle.
        for (var i = 0; i < words.Length; i++)
        {
            words[i] = new TextNode { TextFlags = default, AlignmentType = AlignmentType.Center, Size = new Vector2(Layout.SlotSize, WordHeight) };
            words[i].AttachNode(Body);
        }

        check = Art.Image(Art.DyeSquares, Art.GreenCheck, new Vector2(16f));
        check.Size = new Vector2(17f);
        check.Position = new Vector2(27f, 26f);
        check.AttachNode(Body);
    }

    private void Show(uint icon, bool faded, bool on, bool colored)
    {
        Picture.ShowIcon(icon, faded);
        none.IsVisible = icon == 0 && !colored;
        check.IsVisible = on;
        color.IsVisible = colored;
        if (!colored) foreach (var word in words) word.IsVisible = false;
    }

    public void ShowPicture(uint icon) => Show(icon, false, false, false);

    /// <summary>One that is off is faint.</summary>
    public void ShowSwitch(uint icon, bool on) => Show(icon, !on, on, false);

    /// <param name="shown">0xAABBGGRR, or null for a colour that isn't in the palette.</param>
    /// <param name="label">One or two words.</param>
    public void ShowColor(uint? shown, string label)
    {
        Show(0, false, false, true);
        color.IsVisible = shown != null;
        if (shown is { } value) color.Show(value);
        if (name != label) Write(name = label);
        foreach (var word in words)
        {
            word.TextColor = shown is { } under ? InkOn(Art.Tint(under)) : Layout.Ink;
            word.IsVisible = !word.String.IsEmpty;
        }
    }

    private void Write(string label)
    {
        var parts = label.Split(' ', words.Length);
        // As big as the longest word allows.
        var size = parts.Max(part => part.Length) switch
        {
            <= 4 => 15u,
            5 => 14u,
            _ => 12u,
        };
        for (var i = 0; i < words.Length; i++)
        {
            var part = i < parts.Length ? parts[i] : string.Empty;
            // The game's font with serifs only has the western letters.
            words[i].FontType = part.All(c => c < 0x180) ? FontType.Jupiter : FontType.Axis;
            words[i].FontSize = size;
            // The letters have some empty space on their left.
            words[i].Position = new Vector2(-0.75f, Middle - WordHeight / 2f + (i - (parts.Length - 1) / 2f) * WordPitch);
            words[i].String = part;
        }
    }

    /// <summary>A very light or very dark shade of a colour, whichever is easier to read on it.</summary>
    public static Vector4 InkOn(Vector3 color)
    {
        var light = Vector3.Lerp(color, Vector3.One, 0.92f);
        var dark = color * 0.2f;
        // Light looks better, so it also gets the ones where the two are about as good.
        return new Vector4(Contrast(color, dark) > Contrast(light, color) * 1.3f ? dark : light, 1f);
    }

    /// <summary>How well two colours can be told apart, the way web pages are checked for it: from 1 to 21.</summary>
    public static float Contrast(Vector3 lighter, Vector3 darker) => (Brightness(lighter) + 0.05f) / (Brightness(darker) + 0.05f);

    private static float Brightness(Vector3 color)
    {
        return 0.2126f * Linear(color.X) + 0.7152f * Linear(color.Y) + 0.0722f * Linear(color.Z);

        static float Linear(float part) => part <= 0.04045f ? part / 12.92f : MathF.Pow((part + 0.055f) / 1.055f, 2.4f);
    }

    private string? tipName;
    private string? tipHint;

    public void ShowTip(string name, string? hint)
    {
        tipName = name;
        tipHint = hint;
    }

    public override void ShowTooltip()
    {
        TextTooltip = Art.Lines(tipName, tipHint);
        base.ShowTooltip();
    }
}
