using System;
using System.Numerics;
using MirageAtelier.Gear;
using MirageAtelier.Outfits;

namespace MirageAtelier.Native;

/// <summary>A saved outfit and its pieces as small icons. Under them the character that comes with it, if any does.</summary>
public sealed class OutfitRowNode : SavedRowNode<Outfit>
{
    public const float NameX = 40f;

    /// <summary>One with a character has a second line of icons.</summary>
    public static float HeightOf(Atelier atelier, Outfit outfit) => RowHeight + (atelier.HasCharacter(outfit) ? IconPitch : 0f);

    private readonly PlateToggleNode character;
    private readonly GearPictureNode[] pieces = new GearPictureNode[GearSlots.Count];
    private readonly Piece[] shown = new Piece[GearSlots.Count];
    private readonly AppearanceStripNode strip = new(RowWidth - IconsX - 4f, IconSize, IconPitch) { Position = new Vector2(IconsX, IconsY + IconPitch) };

    public OutfitRowNode(Atelier atelier) : base(atelier, NameX, 134f, "Wear", "Replace with the gear shown now", "Replace with the look shown now")
    {
        var bust = Art.Image(Art.Character, Art.Bust, new Vector2(24f));
        bust.Size = new Vector2(18f);
        character = new PlateToggleNode(bust)
        {
            Position = new Vector2(10f, 7f),
            TextTooltip = Art.TooltipLater,
            OnClick = () => Run(outfit => Atelier.ToggleLink(outfit, Y)),
        };
        character.Describe = () => Art.Lines(
            Item is { } outfit ? Describe(atelier, outfit) : null,
            "Click to choose the character that goes with it");
        character.AttachNode(this);

        Later(() =>
        {
            for (var i = 0; i < pieces.Length; i++)
            {
                pieces[i] = new GearPictureNode
                {
                    Y = IconsY,
                    Size = new Vector2(IconSize),
                };
                pieces[i].WatchMouse(atelier.KeepItem);
                pieces[i].AttachNode(this);
            }
        });
        Later(() => strip.AttachNode(this));
    }

    private static string Describe(Atelier atelier, Outfit outfit)
        => atelier.LinkedTo(outfit) is { } preset ? $"Character: {preset.Name}"
            : outfit.UsesOwnAppearance ? "With the hair, face and all it was saved with"
            : "Only the gear";

    protected override void Use(Outfit outfit) => Atelier.Wear(outfit);

    protected override void Replace(Outfit outfit) => Atelier.Update(outfit);

    protected override void Delete(Outfit outfit) => Atelier.Delete(outfit);

    protected override string AskDelete(Outfit outfit) => "Delete this outfit?";

    protected override int ReplaceTip(Outfit outfit) => outfit.UsesOwnAppearance ? 1 : 0;

    protected override string? Subtitle(Outfit outfit) => Atelier.LinkedTo(outfit) is { } preset ? $"as {preset.Name}" : null;

    public override Pointed? PointedAt
        => Array.FindIndex(pieces, piece => piece.IsHovered) is >= 0 and var i && shown[i].Item.Id != 0 ? new Pointed(shown[i]) : null;

    public override void Moved()
    {
        base.Moved();
        foreach (var piece in pieces) piece.LoseMouse();
    }

    protected override void Fill(Outfit outfit)
    {
        base.Fill(outfit);

        // The ring: it also changes how you look.
        var look = Atelier.AppearanceOf(outfit);
        character.IsOn = look != null;
        strip.IsVisible = look != null;
        if (look != null) strip.Show(look, Atelier.Bodies.For(look));

        // The pieces from left to right, without gaps for the empty slots.
        var used = 0;
        var saved = Atelier.PiecesOf(outfit);
        foreach (var slot in GearSlots.All)
        {
            if (!saved.TryGetValue(slot, out var piece) || piece.Item.IsNothing) continue;

            shown[used] = piece;
            var node = pieces[used++];
            node.IsVisible = true;
            node.Show(piece.Item);
        }

        // A little closer together when there's one for every slot.
        var pitch = MathF.Min(IconPitch, (RowWidth - IconsX * 2f - IconSize) / MathF.Max(used - 1, 1));
        for (var i = 0; i < pieces.Length; i++)
        {
            pieces[i].X = IconsX + i * pitch;
            pieces[i].IsVisible = i < used;
        }
    }
}
