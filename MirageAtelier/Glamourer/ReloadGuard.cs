using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using MirageAtelier.Gear;

namespace MirageAtelier.Glamourer;

/// <summary>Keeps gear that stays the same from loading again.</summary>
public interface IReloads
{
    /// <summary>From here on, what is on already isn't loaded again.</summary>
    void Hold();

    void Release();
}

/// <summary>
/// Glamourer's own window changes only the hair when you pick another hair. Other plugins can only hand it
/// a whole look, and then it puts everything on again, both weapons and every piece of armour, which makes
/// the character flicker. This stops that during such a call.
///
/// Weapons load right away, so those calls are left out. Armour only goes on the game's list of slots to
/// load, for later in the frame, so what doesn't change is taken off that list again. The model is then as
/// it is after a click in Glamourer itself. Where anything is different from what we expect, it loads.
/// </summary>
public sealed unsafe class ReloadGuard(IPluginLog log) : IReloads
{
    private const int GlassesEntry = GearSlots.ArmorCount;
    private const ulong ArmorBits = 0xFF_FFFF_FFFF;
    private const ulong GlassesBits = 0xFF_FFFF;
    private const long LogPauseMs = 5000;

    /// <summary>A model right after its body changed, before its gear is put on again.</summary>
    private sealed class Snapshot
    {
        public Human* Model;
        public uint Loading;
        public ulong Glasses;
        public readonly ulong[] Worn = new ulong[GearSlots.ArmorCount];
    }

    /// <summary>What the game remembers of a slot that is on its list. Found by the makers of Penumbra.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 32)]
    private struct Asked
    {
        [FieldOffset(0)] public ulong Armor;
        [FieldOffset(8)] public ulong Glasses;
    }

    private readonly List<Snapshot> models = [];
    private int weapons;
    private long nextLog;

    public bool IsHolding { get; private set; }

    public void Hold()
    {
        IsHolding = true;
        weapons = 0;
        models.Clear();
    }

    /// <summary>Call when the game changed the body of a model.</summary>
    public void BodyChanged(Human* model)
    {
        if (!IsHolding) return;

        var now = new Snapshot { Model = model, Loading = model->SlotNeedsUpdateBitfield, Glasses = model->GlassesModels[0].Value & GlassesBits };
        for (var i = 0; i < now.Worn.Length; i++) now.Worn[i] = model->EquipmentModels[i].Value & ArmorBits;
        models.RemoveAll(m => m.Model == model);
        models.Add(now);
    }

    /// <summary>Counts a weapon that wasn't loaded again.</summary>
    public void WeaponKept() => weapons++;

    public void Release()
    {
        IsHolding = false;
        var kept = 0u;
        var first = 0u;
        var loading = 0u;
        Span<ulong> armor = stackalloc ulong[GearSlots.ArmorCount];
        foreach (var before in models)
        {
            var model = before.Model;
            var asked = (Asked*)model->ChangedEquipData;
            if (asked == null) continue;

            for (var i = 0; i < armor.Length; i++) armor[i] = asked[i].Armor & ArmorBits;
            var sameGlasses = (asked[GlassesEntry].Glasses & GlassesBits) == before.Glasses;
            kept = Needless(before.Loading, model->SlotNeedsUpdateBitfield, before.Worn, armor, sameGlasses);
            model->SlotNeedsUpdateBitfield &= ~kept;
            first = before.Loading;
            loading = model->SlotNeedsUpdateBitfield;
        }

        models.Clear();
        var now = Environment.TickCount64;
        if (now < nextLog || (kept == 0 && weapons == 0)) return;
        nextLog = now + LogPauseMs;
        log.Debug("Changed the body through Glamourer. Kept from loading again: {Slots} slots, {Weapons} weapons. Loading: {First:X} for the body, {Loading:X} in all",
            BitOperations.PopCount(kept), weapons, first, loading);
    }

    /// <summary>Which slots on the game's list don't need to be there, one bit for each.</summary>
    /// <param name="before">The list right after the body changed.</param>
    /// <param name="after">The list with the gear on it.</param>
    /// <param name="worn">What each armour slot had.</param>
    /// <param name="asked">What it should get.</param>
    public static uint Needless(uint before, uint after, ReadOnlySpan<ulong> worn, ReadOnlySpan<ulong> asked, bool sameGlasses)
    {
        const uint allArmor = (1u << GearSlots.ArmorCount) - 1;
        var added = after & ~before;
        var needless = 0u;
        for (var i = 0; i < worn.Length; i++)
            if ((added & (1u << i)) != 0 && worn[i] == asked[i]) needless |= 1u << i;

        // The higher ones are the glasses, and what goes along with a hat.
        if (sameGlasses && (added & allArmor) == needless) needless |= added;
        // A new size or colour loads nothing by itself. But the game works through the list and then clears up
        // after it, so it gets to do that with one small thing.
        return needless == after ? needless & ~Smallest(needless, worn) : needless;
    }

    /// <summary>The slot that no one sees loading: an accessory that isn't there, or else a ring. All of them if there's none.</summary>
    private static uint Smallest(uint slots, ReadOnlySpan<ulong> worn)
    {
        var found = 0u;
        for (var i = GearSlot.Ears.ModelIndex(); i <= GearSlot.LeftRing.ModelIndex(); i++)
        {
            if ((slots & (1u << i)) == 0) continue;
            found = 1u << i;
            if (worn[i] == 0) break;
        }

        return found != 0 ? found : slots;
    }
}
