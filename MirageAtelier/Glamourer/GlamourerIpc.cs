using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using MirageAtelier.Body;
using MirageAtelier.Gear;
using Newtonsoft.Json.Linq;

namespace MirageAtelier.Glamourer;

/// <summary>
/// Glamourer, through the calls it offers to other plugins. Thanks to Ottermandias for keeping them
/// open and well documented.
/// </summary>
public sealed unsafe class GlamourerIpc : IGlamourer, IDisposable
{
    private const uint NoKey = 0;

    /// <summary>Like a click in Glamourer itself: it lasts until that piece of real gear changes.</summary>
    private const ulong Once = 1;
    private const ulong Equipment = 2;
    private const ulong Customization = 4;
    private const byte Glasses = 1;

    private readonly ICallGateSubscriber<int, byte, ulong, IReadOnlyList<byte>, uint, ulong, int> setItem;
    private readonly ICallGateSubscriber<int, byte, ulong, uint, ulong, int> setBonusItem;
    private readonly ICallGateSubscriber<int, ulong, bool, uint, ulong, int> setMetaState;
    private readonly ICallGateSubscriber<int, uint, (int, JObject?)> getState;
    private readonly ICallGateSubscriber<object, int, uint, ulong, int> applyState;
    private readonly ICallGateSubscriber<int, uint, ulong, int> revertState;
    private readonly ICallGateSubscriber<nint, object?>[] stateChanged;
    private readonly IClientState clientState;
    private readonly IPluginLog log;

    // Everyone who is asked about, and those of them that changed since.
    private readonly HashSet<int> watched = [];
    private readonly HashSet<int> changed = [];

    public GlamourerIpc(IDalamudPluginInterface plugin, IClientState clientState, IPluginLog log)
    {
        this.clientState = clientState;
        this.log = log;
        setItem = plugin.GetIpcSubscriber<int, byte, ulong, IReadOnlyList<byte>, uint, ulong, int>("Glamourer.SetItem.V3");
        setBonusItem = plugin.GetIpcSubscriber<int, byte, ulong, uint, ulong, int>("Glamourer.SetBonusItem");
        setMetaState = plugin.GetIpcSubscriber<int, ulong, bool, uint, ulong, int>("Glamourer.SetMetaState");
        getState = plugin.GetIpcSubscriber<int, uint, (int, JObject?)>("Glamourer.GetState");
        applyState = plugin.GetIpcSubscriber<object, int, uint, ulong, int>("Glamourer.ApplyState");
        revertState = plugin.GetIpcSubscriber<int, uint, ulong, int>("Glamourer.RevertState");
        // Glamourer announces its changes under Penumbra's name. Both, in case that gets corrected.
        stateChanged =
        [
            plugin.GetIpcSubscriber<nint, object?>("Penumbra.StateChanged.V2"),
            plugin.GetIpcSubscriber<nint, object?>("Glamourer.StateChanged.V2"),
        ];
        foreach (var gate in stateChanged) gate.Subscribe(OnStateChanged);
    }

    public void Dispose()
    {
        foreach (var gate in stateChanged) gate.Unsubscribe(OnStateChanged);
    }

    public bool IsOn => setItem.HasFunction && setBonusItem.HasFunction && setMetaState.HasFunction && getState.HasFunction
        && applyState.HasFunction && revertState.HasFunction;

    private void OnStateChanged(nint character)
    {
        // In group pose it tells about the copy, and not whose copy that is.
        var objects = GameObjectManager.Instance()->Objects.IndexSorted;
        foreach (var index in watched)
            if (clientState.IsGPosing || (nint)objects[index].Value == character) changed.Add(index);
    }

    public bool TakeChanged(int character)
    {
        watched.Add(character);
        return changed.Remove(character);
    }

    public GlamourerAnswer Read(int character, IDictionary<GearSlot, GlamourerItem> worn, IDictionary<Toggle, bool> toggles, out Appearance? appearance)
    {
        appearance = null;
        try
        {
            var (code, state) = getState.InvokeFunc(character, NoKey);
            if (state == null) return ToAnswer(code);

            foreach (var slot in GearSlots.All)
            {
                if (slot == GearSlot.Facewear)
                {
                    if ((ulong?)state["Bonus"]?["Glasses"]?["BonusId"] is { } glasses) worn[slot] = new GlamourerItem(glasses, 0, 0);
                }
                else if (state["Equipment"]?[NameOf(slot)] is JObject piece && (ulong?)piece["ItemId"] is { } id)
                {
                    worn[slot] = new GlamourerItem(id, (byte?)piece["Stain"] ?? 0, (byte?)piece["Stain2"] ?? 0);
                }
            }

            if ((bool?)state["Equipment"]?["Weapon"]?["Show"] is { } weapon) toggles[Toggle.Weapon] = weapon;
            if ((bool?)state["Equipment"]?["Hat"]?["Show"] is { } hat) toggles[Toggle.Hat] = hat;
            if ((bool?)state["Equipment"]?["Visor"]?["IsToggled"] is { } visor) toggles[Toggle.Visor] = visor;
            if ((bool?)state["Customize"]?["Wetness"]?["Value"] is { } wet) toggles[Toggle.Wet] = wet;
            appearance = AppearanceIn(state);

            return worn.Count > 0 ? GlamourerAnswer.Done : GlamourerAnswer.Failed;
        }
        catch (Exception ex)
        {
            return Failed(ex);
        }
    }

    public GlamourerAnswer Wear(int character, GearSlot slot, GlamourerItem item)
    {
        try
        {
            if (slot == GearSlot.Facewear) return ToAnswer(setBonusItem.InvokeFunc(character, Glasses, item.Id, NoKey, Once));

            // Has to be a List: Dalamud passes it on as JSON, and a byte array would turn into text there.
            var dyes = new List<byte> { item.Dye1, item.Dye2 };
            return ToAnswer(setItem.InvokeFunc(character, NumberOf(slot), item.Id, dyes, NoKey, Once));
        }
        catch (Exception ex)
        {
            return Failed(ex);
        }
    }

    public GlamourerAnswer Switch(int character, Toggle toggle, bool on)
    {
        var flag = toggle switch
        {
            Toggle.Wet => 0x01UL,
            Toggle.Hat => 0x02UL,
            Toggle.Visor => 0x04UL,
            _ => 0x08UL,
        };

        try
        {
            return ToAnswer(setMetaState.InvokeFunc(character, flag, on, NoKey, Once));
        }
        catch (Exception ex)
        {
            return Failed(ex);
        }
    }

    private static Appearance? AppearanceIn(JObject state)
    {
        var traits = new Dictionary<Trait, byte>();
        foreach (var trait in Traits.All)
        {
            if ((byte?)state["Customize"]?[NameOf(trait)]?["Value"] is not { } value) return null;
            traits[trait] = value;
        }

        return Appearance.FromTraits(traits);
    }

    public GlamourerAnswer Shape(int character, Appearance appearance, IReadOnlyCollection<Trait> traits)
    {
        try
        {
            // It has no call for a single trait, only for a whole state. So it gets its own state back with
            // the new values in it, and with only those marked to be applied.
            var (code, state) = getState.InvokeFunc(character, NoKey);
            if (state == null) return ToAnswer(code);
            if (state["Customize"] is not JObject customize || AppearanceIn(state) == null) return GlamourerAnswer.Failed;

            foreach (var part in customize.Properties())
                if (part.Value is JObject value) value["Apply"] = false;
            foreach (var trait in Traits.All)
                customize[NameOf(trait)] = new JObject { ["Value"] = appearance[trait], ["Apply"] = traits.Contains(trait) };

            // Colours beyond the game's own, and changes to materials. Without these it leaves them alone.
            state.Remove("Parameters");
            state.Remove("Materials");
            return ToAnswer(applyState.InvokeFunc(state, character, NoKey, Once | Customization));
        }
        catch (Exception ex)
        {
            return Failed(ex);
        }
    }

    public GlamourerAnswer Revert(int character, Parts parts)
    {
        var what = (parts.HasFlag(Parts.Gear) ? Equipment : 0) | (parts.HasFlag(Parts.Appearance) ? Customization : 0);
        try
        {
            return ToAnswer(revertState.InvokeFunc(character, NoKey, what));
        }
        catch (Exception ex)
        {
            return Failed(ex);
        }
    }

    private GlamourerAnswer Failed(Exception ex)
    {
        log.Warning(ex, "Glamourer didn't answer");
        return GlamourerAnswer.Failed;
    }

    private static GlamourerAnswer ToAnswer(int code) => code switch
    {
        0 or 1 => GlamourerAnswer.Done, // success, or nothing to do
        6 => GlamourerAnswer.Locked,
        _ => GlamourerAnswer.Failed,
    };

    private static string NameOf(GearSlot slot) => slot switch
    {
        GearSlot.RightRing => "RFinger",
        GearSlot.LeftRing => "LFinger",
        _ => slot.ToString(),
    };

    private static string NameOf(Trait trait) => trait switch
    {
        Trait.Sex => "Gender",
        Trait.Tribe => "Clan",
        Trait.RightEyeColor => "EyeColorRight",
        Trait.LeftEyeColor => "EyeColorLeft",
        >= Trait.Feature1 and <= Trait.Feature7 => $"FacialFeature{trait - Trait.Feature1 + 1}",
        Trait.FeatureColor => "TattooColor",
        Trait.Build => "MuscleMass",
        Trait.Bust => "BustSize",
        Trait.FacePaintFlipped => "FacePaintReversed",
        _ => trait.ToString(),
    };

    private static byte NumberOf(GearSlot slot) => slot switch
    {
        GearSlot.MainHand => 1,
        GearSlot.OffHand => 2,
        GearSlot.Head => 3,
        GearSlot.Body => 4,
        GearSlot.Hands => 5,
        // 6 was the belt.
        GearSlot.Legs => 7,
        GearSlot.Feet => 8,
        GearSlot.Ears => 9,
        GearSlot.Neck => 10,
        GearSlot.Wrists => 11,
        GearSlot.RightRing => 12,
        GearSlot.LeftRing => 14,
        _ => 0,
    };
}
