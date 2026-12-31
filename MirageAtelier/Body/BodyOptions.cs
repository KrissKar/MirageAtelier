using System;
using System.Collections.Generic;
using System.Linq;

namespace MirageAtelier.Body;

/// <summary>A hairstyle, a face, a tail: something with a picture.</summary>
/// <param name="Icon">0 when the game has no picture, which is only so for "none".</param>
/// <param name="Face">Some Hrothgar hair is made for one face. 0 for all.</param>
public sealed record Choice(byte Value, uint Icon, byte Face = 0);

/// <summary>Something with a number: a percentage, or one of a few shapes.</summary>
/// <param name="FirstNumber">What to call the lowest. The game counts most shapes from 0, people from 1.</param>
public sealed record SliderOption(Trait Trait, string Name, int Min, int Max, int FirstNumber);

/// <summary>The colours of one trait, eight in a row from light to dark.</summary>
/// <param name="Label">A short name, for on top of a colour.</param>
/// <param name="Colors">As 0xAABBGGRR, each with the game's number for it.</param>
public sealed record Palette(Trait Trait, string Name, string Label, IReadOnlyList<(byte Value, uint Color)> Colors)
{
    public uint? Color(byte value)
    {
        foreach (var (number, color) in Colors)
            if (number == value) return color;
        return null;
    }
}

/// <summary>What one tribe and sex can choose from.</summary>
public sealed class BodyOptions
{
    /// <summary>What they are called: "Miqo'te" and "Keeper of the Moon".</summary>
    public required string Race { get; init; }
    public required string Tribe { get; init; }

    /// <summary>For each trait with pictures, the pictures.</summary>
    public required IReadOnlyDictionary<Trait, IReadOnlyList<Choice>> Choices { get; init; }

    public required IReadOnlyList<SliderOption> Sliders { get; init; }
    public required IReadOnlyDictionary<Trait, Palette> Palettes { get; init; }

    /// <summary>The names of the traits, where they aren't the same for everyone.</summary>
    public required IReadOnlyDictionary<Trait, string> Names { get; init; }

    /// <summary>For each face, the pictures of its features.</summary>
    public required IReadOnlyDictionary<byte, uint[]> FeatureIcons { get; init; }

    /// <summary>How tall they are at 0 and at 100, compared to the middle.</summary>
    public required (float Min, float Max) Heights { get; init; }

    public bool HasPictures(Trait trait) => Choices.ContainsKey(trait);

    /// <summary>Something opens for this trait: pictures or colours.</summary>
    public bool Opens(Trait trait) => HasPictures(trait) || Palettes.ContainsKey(trait);

    /// <summary>The pictures to choose from with this face.</summary>
    public IReadOnlyList<Choice> ChoicesFor(Trait trait, byte face)
    {
        if (!Choices.TryGetValue(trait, out var all)) return [];
        return all.Any(c => c.Face != 0) ? all.Where(c => c.Face == 0 || c.Face == face).ToArray() : all;
    }

    /// <summary>The picture of what someone has now, or 0.</summary>
    public uint IconOf(Trait trait, Appearance look)
    {
        if (Traits.Features.Contains(trait))
        {
            var icons = FeatureIcons.GetValueOrDefault(look[Trait.Face]) ?? FeatureIcons.Values.FirstOrDefault();
            return icons?[trait - Trait.Feature1] ?? 0;
        }

        return Choices.GetValueOrDefault(trait)?.FirstOrDefault(c => c.Value == look[trait])?.Icon ?? 0;
    }

    public string NameOf(Trait trait) => Names.GetValueOrDefault(trait) ?? trait switch
    {
        Trait.FacePaint => "Face paint",
        Trait.LegacyTattoo => "Legacy tattoo",
        >= Trait.Feature1 and <= Trait.Feature5 => $"Facial feature {trait - Trait.Feature1 + 1}",
        _ => trait.ToString(),
    };

    /// <summary>
    /// How tall someone is with another number for their height.
    /// </summary>
    /// <param name="tall">How tall they are with <paramref name="value"/>, in any unit.</param>
    public float HeightAt(byte wanted, float tall, byte value) => tall * At(wanted) / At(value);

    /// <summary>
    /// Someone else as one of these, as close as it gets: the same colours and hair where these have them, the
    /// face and the tail with the same number.
    /// </summary>
    /// <param name="kind">Any of these, for the race, tribe and sex.</param>
    /// <param name="from">What the other one could choose from.</param>
    public Appearance Closest(Appearance look, Appearance kind, BodyOptions? from)
    {
        var result = look.With(Traits.Kind, kind);
        foreach (var trait in new[] { Trait.Face, Trait.TailShape })
            if (HasPictures(trait)) result = result.With(trait, SameNumber(trait, look[trait], from));

        // The hair comes after the face, because some is only for one of them.
        foreach (var trait in new[] { Trait.Hairstyle, Trait.FacePaint, Trait.LipColor })
        {
            var choices = ChoicesFor(trait, result[Trait.Face]);
            if (choices.Count > 0 && choices.All(c => c.Value != look[trait])) result = result.With(trait, choices[0].Value);
        }

        foreach (var trait in new[] { Trait.Height, Trait.Build, Trait.TailShape, Trait.Bust, Trait.Eyebrows, Trait.EyeShape, Trait.Nose, Trait.Jaw, Trait.Mouth })
        {
            if (Sliders.FirstOrDefault(s => s.Trait == trait) is not { } slider)
            {
                if (!HasPictures(trait)) result = result.With(trait, 0);
                continue;
            }

            // Something they didn't have before starts in the middle.
            var known = from == null || from.Sliders.Any(s => s.Trait == trait);
            var value = known ? look[trait] : slider.Max == 100 ? 50 : slider.Min;
            result = result.With(trait, (byte)Math.Clamp(value, slider.Min, slider.Max));
        }

        // Fur has no lips to paint.
        if (!Palettes.ContainsKey(Trait.LipColor)) result = result.With(Trait.Lipstick, 0);
        foreach (var palette in Palettes.Values)
            if (palette.Color(result[palette.Trait]) == null) result = result.With(palette.Trait, palette.Colors[0].Value);
        return result;
    }

    private byte SameNumber(Trait trait, byte value, BodyOptions? from)
    {
        var mine = Choices[trait];
        var place = from?.Choices.GetValueOrDefault(trait)?.Select(c => c.Value).ToList().IndexOf(value) ?? 0;
        return mine[Math.Clamp(place, 0, mine.Count - 1)].Value;
    }

    private float At(byte value) => Heights.Min + (Heights.Max - Heights.Min) * value / 100f;
}

/// <summary>The options of every tribe and sex.</summary>
public sealed class BodyCatalog(IReadOnlyDictionary<(byte Tribe, byte Sex), BodyOptions> all)
{
    /// <summary>What someone can choose from, or null for someone the character creation doesn't know.</summary>
    public BodyOptions? For(Appearance look) => all.GetValueOrDefault((look.Tribe, look.Sex));

    /// <summary>All the tribes, in the game's order.</summary>
    public IEnumerable<byte> Tribes => all.Keys.Select(k => k.Tribe).Distinct().Order();

    public BodyOptions this[byte tribe, byte sex] => all[(tribe, sex)];

    /// <summary>The same character as another tribe or sex.</summary>
    public Appearance As(Appearance look, byte tribe, byte sex)
    {
        var kind = Appearance.None.With(Trait.Race, RaceOf(tribe)).With(Trait.Tribe, tribe).With(Trait.Sex, sex).With(Trait.BodyType, 1);
        return this[tribe, sex].Closest(look, kind, For(look));
    }

    /// <summary>Every race has two tribes.</summary>
    public static byte RaceOf(byte tribe) => (byte)((tribe + 1) / 2);
}
