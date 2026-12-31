using System;
using System.Collections.Generic;
using System.Linq;
using MirageAtelier.Body;

namespace MirageAtelier.Gear;

/// <summary>
/// What the character should look like: the pieces, the toggles and the appearance picked in the window, on
/// top of what they really wear and look like. Knows nothing about the game's memory: <see cref="Dresser"/>
/// keeps that and the job up to date here and puts the result on the character.
/// </summary>
public sealed class Look
{
    private readonly Piece?[] picked = new Piece?[GearSlots.Count];
    private readonly Piece[] own = new Piece[GearSlots.Count];

    private readonly bool?[] pickedToggles = new bool?[Toggles.Count];
    private readonly bool[] ownToggles = [true, true, false, false];

    public Look() => Array.Fill(own, Piece.Empty);

    /// <summary>False until a character is logged in.</summary>
    public bool HasCharacter { get; set; }

    public uint Job { get; set; }

    /// <summary>As whom they are shown, which decides what gear there is for them.</summary>
    public byte Race => Appearance.Race;
    public byte Sex => Appearance.Sex;

    /// <summary>Goes up with every change, so the window knows when to look again.</summary>
    public int Version { get; private set; }

    /// <summary>Goes up when something is picked or put back in our window.</summary>
    public int PickVersion { get; private set; }

    /// <summary>Goes up with every <see cref="RestoreAll"/>, also when nothing seems to be picked.</summary>
    public int RevertVersion { get; private set; }

    /// <summary>Goes up when the character's real gear changes.</summary>
    public int OwnVersion { get; private set; }

    private void Changed()
    {
        PickVersion++;
        Version++;
    }

    public bool AnyPicked => Array.Exists(picked, p => p != null);

    /// <summary>Anything at all is different from the game, the toggles included.</summary>
    public bool IsChanged => AnyPicked || IsReshaped || Array.Exists(pickedToggles, t => t != null);

    /// <summary>How the character looks in the game itself.</summary>
    public Appearance OwnAppearance { get; private set; } = Appearance.None;

    /// <summary>How they should look.</summary>
    public Appearance Appearance { get; private set; } = Appearance.None;

    /// <summary>The appearance is different from the game.</summary>
    public bool IsReshaped => !Appearance.Equals(OwnAppearance);

    /// <summary>
    /// How tall someone of the shown race and sex is, in centimetres, measured by the game. Null while that
    /// isn't known.
    /// </summary>
    public (Appearance Of, float Centimetres)? Measured
    {
        get;
        set
        {
            field = value;
            Version++;
        }
    }

    // As whom else the character was shown, to find them as they were left.
    private readonly Dictionary<(byte Tribe, byte Sex), Appearance> earlier = [];

    /// <summary>
    /// Shows the character as another tribe or sex. Back as one they were before they look like then, and
    /// otherwise as close as it gets to how they look now.
    /// </summary>
    public void Become(byte tribe, byte sex, BodyCatalog bodies)
    {
        if (tribe == Appearance.Tribe && sex == Appearance.Sex) return;

        var next = earlier.Remove((tribe, sex), out var before) ? before
            : tribe == OwnAppearance.Tribe && sex == OwnAppearance.Sex ? OwnAppearance
            : bodies.As(Appearance, tribe, sex);
        earlier[(Appearance.Tribe, Appearance.Sex)] = Appearance;
        Appearance = next;
        Changed();
    }

    /// <summary>
    /// The character's appearance in the game. When that changes (the aesthetician), the new traits win over
    /// what was picked for them. As someone else altogether they start over, but some quests only make you
    /// someone else for a while, so what was picked waits for them to come back.
    /// </summary>
    public void SetOwn(Appearance appearance)
    {
        if (appearance.Equals(OwnAppearance)) return;
        var changed = appearance.DifferentFrom(OwnAppearance);
        earlier.Clear();
        if (!appearance.SameKind(OwnAppearance))
        {
            var back = appearance.Equals(waiting?.Own) ? waiting?.Picked : null;
            waiting = IsReshaped && back == null ? (OwnAppearance, Appearance) : null;
            Appearance = back ?? appearance;
        }
        else if (appearance.SameKind(Appearance)) Appearance = Appearance.With(changed, appearance);
        OwnAppearance = appearance;
        OwnVersion++;
        Version++;
    }

    private (Appearance Own, Appearance Picked)? waiting;

    public void Pick(params (Trait Trait, byte Value)[] traits)
    {
        var picked = traits.Aggregate(Appearance, (all, trait) => all.With(trait.Trait, trait.Value));
        if (picked.Equals(Appearance)) return;
        Appearance = picked;
        Changed();
    }

    /// <summary>Back to how the character has these in the game. Not as another race, where they mean something else.</summary>
    public void Restore(params Trait[] traits)
    {
        if (!Appearance.SameKind(OwnAppearance)) return;
        var restored = Appearance.With(traits, OwnAppearance);
        if (restored.Equals(Appearance)) return;
        Appearance = restored;
        Changed();
    }

    /// <summary>A whole appearance, from an outfit.</summary>
    public void Wear(Appearance appearance)
    {
        if (appearance.Equals(Appearance)) return;
        Appearance = appearance;
        Changed();
    }

    /// <summary>Takes over an appearance from another plugin.</summary>
    public void Follow(Appearance appearance)
    {
        if (appearance.Equals(Appearance)) return;
        Appearance = appearance;
        Version++;
    }

    public bool IsOn(Toggle toggle) => pickedToggles[(int)toggle] ?? ownToggles[(int)toggle];

    /// <summary>How the game itself has it.</summary>
    public bool IsOnInGame(Toggle toggle) => ownToggles[(int)toggle];

    public void Switch(Toggle toggle)
    {
        Pick(toggle, !IsOn(toggle));
        Changed();
    }

    private void Pick(Toggle toggle, bool on) => pickedToggles[(int)toggle] = on == IsOnInGame(toggle) ? null : on;

    /// <summary>The game's own value. When you change it in the game, that wins over ours.</summary>
    public void SetOwn(Toggle toggle, bool on)
    {
        if (on == IsOnInGame(toggle)) return;
        ownToggles[(int)toggle] = on;
        pickedToggles[(int)toggle] = null;
        OwnVersion++;
        Version++;
    }

    /// <summary>The gear the character really wears (what other players see).</summary>
    public Piece Own(GearSlot slot) => own[(int)slot];

    public void SetOwn(GearSlot slot, Piece piece)
    {
        own[(int)slot] = piece;
        OwnVersion++;
        Version++;
    }

    /// <summary>The piece picked in the window, or null while the slot shows the character's own gear.</summary>
    public Piece? Picked(GearSlot slot) => picked[(int)slot];

    /// <summary>
    /// The piece to draw instead of the character's own, or null for their own. Besides the picked
    /// pieces this covers what comes with them: a weapon's off hand, and the slots a long robe hides.
    /// </summary>
    public Piece? Override(GearSlot slot)
    {
        var piece = picked[(int)slot];
        if (slot.IsWeapon())
        {
            // Another job's weapon stays off until that job is back: its animations wouldn't match.
            // Only the off hand can be empty.
            if (piece != null && (piece.Item.IsNothing ? slot == GearSlot.OffHand : piece.Item.UsableBy(Job))) return piece;
            if (slot == GearSlot.OffHand && Override(GearSlot.MainHand) is { Item.OffHandModel: not 0 } main) return main;
            return null;
        }

        if (piece != null) return piece;
        if (slot == GearSlot.Hands && Override(GearSlot.MainHand) is { Item.GauntletModel: not 0 } weapon) return weapon;
        if (Covers(GearSlot.Body, slot) || Covers(GearSlot.Legs, slot)) return Piece.Empty;
        return null;
    }

    private bool Covers(GearSlot by, GearSlot slot) => by != slot && picked[(int)by] is { } piece && piece.Item.CoversSlot(slot);

    /// <summary>What the slot shows right now.</summary>
    public Piece Shown(GearSlot slot) => Override(slot) ?? own[(int)slot];

    /// <summary>
    /// The model value for the game, or null for the character's own gear. A piece that only comes
    /// along (an off hand, gauntlets) uses the matching part of its weapon.
    /// </summary>
    public ulong? OverrideValue(GearSlot slot)
    {
        // The headgear is hidden by leaving it off, and shown by putting it on.
        var hatChanged = slot == GearSlot.Head && IsOn(Toggle.Hat) != IsOnInGame(Toggle.Hat);
        if (slot == GearSlot.Head && !IsOn(Toggle.Hat)) return hatChanged ? 0 : null;
        // As another race or sex some gear has no model, and would leave a hole in the character.
        if (!slot.IsWeapon() && !Appearance.SameKind(OwnAppearance) && !Shown(slot).Item.Fits(Race, Sex)) return 0;
        return (Override(slot) ?? (hatChanged ? Own(slot) : null))?.ValueIn(slot);
    }

    /// <summary>
    /// This gear for someone else. Without the weapon when their job can't hold it, because its animations
    /// wouldn't match, and without what has no model for their race and sex, which would be invisible.
    /// </summary>
    /// <param name="complete">False when a piece had to be left out for their race or sex.</param>
    public Dictionary<GearSlot, Piece> PiecesFor(uint job, byte race, byte sex, out bool complete)
    {
        complete = true;
        var pieces = new Dictionary<GearSlot, Piece>();
        foreach (var slot in GearSlots.All)
        {
            var piece = Shown(slot);
            if (slot.IsWeapon())
            {
                // The second of two weapons comes with the first. The game has no empty main hand.
                var canHold = job == Job || piece.Item.UsableBy(job);
                if (canHold && ComesWith(slot) == null && !(slot == GearSlot.MainHand && piece.Item.IsNothing)) pieces[slot] = piece;
            }
            else if (piece.Item.Fits(race, sex))
            {
                if (ComesWith(slot) == null) pieces[slot] = piece;
            }
            else
            {
                complete = false;
            }
        }

        return pieces;
    }

    /// <summary>Puts on what someone else has on, with the hat and the visor as they have them. What doesn't fit stays the character's own.</summary>
    /// <param name="complete">False when a piece has no model for the character's race or sex.</param>
    public void CopyGear(Look other, out bool complete)
    {
        Wear(other.PiecesFor(Job, Race, Sex, out complete));
        foreach (var toggle in new[] { Toggle.Hat, Toggle.Visor })
            if (IsOn(toggle) != other.IsOn(toggle)) Switch(toggle);
    }

    /// <summary>
    /// The weapon a slot's piece comes with, when it isn't a piece of its own: an off hand dagger, a
    /// quiver, a monk's gauntlets. Those can't be picked or dyed by themselves.
    /// </summary>
    public Piece? ComesWith(GearSlot slot)
    {
        if (slot == GearSlot.OffHand)
            return Shown(GearSlot.MainHand) is { Item.OffHandModel: not 0 } main ? main : null;
        if (slot == GearSlot.Hands && picked[(int)slot] == null)
            return Override(slot) is { Item.GauntletModel: not 0 } weapon ? weapon : null;
        return null;
    }

    /// <summary>Puts an item on, keeping the dyes the slot has now.</summary>
    public void Wear(GearSlot slot, GearItem item)
    {
        var now = Shown(slot);
        picked[(int)slot] = new Piece(item, now.Dye1, now.Dye2);

        // A weapon that brings its own off hand replaces an off hand picked earlier.
        if (slot == GearSlot.MainHand && item.OffHandModel != 0) picked[(int)GearSlot.OffHand] = null;
        Changed();
    }

    public void Dye(GearSlot slot, int channel, byte dye)
    {
        picked[(int)slot] = Shown(slot).WithDye(channel, dye);
        Changed();
    }

    /// <summary>Shows the slot empty.</summary>
    public void TakeOff(GearSlot slot)
    {
        picked[(int)slot] = Piece.Empty;
        Changed();
    }

    /// <summary>Back to the character's own gear in this slot.</summary>
    public void Restore(GearSlot slot)
    {
        picked[(int)slot] = null;
        Changed();
    }

    /// <summary>Back to how the character is in the game, all of it.</summary>
    public void RestoreAll()
    {
        Array.Clear(picked);
        Array.Clear(pickedToggles);
        Appearance = OwnAppearance;
        waiting = null;
        earlier.Clear();
        RevertVersion++;
        Changed();
    }

    /// <summary>Puts on a whole outfit. The toggles and the appearance stay. Slots it doesn't mention go back to the character's own gear.</summary>
    public void Wear(IReadOnlyDictionary<GearSlot, Piece> outfit)
    {
        foreach (var slot in GearSlots.All)
            picked[(int)slot] = outfit.GetValueOrDefault(slot);
        Changed();
    }

    /// <summary>Forgets every pick without counting it as one: another character logged in.</summary>
    public void Forget()
    {
        Array.Clear(picked);
        Array.Clear(pickedToggles);
        Appearance = OwnAppearance;
        waiting = null;
        earlier.Clear();
        Version++;
    }

    /// <summary>Goes back to earlier picks, toggles and appearance.</summary>
    public void Adopt(IReadOnlyList<Piece?> picks, IReadOnlyList<bool> toggles, Appearance appearance)
    {
        Appearance = appearance;
        foreach (var slot in GearSlots.All) picked[(int)slot] = picks[(int)slot];
        foreach (var toggle in Toggles.All) Pick(toggle, toggles[(int)toggle]);
        Version++;
    }

    /// <summary>Takes over a toggle from another plugin.</summary>
    public void Follow(Toggle toggle, bool on)
    {
        if (on == IsOn(toggle)) return;
        Pick(toggle, on);
        Version++;
    }

    // A weapon, body and legs come first: they decide what the other slots show by themselves.
    private static readonly GearSlot[] FollowOrder =
        [GearSlot.MainHand, GearSlot.Body, GearSlot.Legs, .. GearSlots.All.Where(s => s is not (GearSlot.MainHand or GearSlot.Body or GearSlot.Legs))];

    /// <summary>
    /// Takes over what another plugin made the character wear. Slots that show the same as the
    /// character's own gear count as not picked. Null for a slot we know nothing about.
    /// </summary>
    public void Follow(IReadOnlyList<Piece?> worn)
    {
        var before = (Piece?[])picked.Clone();
        Array.Clear(picked);
        foreach (var slot in FollowOrder)
        {
            if (worn[(int)slot] is not { } piece) continue;

            var shown = Shown(slot);
            if (!LooksLike(slot, piece, shown))
                picked[(int)slot] = piece;
            // Many items look the same. One that was picked here for its name stays picked.
            else if (before[(int)slot] is { } kept && kept.Item.Id == piece.Item.Id && kept.Item.Id != shown.Item.Id)
                picked[(int)slot] = kept;
        }

        if (!picked.AsSpan().SequenceEqual(before)) Version++;
    }

    private static bool LooksLike(GearSlot slot, Piece a, Piece b)
        => a.Item.ModelIn(slot) == b.Item.ModelIn(slot) && a.ShownDye(0) == b.ShownDye(0) && a.ShownDye(1) == b.ShownDye(1);
}
