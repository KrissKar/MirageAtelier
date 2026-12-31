using System;
using System.Collections.Generic;
using System.Linq;
using MirageAtelier.Body;
using MirageAtelier.Gear;

namespace MirageAtelier.Glamourer;

/// <summary>How a character is drawn right now, read from the game.</summary>
/// <param name="Pieces">For every slot, or null for one we can't tell.</param>
public sealed record Drawing(IReadOnlyList<Piece?> Pieces, Appearance Appearance);

/// <summary>
/// Keeps the <see cref="Look"/> of one character and Glamourer the same while Glamourer is on. Only one of the two
/// plugins may dress the character, and then it's Glamourer: what is picked in our window is handed to
/// it, and what it changes shows up in our window. When it's off, our own engine takes over.
/// </summary>
public sealed class GlamourerLink(Look look, ItemCatalog catalog, IGlamourer glamourer)
{
    private const string LockedText = "Locked in Glamourer by another plugin.";
    private const string FailedText = "Glamourer didn't take it. See /xllog.";

    private const long RetryDelayMs = 250;

    /// <summary>
    /// Between two changes of the appearance while a slider moves. Each one is a whole look for Glamourer and
    /// everyone who listens to it, so not more of them than can be seen.
    /// </summary>
    private const long ShapePauseMs = 15;

    /// <summary>After a gear or job change Glamourer needs a moment to follow.</summary>
    private const long SettleDelayMs = 1000;

    private readonly Dictionary<GearSlot, GlamourerItem> worn = [];
    private readonly Dictionary<Toggle, bool> toggles = [];

    // What Glamourer has now, slot by slot, so only differences are sent.
    private readonly Piece?[] sent = new Piece?[GearSlots.Count];
    private readonly bool[] sentToggles = new bool[Toggles.Count];
    private Appearance sentAppearance = Appearance.None;
    private Piece?[] agreed = new Piece?[GearSlots.Count];

    private bool linked;

    // Another plugin holds them. What that one does with them can be seen, but not changed.
    private int lockedReads;
    private string? problem;

    // Glamourer locks a character by itself for a moment while it draws them again. That doesn't count.
    private const int LockedReads = 3;

    // Their look was read since the link began.
    private bool isKnown;
    private bool readNeeded;
    private long nextRead;
    private long nextSend;
    private long readAgainAt = long.MaxValue;
    private int seenPicks;
    private int seenReverts;
    private int seenOwn;

    /// <summary>The character's place in the game's list of characters. You are always the first.</summary>
    public int Character { get; set; }

    /// <summary>Reads how they are drawn, for when Glamourer doesn't tell.</summary>
    public Func<Drawing?>? Draw { get; set; }

    /// <summary>Glamourer dresses the character now.</summary>
    public bool IsLinked => linked;

    /// <summary>Glamourer is on, so the next <see cref="Update"/> links to it.</summary>
    public bool CanLink => glamourer.IsOn;

    /// <summary>Keeps the gear from loading again when only the body changes.</summary>
    public IReloads? Reloads { get; set; }

    /// <summary>Why a change didn't go through, for the window to show.</summary>
    public string? Problem => problem ?? (IsLocked ? LockedText : null);

    private bool IsLocked => lockedReads >= LockedReads;

    /// <summary>
    /// Call every frame, after the character's own gear was read. Returns true when Glamourer dresses
    /// the character, so our own engine has to stay out of it.
    /// </summary>
    public bool Update(long now)
    {
        if (!glamourer.IsOn)
        {
            Stop();
            return false;
        }

        if (!linked)
        {
            linked = true;
            isKnown = false;
            readNeeded = true;
            nextRead = 0;
            nextSend = 0;
            Array.Clear(sent);
            foreach (var toggle in Toggles.All) sentToggles[(int)toggle] = look.IsOnInGame(toggle);
            sentAppearance = look.OwnAppearance;
            agreed = new Piece?[GearSlots.Count];
            seenOwn = look.OwnVersion;
            seenReverts = look.RevertVersion;
            // Glamourer was just turned on: it gets what our own engine showed until now.
            seenPicks = look.IsChanged ? look.PickVersion - 1 : look.PickVersion;
        }

        if (glamourer.TakeChanged(Character)) readNeeded = true;
        if (look.OwnVersion != seenOwn)
        {
            seenOwn = look.OwnVersion;
            readNeeded = true;
            readAgainAt = now + SettleDelayMs;
        }

        if (now >= readAgainAt)
        {
            readNeeded = true;
            readAgainAt = long.MaxValue;
        }

        if (look.PickVersion != seenPicks && now >= nextSend) Send(now);
        // Not while a change still waits: that would bring back what was there before it.
        if (readNeeded && now >= nextRead && look.PickVersion == seenPicks)
        {
            readNeeded = !Read();
            nextRead = readNeeded ? now + RetryDelayMs : 0;
        }

        return true;
    }

    /// <summary>Lets go of the character. The look stays as it is.</summary>
    public void Stop()
    {
        linked = false;
        lockedReads = 0;
        problem = null;
    }

    /// <summary>Hands what was picked in our window to Glamourer.</summary>
    private void Send(long now)
    {
        seenPicks = look.PickVersion;
        readNeeded = true;
        nextRead = 0;

        var answers = new HashSet<GlamourerAnswer>();
        if (look.RevertVersion != seenReverts) answers.Add(RevertAll());
        foreach (var toggle in Toggles.All)
            if (look.IsOn(toggle) != sentToggles[(int)toggle]) answers.Add(glamourer.Switch(Character, toggle, look.IsOn(toggle)));

        var shield = false;
        var different = GearSlots.All.Where(slot => look.Override(slot) != sent[(int)slot]).ToArray();
        if (different.Length > 0 && !look.AnyPicked)
        {
            answers.Add(glamourer.Revert(Character, Parts.Gear));
        }
        else
        {
            foreach (var slot in different)
            {
                // Glamourer can't let go of one slot by itself, so it gets the character's own piece.
                var piece = look.Override(slot) ?? look.Own(slot);

                // It only takes a shield where the game has one, never nothing.
                if (slot == GearSlot.OffHand && piece.Item.IsNothing)
                {
                    shield = !look.Own(slot).Item.IsNothing;
                    continue;
                }

                answers.Add(glamourer.Wear(Character, slot, ToItem(slot, piece)));
            }
        }

        // As another race or sex Glamourer would choose what it can't keep by itself, so it gets all of it.
        var traits = look.Appearance.SameKind(sentAppearance) ? look.Appearance.DifferentFrom(sentAppearance).ToArray() : Traits.All;
        if (traits.Length > 0)
        {
            nextSend = now + ShapePauseMs;
            answers.Add(WithoutReloads(() => look.IsReshaped
                ? glamourer.Shape(Character, look.Appearance, traits)
                : glamourer.Revert(Character, Parts.Appearance)));
        }

        if (answers.Contains(GlamourerAnswer.Locked))
        {
            // It didn't happen, so the window shouldn't show it either.
            problem = LockedText;
            look.Adopt(agreed, sentToggles, sentAppearance);
            return;
        }

        problem = answers.Contains(GlamourerAnswer.Failed) ? FailedText
            : shield ? "Glamourer can't empty the off hand."
            : null;
        Remember();
    }

    /// <summary>
    /// "Revert to Game". Glamourer always gets to do that, also when nothing seems to be different here: it can
    /// change more than this window shows.
    /// </summary>
    private GlamourerAnswer RevertAll()
    {
        seenReverts = look.RevertVersion;
        var answer = WithoutReloads(() => glamourer.Revert(Character, Parts.Both));
        if (answer != GlamourerAnswer.Done) return answer;

        // What is picked after it starts from there.
        Array.Clear(sent);
        foreach (var toggle in Toggles.All) sentToggles[(int)toggle] = look.IsOnInGame(toggle);
        sentAppearance = look.OwnAppearance;
        return answer;
    }

    private GlamourerAnswer WithoutReloads(Func<GlamourerAnswer> call)
    {
        Reloads?.Hold();
        try
        {
            return call();
        }
        finally
        {
            Reloads?.Release();
        }
    }

    private static GlamourerItem ToItem(GearSlot slot, Piece piece)
        => new(GlamourerIds.Of(slot, piece.Item), piece.ShownDye(0), piece.ShownDye(1));

    /// <summary>Takes over what the character wears in Glamourer. Returns false to try again.</summary>
    private bool Read()
    {
        worn.Clear();
        toggles.Clear();
        var answer = glamourer.Read(Character, worn, toggles, out var appearance);
        lockedReads = answer == GlamourerAnswer.Locked ? lockedReads + 1 : 0;
        // For a moment right after a change they still look as before that. Only someone new can't wait.
        if (lockedReads > 0 && (!isKnown || IsLocked) && Draw?.Invoke() is { } drawing)
        {
            isKnown = true;
            look.Follow(drawing.Pieces);
            look.Follow(drawing.Appearance);
            Remember();
        }

        if (answer != GlamourerAnswer.Done) return false;

        isKnown = true;
        // The other plugin let go.
        if (problem == LockedText) problem = null;

        var pieces = new Piece?[GearSlots.Count];
        foreach (var (slot, item) in worn)
            if (GlamourerIds.Find(catalog, slot, item.Id) is { } found) pieces[(int)slot] = new Piece(found, item.Dye1, item.Dye2);

        look.Follow(pieces);
        foreach (var (toggle, on) in toggles) look.Follow(toggle, on);
        if (appearance != null) look.Follow(appearance);
        Remember();
        return true;
    }

    private void Remember()
    {
        foreach (var slot in GearSlots.All)
        {
            sent[(int)slot] = look.Override(slot);
            agreed[(int)slot] = look.Picked(slot);
        }

        foreach (var toggle in Toggles.All) sentToggles[(int)toggle] = look.IsOn(toggle);
        sentAppearance = look.Appearance;
    }
}
