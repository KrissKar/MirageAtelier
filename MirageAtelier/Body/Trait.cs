using System;
using System.Linq;

namespace MirageAtelier.Body;

/// <summary>
/// Everything the game knows about how a character looks without their gear. In the order Glamourer
/// lists them.
/// </summary>
public enum Trait
{
    Race,
    Sex,

    /// <summary>Always 1 for a player. The others are children and the like.</summary>
    BodyType,
    Height,
    Tribe,
    Face,
    Hairstyle,
    Highlights,
    SkinColor,
    RightEyeColor,
    HairColor,
    HighlightsColor,
    Feature1,
    Feature2,
    Feature3,
    Feature4,
    Feature5,
    Feature6,
    Feature7,
    LegacyTattoo,

    /// <summary>Of the last two features: tattoos, ear clasps or limbal rings, depending on the tribe.</summary>
    FeatureColor,
    Eyebrows,
    LeftEyeColor,
    EyeShape,
    SmallIris,
    Nose,
    Jaw,
    Mouth,
    Lipstick,

    /// <summary>For a Hrothgar the fur pattern.</summary>
    LipColor,

    /// <summary>The muscles, or the length of the tail or the ears.</summary>
    Build,

    /// <summary>The tail, or the ears.</summary>
    TailShape,
    Bust,
    FacePaint,
    FacePaintFlipped,
    FacePaintColor,
}

public static class Traits
{
    public static readonly Trait[] All = Enum.GetValues<Trait>();

    /// <summary>The eight that are on or off, with a picture for each.</summary>
    public static readonly Trait[] Features = [.. All.Where(t => t is >= Trait.Feature1 and <= Trait.LegacyTattoo)];

    /// <summary>What someone is. All the rest depends on these four.</summary>
    public static readonly Trait[] Kind = [Trait.Race, Trait.Sex, Trait.BodyType, Trait.Tribe];

    // Where each is in the game's 26 bytes, and which bits of that byte.
    private static readonly (byte Index, byte Bits)[] Places =
    [
        (0, 0xFF), (1, 0xFF), (2, 0xFF), (3, 0xFF), (4, 0xFF), (5, 0xFF), (6, 0xFF), (7, 0x80),
        (8, 0xFF), (9, 0xFF), (10, 0xFF), (11, 0xFF),
        (12, 0x01), (12, 0x02), (12, 0x04), (12, 0x08), (12, 0x10), (12, 0x20), (12, 0x40), (12, 0x80),
        (13, 0xFF), (14, 0xFF), (15, 0xFF), (16, 0x7F), (16, 0x80), (17, 0xFF), (18, 0xFF),
        (19, 0x7F), (19, 0x80), (20, 0xFF), (21, 0xFF), (22, 0xFF), (23, 0xFF), (24, 0x7F), (24, 0x80), (25, 0xFF),
    ];

    /// <summary>The byte it's in.</summary>
    public static int Index(this Trait trait) => Places[(int)trait].Index;

    /// <summary>Its bits in that byte.</summary>
    public static byte Bits(this Trait trait) => Places[(int)trait].Bits;

    /// <summary>On or off, nothing in between.</summary>
    public static bool IsSwitch(this Trait trait) => trait.Bits() is not (0xFF or 0x7F);
}
