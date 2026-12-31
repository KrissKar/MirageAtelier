using System.Collections.Generic;
using MirageAtelier.Body;
using MirageAtelier.Gear;

namespace MirageAtelier.Glamourer;

public enum GlamourerAnswer
{
    Done,

    /// <summary>Another plugin holds the character in Glamourer, and only it can change them.</summary>
    Locked,

    /// <summary>It didn't work: the character is still loading, or the call failed.</summary>
    Failed,
}

/// <summary>An item as Glamourer writes it: its own kind of item id, and the two dyes.</summary>
public readonly record struct GlamourerItem(ulong Id, byte Dye1, byte Dye2);

/// <summary>
/// What we use of Glamourer. <see cref="GlamourerIpc"/> is the real one. Every character goes by their place in
/// the game's list of characters, where you are always the first. Group pose copies follow by themselves.
/// </summary>
public interface IGlamourer
{
    /// <summary>Glamourer is on and answers.</summary>
    bool IsOn { get; }

    /// <summary>Whether it changed this character since the last time this was asked.</summary>
    bool TakeChanged(int character);

    /// <summary>
    /// What a character wears in Glamourer, for each slot it knows about, the toggles, and how they look. No
    /// appearance when they are something that isn't human.
    /// </summary>
    GlamourerAnswer Read(int character, IDictionary<GearSlot, GlamourerItem> worn, IDictionary<Toggle, bool> toggles, out Appearance? appearance);

    GlamourerAnswer Wear(int character, GearSlot slot, GlamourerItem item);

    GlamourerAnswer Switch(int character, Toggle toggle, bool on);

    /// <summary>Changes these traits, and leaves the others as they are.</summary>
    GlamourerAnswer Shape(int character, Appearance appearance, IReadOnlyCollection<Trait> traits);

    /// <summary>
    /// The gear or the appearance back to how the game has it. Both together is Glamourer's own "Revert to Game":
    /// the hat, the visor and what only Glamourer can change (dyes of its own, for example) too.
    /// </summary>
    GlamourerAnswer Revert(int character, Parts parts);
}
