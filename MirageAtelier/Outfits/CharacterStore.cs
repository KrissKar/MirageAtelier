using System;
using MirageAtelier.Body;

namespace MirageAtelier.Outfits;

/// <summary>The saved characters.</summary>
public sealed class CharacterStore(string folder, Action<Exception, string> onError) : Store<CharacterPreset>(folder, "Character", onError)
{
    public CharacterPreset Add(string name, Appearance appearance) => Insert(new CharacterPreset { Name = name, Appearance = appearance });

    public void Update(CharacterPreset preset, Appearance appearance)
    {
        preset.Appearance = appearance;
        Write(preset);
    }
}
