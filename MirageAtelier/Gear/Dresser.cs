using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using MirageAtelier.Body;
using MirageAtelier.Glamourer;
using CharacterStruct = FFXIVClientStructs.FFXIV.Client.Game.Character.Character;
using GameObjectStruct = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;
using ObjectKind = FFXIVClientStructs.FFXIV.Client.Game.Object.ObjectKind;
using SceneObjectType = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.ObjectType;

namespace MirageAtelier.Gear;

/// <summary>
/// The engine: puts every <see cref="Person"/>'s look on their character in the game. That's always you, and
/// everyone else the window shows or changed.
///
/// The game keeps two things apart: the character (what they really wear, from the server) and the
/// drawn model. Only the drawn model is touched here, so the real gear is always there to read and to
/// go back to, and nothing is ever sent to the server.
///
/// Two parts work together:
/// - Every frame, <see cref="Sync"/> compares the drawn model with the look and sends what differs.
///   This also catches a model the game built again (a new zone, group pose).
/// - The hooks catch the game itself dressing the character (a gear or job change) and swap our piece
///   in at that moment, so the real gear never flashes up in between.
/// The body works the same way, in <see cref="Shaper"/>.
///
/// While Glamourer is on it does the dressing instead, see <see cref="GlamourerLink"/>.
/// </summary>
public sealed unsafe class Dresser : IDisposable, ICrowd
{
    /// <summary>Group pose and cutscenes draw copies of the characters, in this part of the object table.</summary>
    private const int FirstCopy = 200;
    private const int LastCopy = 239;

    /// <summary>The characters in windows, like the one for trying on gear, are in this part.</summary>
    private const int FirstPortrait = 440;
    private const int LastPortrait = 448;

    /// <summary>
    /// How long someone is kept up to date after the window showed or changed them last. Their own look needs
    /// a moment to come back.
    /// </summary>
    private const long KeepMs = 3000;

    private const int GlassesPart = GearSlots.ArmorCount;
    private const int MainHandPart = GlassesPart + 1;
    private const int OffHandPart = GlassesPart + 2;
    private const int PartCount = GlassesPart + 3;

    private delegate byte SetSlotModelDelegate(CharacterBase* model, uint slot, EquipmentModelId* data);

    private delegate void LoadWeaponDelegate(DrawDataContainer* container, uint slot, ulong weapon, byte redrawOnEquality,
        byte a5, byte skipGameObject, byte a7, byte a8);

    private readonly ItemCatalog catalog;
    private readonly IFramework framework;
    private readonly IClientState clientState;
    private readonly ITargetManager targets;
    private readonly ICondition condition;
    private readonly IGameInteropProvider interop;
    private readonly IPluginLog log;
    private readonly IGlamourer glamourer;

    private Hook<SetSlotModelDelegate>? armorHook;
    private Hook<SetSlotModelDelegate>? glassesHook;
    private readonly Hook<LoadWeaponDelegate> weaponHook;
    private readonly Shaper shaper;
    private readonly ReloadGuard reloads;

    /// <summary>What this engine knows about one character.</summary>
    private sealed class Subject(Dresser dresser, Person person, GlamourerLink link) : Shape(person.Look)
    {
        public readonly Person Person = person;
        public readonly GlamourerLink Link = link;
        public readonly Drawn Original = new();
        public readonly Dictionary<int, Drawn> Copies = [];

        /// <summary>Their name as the game has it.</summary>
        public byte[] Name = [];

        /// <summary>The values their own gear was read from, so it's only looked up again after a change.</summary>
        public readonly ulong[] OwnValues = new ulong[GearSlots.Count];
        public bool OwnKnown;

        /// <summary>What this engine set the weapon and the visor to, where that isn't what the game has.</summary>
        public readonly bool?[] Switched = new bool?[Toggles.Count];
        public long NextSwitch;

        /// <summary>Glamourer is on and dresses them. This engine then only reads.</summary>
        public bool IsStandby;

        /// <summary>When the window showed or changed them last.</summary>
        public long Touched;
        public int SeenPicks;

        protected internal override bool Owns(Human* human) => dresser.Owns(this, human);

        protected internal override bool IsMissing() => dresser.IsMissing(this);

        /// <summary>For when their models are gone, or someone else takes over.</summary>
        public void ForgetModels()
        {
            Original.Forget();
            Copies.Clear();
        }
    }

    // You are always the first.
    private readonly List<Subject> subjects = [];
    private readonly Subject you;
    private ulong contentId;
    private bool failed;

    public Dresser(ItemCatalog catalog, IGlamourer glamourer, IFramework framework, IClientState clientState, ITargetManager targets,
        ICondition condition, IGameInteropProvider interop, IPluginLog log)
    {
        this.catalog = catalog;
        this.glamourer = glamourer;
        this.framework = framework;
        this.clientState = clientState;
        this.targets = targets;
        this.condition = condition;
        this.interop = interop;
        this.log = log;

        reloads = new ReloadGuard(log);
        shaper = new Shaper(human => reloads.BodyChanged((Human*)human), interop, log);
        you = Add(new Person(isYou: true));
        weaponHook = interop.HookFromAddress<LoadWeaponDelegate>((nint)DrawDataContainer.MemberFunctionPointers.LoadWeapon, OnLoadWeapon);
        weaponHook.Enable();
        framework.Update += OnUpdate;
    }

    private Subject Add(Person person)
    {
        var subject = new Subject(this, person, new GlamourerLink(person.Look, catalog, glamourer) { Reloads = reloads });
        subject.Link.Draw = () => ReadDrawing(subject);
        subjects.Add(subject);
        shaper.Add(subject);
        return subject;
    }

    private void Remove(Subject subject)
    {
        subject.Person.IsHere = false;
        subjects.Remove(subject);
        shaper.Remove(subject);
    }

    /// <summary>Set when something went wrong and the engine stopped, for the window to show.</summary>
    public bool Failed => failed;

    /// <summary>
    /// Why the last change of someone didn't go through, or null. The one the window shows comes first.
    /// </summary>
    public string? Problem
    {
        get
        {
            string? other = null;
            foreach (var subject in subjects)
            {
                if (subject.Link.Problem is not { } problem) continue;
                if (subject.Person.IsShown) return problem;
                other ??= problem;
            }

            return other;
        }
    }

    /// <summary>Glamourer dresses you now.</summary>
    public bool IsLinked => you.Link.IsLinked;

    /// <summary>
    /// Puts everyone's own gear and appearance back. Another face takes the game a few frames, so call this a
    /// moment before <see cref="Dispose"/>. With Glamourer on, the looks are Glamourer's and stay.
    /// </summary>
    public void GiveBack()
    {
        if (failed) return;
        foreach (var subject in subjects)
            if (!subject.IsStandby) subject.Look.RestoreAll();
    }

    /// <summary>Puts everyone's own gear back and lets go of the game. Call on the framework thread.</summary>
    public void Dispose()
    {
        framework.Update -= OnUpdate;
        try
        {
            GiveBack();
            if (!failed) SyncAll();
            ShowEveryone();
        }
        catch (Exception ex)
        {
            log.Error(ex, "Could not put everyone's own gear back");
        }

        shaper.Dispose();
        weaponHook.Dispose();
        armorHook?.Dispose();
        glassesHook?.Dispose();
    }

    private void ShowEveryone()
    {
        foreach (var subject in subjects) subject.ShowAgain();
    }

    private void OnUpdate(IFramework _)
    {
        if (failed) return;
        try
        {
            SyncAll();
        }
        catch (Exception ex)
        {
            // Stop rather than fail again every frame.
            failed = true;
            foreach (var subject in subjects) subject.IsOn = false;
            ShowEveryone();
            log.Error(ex, "The engine stopped");
        }
    }

    private void SyncAll()
    {
        foreach (var subject in subjects) subject.NextFrame();

        var local = (CharacterStruct*)Control.GetLocalPlayer();
        if (local == null || !clientState.IsLoggedIn)
        {
            while (subjects.Count > 1) Remove(subjects[^1]);
            you.Look.HasCharacter = false;
            // What Glamourer dressed them in is read again after the next login.
            if (you.IsStandby) you.Look.Forget();
            you.Link.Stop();
            you.ForgetModels();
            you.ForgetModel();
            return;
        }

        // A different character starts in their own gear. The id can be 0 for a moment while loading.
        if (local->ContentId != 0 && contentId != local->ContentId)
        {
            if (contentId != 0)
            {
                you.Look.Forget();
                you.Link.Stop();
            }

            contentId = local->ContentId;
            you.OwnKnown = false;
        }

        var now = Environment.TickCount64;
        Sync(you, local, now);
        for (var i = subjects.Count - 1; i > 0; i--)
        {
            var subject = subjects[i];
            try
            {
                var character = Find(subject);
                subject.Person.IsHere = character != null;
                if (character != null) Sync(subject, character, now);
                else LoseSight(subject);
                if (!IsNeeded(subject, now)) Remove(subject);
            }
            catch (Exception ex)
            {
                // That one goes, and everyone else goes on.
                log.Error(ex, "Could not go on with {Name}", subject.Person.Name);
                subject.IsOn = false;
                Remove(subject);
            }
        }
    }

    /// <summary>Changed people stay, also out of sight: they get their look again when they come back. Glamourer remembers those by itself.</summary>
    private static bool IsNeeded(Subject subject, long now)
    {
        var look = subject.Look;
        if ((subject.Person.IsShown && subject.Person.IsHere) || look.PickVersion != subject.SeenPicks)
        {
            subject.SeenPicks = look.PickVersion;
            subject.Touched = now;
        }

        return now - subject.Touched < KeepMs || (!subject.IsStandby && look.IsChanged);
    }

    private static void LoseSight(Subject subject)
    {
        subject.Link.Stop();
        subject.ForgetModels();
        subject.ForgetModel();
    }

    /// <summary>Brings one character's look up to date with the game, and the game with their look.</summary>
    private void Sync(Subject subject, CharacterStruct* character, long now)
    {
        subject.Person.Id = character->GameObject.GetGameObjectId();
        var name = NameOf(&character->GameObject);
        if (!name.SequenceEqual(subject.Name))
        {
            subject.Name = name.ToArray();
            subject.Person.Name = Encoding.UTF8.GetString(name);
        }

        ReadOwnGear(subject, character);
        subject.Look.HasCharacter = true;

        // Glamourer reads the toggles from the same place, and has to find the game's own there.
        if (!subject.IsStandby && subject.Link.CanLink) SwitchBack(subject, character);

        var wasStandby = subject.IsStandby;
        subject.Link.Character = character->GameObject.ObjectIndex;
        subject.IsStandby = subject.Link.Update(now);
        // Whoever takes over starts from scratch.
        if (subject.IsStandby != wasStandby) subject.ForgetModels();

        Measure(subject.Look, character);
        subject.IsOn = !subject.IsStandby;
        if (subject.IsStandby) return;
        Sync(subject, character, subject.Original);
        SyncToggles(subject, character, isCopy: false);
        SyncCopies(subject, character);
    }

    // Finding people.

    public Person You => you.Person;

    /// <summary>Where someone is now, or null when they are gone.</summary>
    private CharacterStruct* Find(Subject subject)
    {
        if (subject == you) return (CharacterStruct*)Control.GetLocalPlayer();

        var id = subject.Person.Id;
        ref var objects = ref GameObjectManager.Instance()->Objects;
        var last = objects.IndexSorted[subject.Link.Character].Value;
        if (last == null || (ulong)last->GetGameObjectId() != id) last = objects.GetObjectByGameObjectId(id);
        return last != null && last->IsCharacter() ? (CharacterStruct*)last : null;
    }

    public Person? Meet(ulong id)
    {
        if (failed || !clientState.IsLoggedIn || Control.GetLocalPlayer() == null) return null;
        if (id == you.Person.Id) return you.Person;

        var now = Environment.TickCount64;
        if (subjects.Find(s => s.Person.Id == id) is { } known)
        {
            known.Touched = now;
            return known.Person.IsHere ? known.Person : null;
        }

        // Some NPCs share their id with others of the same kind, so take the nearest.
        CharacterStruct* nearest = null;
        var distance = float.MaxValue;
        var here = ((CharacterStruct*)Control.GetLocalPlayer())->GameObject.Position;
        foreach (var thing in GameObjectManager.Instance()->Objects.IndexSorted)
        {
            var other = thing.Value;
            if (other == null || (ulong)other->GetGameObjectId() != id || !other->IsCharacter()) continue;
            if (HumanOf((CharacterStruct*)other) == null || Vector3.Distance(here, other->Position) >= distance) continue;
            nearest = (CharacterStruct*)other;
            distance = Vector3.Distance(here, other->Position);
        }

        if (nearest == null) return null;
        var subject = Add(new Person(isYou: false) { Id = id });
        subject.Touched = now;
        // Right away, so the window never shows them half known. That one's place is kept, too.
        Sync(subject, nearest, now);
        subject.SeenPicks = subject.Look.PickVersion;
        return subject.Person;
    }

    public List<Neighbor> FindNeighbors()
    {
        var found = new List<Neighbor>();
        var local = Control.GetLocalPlayer();
        if (local == null) return found;

        var here = local->Character.GameObject.Position;
        var objects = GameObjectManager.Instance()->Objects.IndexSorted;
        var hasCopies = HasCopies;
        for (var i = 1; i < objects.Length; i++)
        {
            // The one they are a copy of is in the list already.
            if ((hasCopies && i is >= FirstCopy and <= LastCopy) || i is >= FirstPortrait and <= LastPortrait) continue;

            var thing = objects[i].Value;
            if (thing == null || !thing->IsCharacter()) continue;
            var character = (CharacterStruct*)thing;
            if (HumanOf(character) == null) continue;

            var isPlayer = thing->ObjectKind == ObjectKind.Pc;
            found.Add(new Neighbor(thing->GetGameObjectId(), Encoding.UTF8.GetString(NameOf(thing)), isPlayer,
                isPlayer && character->IsPartyMember, isPlayer && character->IsFriend, Vector3.Distance(here, thing->Position)));
        }

        return found;
    }

    public ulong? TargetId
    {
        get
        {
            var target = clientState.IsGPosing ? targets.GPoseTarget : targets.Target;
            if (failed || !you.Look.HasCharacter || target == null || target.Address == nint.Zero) return null;

            var thing = (GameObjectStruct*)target.Address;
            if (!thing->IsCharacter() || HumanOf((CharacterStruct*)thing) == null) return null;
            if (!clientState.IsGPosing) return thing->GetGameObjectId();

            // In group pose that's a copy.
            if (thing->ObjectIndex is < FirstCopy or > LastCopy) return thing->GetGameObjectId();
            foreach (var original in GameObjectManager.Instance()->Objects.IndexSorted[..FirstCopy])
                if (original.Value != null && original.Value->IsCharacter() && IsCopyOf((CharacterStruct*)original.Value, thing))
                    return original.Value->GetGameObjectId();
            return null;
        }
    }

    private bool HasCopies => clientState.IsGPosing
        || condition.Any(ConditionFlag.OccupiedInCutSceneEvent, ConditionFlag.WatchingCutscene, ConditionFlag.WatchingCutscene78);

    /// <summary>Dresses the copies of someone that group pose and cutscenes draw.</summary>
    private void SyncCopies(Subject subject, CharacterStruct* original)
    {
        if (!HasCopies)
        {
            subject.Copies.Clear();
            return;
        }

        var objects = GameObjectManager.Instance()->Objects.IndexSorted;
        for (var i = FirstCopy; i <= LastCopy; i++)
        {
            var copy = objects[i].Value;
            if (!IsCopyOf(original, copy))
            {
                subject.Copies.Remove(i);
                continue;
            }

            if (!subject.Copies.TryGetValue(i, out var drawn)) subject.Copies[i] = drawn = new Drawn();
            Sync(subject, (CharacterStruct*)copy, drawn);
            SyncToggles(subject, (CharacterStruct*)copy, isCopy: true);
        }
    }

    /// <summary>By the name, which only players have for themselves. Others also have to look the same.</summary>
    private static bool IsCopyOf(CharacterStruct* original, GameObjectStruct* other)
        => other != null
        && other != &original->GameObject
        && other->IsCharacter()
        && other->ObjectKind == original->GameObject.ObjectKind
        && NameOf(other).SequenceEqual(NameOf(&original->GameObject))
        && (other->ObjectKind == ObjectKind.Pc || Shaper.AppearanceOf(&original->DrawData.CustomizeData)
            .Equals(Shaper.AppearanceOf(&((CharacterStruct*)other)->DrawData.CustomizeData)));

    /// <summary>The name up to its end. What follows in the buffer can be anything.</summary>
    private static ReadOnlySpan<byte> NameOf(GameObjectStruct* thing)
    {
        ReadOnlySpan<byte> name = thing->Name;
        var end = name.IndexOf((byte)0);
        return end < 0 ? name : name[..end];
    }

    /// <summary>
    /// Reads what the character really wears, their job and race into the look. The pieces are only
    /// looked up again when something changed.
    /// </summary>
    private void ReadOwnGear(Subject subject, CharacterStruct* character)
    {
        var look = subject.Look;
        ref var data = ref character->DrawData;
        look.Job = character->ClassJob;
        ReadOwnAppearance(look, character);

        foreach (var slot in GearSlots.All)
        {
            var value = slot switch
            {
                GearSlot.MainHand => data.Weapon(DrawDataContainer.WeaponSlot.MainHand).ModelId.Value,
                GearSlot.OffHand => OwnOffHand(character),
                GearSlot.Facewear => data.GlassesIds[0],
                _ => data.EquipmentModelIds[slot.ModelIndex()].Value,
            };
            if (subject.OwnKnown && subject.OwnValues[(int)slot] == value) continue;

            subject.OwnValues[(int)slot] = value;
            look.SetOwn(slot, slot == GearSlot.Facewear
                ? new Piece(catalog.Find(slot, (uint)value) ?? GearItem.Nothing)
                // Only of you we know the items themselves.
                : Identify(slot, value, subject == you ? EquippedItem(slot) : 0));
        }

        foreach (var toggle in Toggles.All)
        {
            // Outside group pose the game itself never makes anyone wet, only plugins do.
            if (toggle == Toggle.Wet) continue;

            // Still what this engine made it, which says nothing about the game's own.
            var on = IsOn(character, toggle);
            if (subject.Switched[(int)toggle] == on) continue;

            subject.Switched[(int)toggle] = null;
            look.SetOwn(toggle, on);
        }

        subject.OwnKnown = true;
    }

    private static void ReadOwnAppearance(Look look, CharacterStruct* character)
    {
        var now = new ReadOnlySpan<byte>(&character->DrawData.CustomizeData, Appearance.Size);
        // Not while they're still loading.
        if (character->DrawData.CustomizeData.Race != 0 && !now.SequenceEqual(look.OwnAppearance.Data)) look.SetOwn(new Appearance(now));
    }

    /// <summary>
    /// Finds out how tall the character is, once for every race and sex they are shown as. The game only
    /// measures its own record of them, so that gets the shown appearance just for this one question.
    /// </summary>
    private static void Measure(Look look, CharacterStruct* character)
    {
        var shown = look.Appearance;
        if (look.Measured?.Of.SameKind(shown) == true) return;
        // As something else altogether they have another height.
        if (character->ModelContainer.ModelCharaId != 0 || character->DrawData.CustomizeData.Race == 0) return;

        var record = &character->DrawData.CustomizeData;
        var own = *record;
        shown.Data.CopyTo(new Span<byte>(record, Appearance.Size));
        // The game counts in metres.
        var height = character->ModelContainer.CalculateHeight() * 100f;
        *record = own;
        if (height > 0f) look.Measured = (shown, height);
    }

    // The toggles besides the hat, which is part of the head slot, see Look.OverrideValue.

    private static bool IsOn(CharacterStruct* character, Toggle toggle) => toggle switch
    {
        Toggle.Wet => (character->Effects.StatusEffects & EffectContainer.StatusEffect.IsGPoseWet) != 0,
        Toggle.Weapon => !character->DrawData.IsWeaponHidden,
        Toggle.Hat => !character->DrawData.IsHatHidden,
        _ => character->DrawData.IsVisorToggled,
    };

    /// <summary>
    /// The functions behind /displayarms and /visor, and what group pose uses to make someone wet. They only
    /// change the character on this screen.
    /// </summary>
    private static void Switch(CharacterStruct* character, Toggle toggle, bool on)
    {
        if (toggle == Toggle.Weapon) character->DrawData.HideWeapons(!on);
        else if (toggle == Toggle.Visor) character->DrawData.SetVisor(on);
        else if (toggle != Toggle.Wet) return;
        else if (on) character->Effects.StatusEffects |= EffectContainer.StatusEffect.IsGPoseWet;
        else character->Effects.StatusEffects &= ~EffectContainer.StatusEffect.IsGPoseWet;
    }

    private static void SyncToggles(Subject subject, CharacterStruct* character, bool isCopy)
    {
        var look = subject.Look;
        var now = Environment.TickCount64;
        if (now < subject.NextSwitch) return;

        foreach (var toggle in Toggles.All)
        {
            var wanted = look.IsOn(toggle);
            if (toggle == Toggle.Hat || IsOn(character, toggle) == wanted) continue;
            // Group pose has a switch of its own for this one, and other plugins too. Only dry who we made wet.
            if (toggle == Toggle.Wet && !wanted && (isCopy || subject.Switched[(int)toggle] == null)) continue;

            Switch(character, toggle, wanted);
            if (!isCopy) subject.Switched[(int)toggle] = wanted == look.IsOnInGame(toggle) ? null : wanted;
            // When the game doesn't want to, ask again later and not every frame.
            if (IsOn(character, toggle) != wanted) subject.NextSwitch = now + PartState.RetryDelayMs;
        }
    }

    private static void SwitchBack(Subject subject, CharacterStruct* character)
    {
        foreach (var toggle in Toggles.All)
        {
            if (subject.Switched[(int)toggle] == null) continue;
            subject.Switched[(int)toggle] = null;
            Switch(character, toggle, subject.Look.IsOnInGame(toggle));
        }
    }

    /// <summary>The item and dyes behind a model value.</summary>
    /// <param name="likely">See <see cref="ItemCatalog.Identify"/>.</param>
    private Piece Identify(GearSlot slot, ulong value, uint likely = 0) => slot.IsWeapon()
        ? new Piece(catalog.Identify(slot, value & 0xFFFF_FFFF_FFFF, likely), (byte)(value >> 48), (byte)(value >> 56))
        : new Piece(catalog.Identify(slot, value & 0xFFFFFF, likely), (byte)(value >> 24), (byte)(value >> 32));

    /// <summary>
    /// The item the slot most likely shows: the glamour on the equipped item, or that item itself.
    /// Only a hint, to pick the right name among items that share a model.
    /// </summary>
    private static uint EquippedItem(GearSlot slot)
    {
        var manager = InventoryManager.Instance();
        if (manager == null) return 0;
        var container = manager->GetInventoryContainer(InventoryType.EquippedItems);
        if (container == null || !container->IsLoaded) return 0;

        // The off hand of a two-weapon job belongs to the item in the main hand.
        var item = container->GetInventorySlot(slot.EquippedIndex());
        if (slot == GearSlot.OffHand && (item == null || item->ItemId == 0))
            item = container->GetInventorySlot(GearSlot.MainHand.EquippedIndex());
        if (item == null) return 0;
        return item->GlamourId != 0 ? item->GlamourId : item->GetBaseItemId();
    }

    // The character's own values, for going back to them.

    /// <summary>With a monk's older weapons the game keeps the gauntlets here instead of the second fist.</summary>
    private static bool HasOwnGauntlets(CharacterStruct* character)
    {
        ref var main = ref character->DrawData.Weapon(DrawDataContainer.WeaponSlot.MainHand).ModelId;
        ref var off = ref character->DrawData.Weapon(DrawDataContainer.WeaponSlot.OffHand).ModelId;
        return GearItem.IsGauntletSet(main.Id) && off.Id != 0 && off.Variant == 0;
    }

    private static ulong OwnOffHand(CharacterStruct* character)
    {
        ref var data = ref character->DrawData;
        return HasOwnGauntlets(character)
            ? data.Weapon(DrawDataContainer.WeaponSlot.MainHand).ModelId.Value + 50
            : data.Weapon(DrawDataContainer.WeaponSlot.OffHand).ModelId.Value;
    }

    private ulong OwnValue(CharacterStruct* character, int part)
    {
        ref var data = ref character->DrawData;
        switch (part)
        {
            case MainHandPart: return data.Weapon(DrawDataContainer.WeaponSlot.MainHand).ModelId.Value;
            case OffHandPart: return OwnOffHand(character);
            case GlassesPart: return catalog.Find(GearSlot.Facewear, data.GlassesIds[0])?.Model ?? 0;
        }

        var slot = GearSlots.FromModelIndex(part);
        if (slot == GearSlot.Head && data.IsHatHidden) return 0;
        if (slot == GearSlot.Hands && HasOwnGauntlets(character))
        {
            ref var main = ref data.Weapon(DrawDataContainer.WeaponSlot.MainHand).ModelId;
            ref var gauntlets = ref data.Weapon(DrawDataContainer.WeaponSlot.OffHand).ModelId;
            return Piece.ArmorValue(gauntlets.Id | ((ulong)(byte)gauntlets.Type << 16), main.Stain0, main.Stain1);
        }

        return data.EquipmentModelIds[part].Value & 0xFF_FFFF_FFFF;
    }

    private static GearSlot SlotOf(int part) => part switch
    {
        GlassesPart => GearSlot.Facewear,
        MainHandPart => GearSlot.MainHand,
        OffHandPart => GearSlot.OffHand,
        _ => GearSlots.FromModelIndex(part),
    };

    // Dressing one drawn character.

    /// <summary>What was sent to one drawn character, so only differences are sent.</summary>
    private sealed class Drawn
    {
        public Human* Model;
        public readonly PartState[] Parts = new PartState[PartCount];
        public Shaper.State Body;

        public void Start(Human* model)
        {
            Model = model;
            Array.Clear(Parts);
            Body = default;
        }

        public void Forget() => Start(null);
    }

    private static Human* HumanOf(CharacterStruct* character)
    {
        // Turned into something else (a transformation, a quest where you play another character).
        if (character->ModelContainer.ModelCharaId != 0) return null;
        var model = character->GameObject.DrawObject;
        if (model == null || model->Object.GetObjectType() != SceneObjectType.CharacterBase) return null;
        return ((CharacterBase*)model)->GetModelType() == CharacterBase.ModelType.Human ? (Human*)model : null;
    }

    private void Sync(Subject subject, CharacterStruct* character, Drawn drawn)
    {
        var human = HumanOf(character);
        if (human == null)
        {
            drawn.Forget();
            return;
        }

        if (armorHook == null) HookModel(human);
        if (drawn.Model != human) drawn.Start(human);

        var now = Environment.TickCount64;
        shaper.Sync(subject, character, human, ref drawn.Body, drawn == subject.Original && CanRebuild(), now);
        for (var i = 0; i < PartCount; i++)
        {
            var wanted = subject.Look.OverrideValue(SlotOf(i));
            switch (drawn.Parts[i].Next(wanted, Current(character, human, i), now))
            {
                case PartState.Step.Send:
                    Send(character, human, i, wanted!.Value);
                    break;
                case PartState.Step.SendOwn:
                    Send(character, human, i, OwnValue(character, i));
                    break;
            }
        }
    }

    /// <summary>Not while the game needs the model it has: in a cutscene, on the way somewhere, or with a line in the water.</summary>
    private bool CanRebuild() => !clientState.IsGPosing && !condition.Any(ConditionFlag.BetweenAreas, ConditionFlag.BetweenAreas51,
        ConditionFlag.OccupiedInCutSceneEvent, ConditionFlag.WatchingCutscene, ConditionFlag.WatchingCutscene78, ConditionFlag.Fishing);

    /// <summary>Whether this is someone's model, or that of a copy of them.</summary>
    private bool Owns(Subject subject, Human* human)
    {
        var character = Find(subject);
        if (character == null) return false;
        if (character->GameObject.DrawObject == (DrawObject*)human) return HumanOf(character) != null;
        foreach (var (index, _) in subject.Copies)
        {
            var copy = GameObjectManager.Instance()->Objects.IndexSorted[index].Value;
            if (IsCopyOf(character, copy) && copy->DrawObject == (DrawObject*)human) return true;
        }

        return false;
    }

    private bool IsMissing(Subject subject)
    {
        if (!clientState.IsLoggedIn) return false;

        var objects = GameObjectManager.Instance()->Objects.IndexSorted;
        // The player is always the first, also before the game says who that is.
        var character = subject == you ? objects[0].Value : (GameObjectStruct*)Find(subject);
        if (character != null && character->DrawObject == null) return true;
        // Their copies may not have a name yet.
        for (var i = FirstCopy; i <= LastCopy; i++)
        {
            var copy = objects[i].Value;
            if (copy != null && character != null && copy->ObjectKind == character->ObjectKind && copy->DrawObject == null) return true;
        }

        return false;
    }

    /// <summary>The value the drawn character has now, or null while the game is still changing it.</summary>
    private static ulong? Current(CharacterStruct* character, Human* human, int part)
    {
        switch (part)
        {
            case GlassesPart: return human->GlassesModels[0].Value & 0xFF_FFFF_FFFF;
            case MainHandPart: return CurrentWeapon(character, DrawDataContainer.WeaponSlot.MainHand);
            case OffHandPart: return CurrentWeapon(character, DrawDataContainer.WeaponSlot.OffHand);
        }

        if ((human->SlotNeedsUpdateBitfield & (1u << part)) != 0) return null;
        return human->EquipmentModels[part].Value & 0xFF_FFFF_FFFF;
    }

    private static ulong? CurrentWeapon(CharacterStruct* character, DrawDataContainer.WeaponSlot slot)
    {
        var model = character->DrawData.Weapon(slot).DrawData.DrawObject;
        if (model == null || model->Object.GetObjectType() != SceneObjectType.CharacterBase) return null;
        if (((CharacterBase*)model)->GetModelType() != CharacterBase.ModelType.Weapon) return null;

        var weapon = (Weapon*)model;
        return weapon->ModelSetId | ((ulong)weapon->SecondaryId << 16) | ((ulong)weapon->Variant << 32)
            | ((ulong)weapon->Stain0 << 48) | ((ulong)weapon->Stain1 << 56);
    }

    /// <summary>The drawn weapon is this one already, and the game isn't changing it.</summary>
    private static bool HasWeapon(DrawDataContainer* container, uint slot, ulong weapon)
    {
        var model = (Weapon*)container->Weapon((DrawDataContainer.WeaponSlot)slot).DrawData.DrawObject;
        // Nothing there, and nothing to come.
        if (model == null) return (weapon & 0xFFFF) == 0;
        return CurrentWeapon((CharacterStruct*)container->OwnerObject, (DrawDataContainer.WeaponSlot)slot) == weapon && model->ChangedData == null;
    }

    private void Send(CharacterStruct* character, Human* human, int part, ulong value)
    {
        switch (part)
        {
            case MainHandPart:
                SendWeapon(&character->DrawData, 0, value);
                break;
            case OffHandPart:
                SendWeapon(&character->DrawData, 1, value);
                break;
            case GlassesPart:
            {
                var data = new EquipmentModelId { Value = value };
                glassesHook!.Original((CharacterBase*)human, 0, &data);
                break;
            }
            default:
            {
                var data = new EquipmentModelId { Value = value };
                armorHook!.Original((CharacterBase*)human, (uint)part, &data);
                break;
            }
        }
    }

    /// <summary>Changes the drawn weapon only (skipGameObject), and always redraws it.</summary>
    private void SendWeapon(DrawDataContainer* container, uint slot, ulong value)
        => weaponHook.Original(container, slot, value, 1, 0, 1, 0, 0);

    /// <summary>What someone is drawn with right now, whoever did it.</summary>
    private Drawing? ReadDrawing(Subject subject)
    {
        var character = Find(subject);
        var human = character == null ? null : HumanOf(character);
        if (human == null) return null;

        var pieces = new Piece?[GearSlots.Count];
        for (var i = 0; i < PartCount; i++)
        {
            // A weapon that isn't drawn, or a piece that is still loading: what the game has for them.
            var piece = Identify(SlotOf(i), Current(character, human, i) ?? OwnValue(character, i));
            // There are no glasses besides those in the game's list.
            pieces[(int)SlotOf(i)] = i == GlassesPart && piece.Item.Id == 0 ? Piece.Empty : piece;
        }

        // A hidden hat leaves its slot empty, but it's still what they wear.
        if (character->DrawData.IsHatHidden) pieces[(int)GearSlot.Head] = null;
        return new Drawing(pieces, Shaper.AppearanceOf(&human->Customize));
    }

    // The game dressing the character by itself.

    /// <summary>
    /// The two functions that change a drawn character's slots are virtual, so their addresses come
    /// from the first character we see.
    /// </summary>
    private void HookModel(Human* human)
    {
        var table = ((CharacterBase*)human)->VirtualTable;
        glassesHook = interop.HookFromAddress<SetSlotModelDelegate>((nint)table->SetGlassesSlotModel, OnSetGlasses);
        armorHook = interop.HookFromAddress<SetSlotModelDelegate>((nint)table->SetEquipmentSlotModel, OnSetArmor);
        glassesHook.Enable();
        armorHook.Enable();
    }

    private byte OnSetArmor(CharacterBase* model, uint slot, EquipmentModelId* data)
    {
        if (slot < GearSlots.ArmorCount && OverrideFor(model, GearSlots.FromModelIndex((int)slot)) is { } value)
        {
            var ours = new EquipmentModelId { Value = value };
            return armorHook!.Original(model, slot, &ours);
        }

        return armorHook!.Original(model, slot, data);
    }

    private byte OnSetGlasses(CharacterBase* model, uint slot, EquipmentModelId* data)
    {
        if (slot == 0 && OverrideFor(model, GearSlot.Facewear) is { } value)
        {
            var ours = new EquipmentModelId { Value = value };
            return glassesHook!.Original(model, slot, &ours);
        }

        return glassesHook!.Original(model, slot, data);
    }

    private void OnLoadWeapon(DrawDataContainer* container, uint slot, ulong weapon, byte redrawOnEquality, byte a5,
        byte skipGameObject, byte a7, byte a8)
    {
        // Glamourer loads both weapons again whenever we change the body through it.
        if (reloads.IsHolding && slot <= 1 && skipGameObject != 0 && HasWeapon(container, slot, weapon))
        {
            reloads.WeaponKept();
            return;
        }

        // The game's own call goes through unchanged, because it also records the real weapon.
        weaponHook.Original(container, slot, weapon, redrawOnEquality, a5, skipGameObject, a7, a8);
        try
        {
            if (slot > 1 || failed || OwnerOf(container->OwnerObject) is not { IsStandby: false } subject) return;
            var look = subject.Look;
            // The job may have just changed with this weapon, and the look has to know before it answers.
            look.Job = container->OwnerObject->ClassJob;
            if (look.OverrideValue(slot == 0 ? GearSlot.MainHand : GearSlot.OffHand) is { } value && value != weapon)
                SendWeapon(container, slot, value);
        }
        catch (Exception ex)
        {
            log.Error(ex, "Weapon change failed");
        }
    }

    /// <summary>Our value for a slot of this model, or null if it's no one of ours or shows their own gear.</summary>
    private ulong? OverrideFor(CharacterBase* model, GearSlot slot)
    {
        if (failed) return null;
        try
        {
            foreach (var subject in subjects)
                if (!subject.IsStandby && Owns(subject, (Human*)model)) return subject.Look.OverrideValue(slot);
        }
        catch (Exception ex)
        {
            log.Error(ex, "Gear change failed");
        }

        return null;
    }

    /// <summary>Who this character is, or is a copy of.</summary>
    private Subject? OwnerOf(CharacterStruct* character)
    {
        if (character == null) return null;
        foreach (var subject in subjects)
        {
            var original = Find(subject);
            if (original == null) continue;
            if (original == character) return subject;
            foreach (var (index, _) in subject.Copies)
            {
                var copy = GameObjectManager.Instance()->Objects.IndexSorted[index].Value;
                if (copy == (GameObjectStruct*)character && IsCopyOf(original, copy)) return subject;
            }
        }

        return null;
    }
}
