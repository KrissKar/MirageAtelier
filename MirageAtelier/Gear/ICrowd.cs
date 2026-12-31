using System.Collections.Generic;

namespace MirageAtelier.Gear;

/// <summary>Someone around you, for the list.</summary>
/// <param name="Distance">In yalms.</param>
public readonly record struct Neighbor(ulong Id, string Name, bool IsPlayer, bool IsParty, bool IsFriend, float Distance);

/// <summary>Everyone the window can show and change. The <see cref="Dresser"/> is the real one.</summary>
public interface ICrowd
{
    Person You { get; }

    /// <summary>Everyone else around whose look can be changed, so only humans in the widest sense.</summary>
    List<Neighbor> FindNeighbors();

    /// <summary>The character with this id, with what they wear right now. Null when they are gone.</summary>
    Person? Meet(ulong id);

    /// <summary>The id of the character selected in the game. Null for no one, or for one whose look can't be changed.</summary>
    ulong? TargetId { get; }
}
