using System;
using MirageAtelier.Gear;

namespace MirageAtelier.Outfits;

/// <summary>The saved outfits.</summary>
public sealed class OutfitStore(string folder, Action<Exception, string> onError) : Store<Outfit>(folder, "Outfit", onError)
{
    /// <param name="withAppearance">Not only the gear.</param>
    public Outfit Add(string name, Look look, bool withAppearance = false)
    {
        var outfit = new Outfit { Name = name, Appearance = withAppearance ? look.Appearance.ToTraits() : null };
        outfit.Capture(look);
        return Insert(outfit);
    }

    /// <summary>
    /// Replaces a saved outfit's pieces with what the character shows now, and its own appearance if it brings
    /// that. A linked character stays as it is.
    /// </summary>
    public void Update(Outfit outfit, Look look)
    {
        outfit.Capture(look);
        if (outfit.UsesOwnAppearance) outfit.Appearance = look.Appearance.ToTraits();
        Write(outfit);
    }

    /// <param name="character">See <see cref="Outfit.Character"/>.</param>
    public void Link(Outfit outfit, Guid? character)
    {
        if (outfit.Character == character) return;
        outfit.Character = character;
        Write(outfit);
    }
}
