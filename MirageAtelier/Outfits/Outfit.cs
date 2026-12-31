using System;
using System.Collections.Generic;
using MirageAtelier.Body;
using MirageAtelier.Gear;

namespace MirageAtelier.Outfits;

/// <summary>One saved piece. The model is kept too, so a piece no item uses can still be put on.</summary>
public sealed record SavedPiece(uint Item, ulong Model, byte Dye1, byte Dye2);

/// <summary>A saved outfit: what every slot showed when it was saved, and how your character looks in it if you want that too.</summary>
public sealed class Outfit : SavedItem
{
    public Dictionary<GearSlot, SavedPiece> Pieces { get; set; } = [];

    /// <summary>The hair, face and all that were saved along with the gear, or null.</summary>
    public Dictionary<Trait, byte>? Appearance { get; set; }

    /// <summary>
    /// The saved character this is linked to. That one counts then, and not <see cref="Appearance"/>.
    /// <see cref="NoCharacter"/> to leave how your character looks alone, even with an appearance of its own.
    /// </summary>
    public Guid? Character { get; set; }

    public static readonly Guid NoCharacter = Guid.Empty;

    /// <summary>It brings the appearance that was saved with it.</summary>
    public bool UsesOwnAppearance => Appearance != null && Character == null;

    /// <summary>Records everything the character wears now, picked pieces and own gear alike.</summary>
    public void Capture(Look look)
    {
        Pieces = [];
        foreach (var slot in GearSlots.All)
        {
            // An off hand that belongs to its weapon comes back with it.
            if (look.ComesWith(slot) != null) continue;
            var piece = look.Shown(slot);
            Pieces[slot] = new SavedPiece(piece.Item.Id, piece.Item.Model, piece.Dye1, piece.Dye2);
        }
    }

    /// <summary>The pieces as items of the game's current data.</summary>
    public Dictionary<GearSlot, Piece> Resolve(ItemCatalog catalog)
    {
        var pieces = new Dictionary<GearSlot, Piece>();
        foreach (var (slot, saved) in Pieces)
        {
            var item = saved.Item == 0 ? null : catalog.Find(slot, saved.Item);
            pieces[slot] = new Piece(item ?? catalog.Identify(slot, saved.Model), saved.Dye1, saved.Dye2);
        }

        return pieces;
    }
}
