using MirageAtelier.Gear;

namespace MirageAtelier.Native;

/// <summary>A piece of gear with the mouse on it, for the popup that tells all about it.</summary>
/// <param name="Hint">What there is to know about it only here, or null.</param>
/// <param name="RightClickIsTaken">A right click already does something else here.</param>
public readonly record struct Pointed(Piece Piece, string? Hint = null, bool RightClickIsTaken = false);
