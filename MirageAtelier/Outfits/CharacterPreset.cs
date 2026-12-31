using System.Collections.Generic;
using MirageAtelier.Body;
using Newtonsoft.Json;

namespace MirageAtelier.Outfits;

/// <summary>A saved character: how someone looks without their gear. Outfits can be linked to it.</summary>
public sealed class CharacterPreset : SavedItem
{
    /// <summary>The race, hair, face and all, by name.</summary>
    public Dictionary<Trait, byte> Traits { get; set; } = [];

    [JsonIgnore]
    public Appearance Appearance
    {
        get => Appearance.FromTraits(Traits);
        set => Traits = value.ToTraits();
    }
}
