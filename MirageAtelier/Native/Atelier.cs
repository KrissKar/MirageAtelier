using System;
using System.Collections.Generic;
using System.Linq;
using MirageAtelier.Body;
using MirageAtelier.Gear;
using MirageAtelier.Outfits;

namespace MirageAtelier.Native;

/// <summary>What fills the window's right side.</summary>
public enum Page
{
    Character,
    Equipment,
    Outfits,
    Characters,
}

/// <summary>What can be open over the window. One at a time.</summary>
public enum Menu
{
    None,
    Dyes,
    Sort,
    Filter,
    Save,
    Race,
    Link,

    /// <summary>The item popup, kept open.</summary>
    Item,
}

/// <summary>One of the characters an outfit can be linked to. The id is as in <see cref="Outfit.Character"/>.</summary>
public sealed record LinkChoice(Guid? Id, string Name);

/// <summary>
/// Where you are in the window: the page, the chosen slot, the outfit being renamed. Every part of
/// the window reads this and changes it, and it outlives the window, so opening it again continues
/// where you left.
/// </summary>
public sealed class Atelier
{
    private const long MessageMs = 5000;

    private readonly ICrowd crowd;
    private readonly Func<Parts> chosenParts;
    private readonly Configuration config;
    private readonly Action saveConfig;

    private string? message;
    private long messageEnds;

    /// <param name="chosenParts">What the keys that are held down now choose: the gear, the appearance, or both.</param>
    public Atelier(ICrowd crowd, ItemCatalog catalog, BodyCatalog bodies, OutfitStore outfits, CharacterStore characters,
        Func<Parts> chosenParts, Configuration config, Action saveConfig)
    {
        this.crowd = crowd;
        this.chosenParts = chosenParts;
        this.config = config;
        this.saveConfig = saveConfig;
        Catalog = catalog;
        Bodies = bodies;
        Outfits = outfits;
        Characters = characters;
        Filter = new GearFilter(catalog, () => Look, config);
        People = new PeopleList(crowd, config, saveConfig);
        Person = crowd.You;
        Person.IsShown = true;
    }

    // The pieces of each outfit as items, looked up once.
    private readonly Dictionary<Guid, Dictionary<GearSlot, Piece>> resolved = [];

    public ItemCatalog Catalog { get; }
    public OutfitStore Outfits { get; }
    public CharacterStore Characters { get; }
    public BodyCatalog Bodies { get; }
    public GearFilter Filter { get; }
    public PeopleList People { get; }

    /// <summary>The character the whole window is about: you, or someone chosen from the list.</summary>
    public Person Person { get; private set; }

    public Look Look => Person.Look;

    /// <summary>The list of everyone around is open, in a window of its own.</summary>
    public bool IsListOpen { get; private set; }

    /// <summary>On which side of this window that one is.</summary>
    public bool IsListOnLeft
    {
        get => config.PeopleOnLeft;
        set
        {
            config.PeopleOnLeft = value;
            saveConfig();
            Version++;
        }
    }

    /// <summary>Something to know about the last click, for the title bar to show for a moment.</summary>
    public string? Message => Environment.TickCount64 < messageEnds ? message : null;

    /// <summary>Goes up with every change here, so the window knows when to show it.</summary>
    public int Version { get; private set; }

    public Page Page { get; private set; } = Page.Equipment;

    /// <summary>The page the third tab opens: the outfits or the characters, whichever was open last.</summary>
    public Page SavedPage { get; private set; } = Page.Outfits;

    public bool IsSavedPage => Page is Page.Outfits or Page.Characters;

    /// <summary>The page is about the character and not the gear, so the slots on the left are too.</summary>
    public bool ShowsBody => Page is Page.Character or Page.Characters;

    /// <summary>The chosen slot.</summary>
    public GearSlot Slot { get; private set; } = GearSlot.Body;

    /// <summary>The chosen slot of the character page.</summary>
    public Trait Trait { get; private set; } = Trait.HairColor;

    /// <summary>What the character can choose from, as the race they are shown as. Null when that isn't one for players.</summary>
    public BodyOptions? Body => Look.HasCharacter ? Bodies.For(Look.Appearance) : null;

    /// <summary>The open menu.</summary>
    public Menu Menu { get; private set; }

    /// <summary>The slot whose dyes the open menu has.</summary>
    public GearSlot DyeSlot { get; private set; }

    /// <summary>Which of its two dyes the colours are for.</summary>
    public int DyeChannel { get; private set; }

    /// <summary>The search box is open.</summary>
    public bool IsSearching { get; private set; }

    /// <summary>Whether there is a grid to search, sort and filter: not for an off hand that comes with its weapon.</summary>
    public bool HasGrid => Page == Page.Equipment && Look.ComesWith(Slot) == null;

    /// <summary>The outfit or character whose name is being typed.</summary>
    public SavedItem? Renaming { get; private set; }

    /// <summary>What has been typed for it so far.</summary>
    public string NewName { get; private set; } = string.Empty;

    /// <summary>The one that asks "are you sure?".</summary>
    public SavedItem? Deleting { get; private set; }

    /// <summary>The outfit that the open menu links to a character.</summary>
    public Outfit? Linking { get; private set; }

    /// <summary>How far down the list that outfit is.</summary>
    public float LinkingY { get; private set; }

    /// <summary>What the chosen slot shows.</summary>
    public Piece Piece => Look.Shown(Slot);

    /// <summary>How many dyes a slot's piece takes. One that comes with a weapon has the weapon's.</summary>
    public int DyesOf(GearSlot slot) => Look.ComesWith(slot) != null ? 0 : Look.Shown(slot).Item.DyeChannels;

    public SortOrder Sort
    {
        get => config.Sort;
        set
        {
            config.Sort = value;
            saveConfig();
            Version++;
        }
    }

    /// <summary>Goes up when something scrolled: nothing else to show, but the mouse is over something else now.</summary>
    public int Moves { get; private set; }

    public void Moved() => Moves++;

    private void Say(string? text)
    {
        message = text;
        messageEnds = Environment.TickCount64 + MessageMs;
    }

    public void ToggleList()
    {
        CloseMenu();
        IsListOpen = !IsListOpen;
        Version++;
    }

    /// <summary>Puts the list on the other side of the window, where it stays from then on.</summary>
    public void SwitchListSide() => IsListOnLeft = !IsListOnLeft;

    public void CloseList()
    {
        if (IsListOpen) ToggleList();
    }

    /// <summary>Shows someone from the list. From then on the window is about them.</summary>
    public void Choose(ulong id)
    {
        if (crowd.Meet(id) is { } person) Show(person);
        else Say("They are gone.");
    }

    private void Show(Person person)
    {
        CloseMenu();
        Person.IsShown = false;
        Person = person;
        Person.IsShown = true;
        Say(null);
        Version++;
    }

    /// <summary>For when the one the window is about is gone. Then it's about you again.</summary>
    public void LeaveMissingPerson()
    {
        if (!Person.IsHere) Show(crowd.You);
    }

    /// <summary>There is someone else selected in the game to give this look to.</summary>
    public bool HasTarget => crowd.TargetId is { } id && id != Person.Id;

    /// <summary>Makes your own character look like the one in the window.</summary>
    public void ApplyToYou() => ApplyTo(crowd.You);

    /// <summary>Makes the character selected in the game look like the one in the window.</summary>
    public void ApplyToTarget()
    {
        if (HasTarget && crowd.Meet(crowd.TargetId!.Value) is { } person) ApplyTo(person);
    }

    private void ApplyTo(Person person)
    {
        if (person == Person) return;

        var parts = chosenParts();
        // Children and old people have a body of their own, which no one else can have.
        var hasBody = Exists(Look.Appearance);
        // The appearance first, because it decides which gear has a model for them.
        if (parts.HasFlag(Parts.Appearance) && hasBody) person.Look.Wear(Look.Appearance);
        var complete = true;
        if (parts.HasFlag(Parts.Gear)) person.Look.CopyGear(Look, out complete);

        Say(parts.HasFlag(Parts.Appearance) && !hasBody ? "Only the gear of this one can be applied."
            : complete ? null
            : person.IsYou ? "Some pieces don't fit you." : "Some pieces don't fit your target.");
    }

    /// <summary>Someone a player could be.</summary>
    private bool Exists(Appearance appearance) => Bodies.For(appearance) != null
        && appearance.Race == BodyCatalog.RaceOf(appearance.Tribe) && appearance[Trait.BodyType] == 1;

    public void Open(Page page)
    {
        FinishRename();
        CloseMenu();
        Deleting = null;
        Page = page;
        if (IsSavedPage) SavedPage = page;
        Version++;
    }

    public void Select(GearSlot slot)
    {
        Slot = slot;
        Open(Page.Equipment);
    }

    /// <summary>Opens the pictures or colours of a trait.</summary>
    public void Select(Trait trait)
    {
        CloseMenu();
        Trait = trait;
        if (Page != Page.Character) Open(Page.Character);
        Version++;
    }

    /// <summary>The traits that share a slot: the colours of the hair and its highlights, and of both eyes.</summary>
    public static IReadOnlyList<Trait> ShownWith(Trait trait) => trait switch
    {
        Trait.HairColor => [Trait.HairColor, Trait.HighlightsColor],
        Trait.RightEyeColor => [Trait.RightEyeColor, Trait.LeftEyeColor],
        _ => [trait],
    };

    /// <summary>
    /// Gives the character something else for a trait. A colour for highlights or lips also turns those on,
    /// or there would be nothing to see.
    /// </summary>
    public void Choose(Trait trait, byte value)
    {
        if (trait == Trait.HighlightsColor) Look.Pick((trait, value), (Trait.Highlights, 1));
        else if (trait == Trait.LipColor && Body?.HasPictures(trait) == false) Look.Pick((trait, value), (Trait.Lipstick, 1));
        else Look.Pick((trait, value));
    }

    /// <summary>How tall the character is shown, in centimetres. Null while the game hasn't said how tall their kind is.</summary>
    public float? Height => Look.Measured is { } measured && Body is { } options && Look.Appearance.SameKind(measured.Of)
        ? options.HeightAt(Look.Appearance[Trait.Height], measured.Centimetres, measured.Of[Trait.Height])
        : null;

    /// <summary>Shows the character as another tribe, of the same sex.</summary>
    public void Become(byte tribe)
    {
        CloseMenu();
        Look.Become(tribe, Look.Appearance.Sex, Bodies);
    }

    public void ChangeSex()
    {
        CloseMenu();
        if (Body != null) Look.Become(Look.Appearance.Tribe, (byte)(1 - Look.Appearance.Sex), Bodies);
    }

    /// <summary>For when another race doesn't have what's open: only some have a tail.</summary>
    public void CloseStaleTrait()
    {
        if (Body is not { } options || options.Opens(Trait)) return;
        Trait = Trait.HairColor;
        Version++;
    }

    /// <summary>
    /// Empties a slot. The game has no empty main hand, so that goes back to the character's own weapon,
    /// and an off hand that belongs to it stays.
    /// </summary>
    public void Remove(GearSlot slot)
    {
        if (Look.ComesWith(slot) != null) return;
        if (slot != GearSlot.MainHand)
        {
            if (!Look.Shown(slot).Item.IsNothing) Look.TakeOff(slot);
        }
        else if (Look.Picked(slot) != null)
        {
            Look.Restore(slot);
        }
    }

    /// <summary>What a right-click on the slot does, for its tooltip. Null when it does nothing.</summary>
    public string? RemoveHint(GearSlot slot)
    {
        if (Look.ComesWith(slot) != null) return null;
        if (slot == GearSlot.MainHand) return Look.Picked(slot) == null ? null : $"Right-click: back to {(Person.IsYou ? "your" : "their")} own weapon";
        return Look.Shown(slot).Item.IsNothing ? null : "Right-click: take it off";
    }

    /// <summary>A click on a menu's button: opens it, or closes it when it's open.</summary>
    public void ToggleMenu(Menu menu)
    {
        Menu = Menu == menu ? Menu.None : menu;
        Version++;
    }

    /// <summary>Whether the Shift key is held down.</summary>
    public Func<bool> IsShiftDown { get; init; } = () => false;

    /// <summary>Keeps the popup about the piece under the mouse open.</summary>
    public void KeepItem()
    {
        Menu = Menu.Item;
        Version++;
    }

    public void CloseMenu()
    {
        if (Menu == Menu.None) return;
        Menu = Menu.None;
        Version++;
    }

    /// <summary>The same for a slot's dye button.</summary>
    public void ToggleDyes(GearSlot slot)
    {
        var close = AreDyesOpen(slot);
        Menu = close ? Menu.None : Menu.Dyes;
        DyeSlot = slot;
        DyeChannel = 0;
        Version++;
    }

    public bool AreDyesOpen(GearSlot slot) => Menu == Menu.Dyes && DyeSlot == slot;

    /// <summary>Switches between the open slot's dyes.</summary>
    public void OpenDye(int channel)
    {
        DyeChannel = channel;
        Version++;
    }

    /// <summary>Dyes the open slot. 0 for no colour. The colours stay open, to try another.</summary>
    public void SetDye(byte dye)
    {
        if (Menu == Menu.Dyes) Look.Dye(DyeSlot, DyeChannel, dye);
    }

    /// <summary>For when what a menu is about is gone: the dyed piece, one of its dyes, or the grid.</summary>
    public void CloseStaleMenu()
    {
        if (Menu == Menu.Dyes)
        {
            var dyes = DyesOf(DyeSlot);
            if (dyes == 0) CloseMenu();
            else if (DyeChannel >= dyes) OpenDye(0);
        }
        else if (Menu is Menu.Sort or Menu.Filter && !HasGrid)
        {
            CloseMenu();
        }
    }

    /// <summary>Opens the search box, or closes it. Closing it also ends the search.</summary>
    public void ToggleSearch()
    {
        IsSearching = !IsSearching;
        CloseMenu();
        SetSearch(string.Empty);
    }

    public void SetSearch(string search)
    {
        Filter.Search = search;
        Version++;
    }

    public void ToggleOnlyFavorites()
    {
        Filter.OnlyFavorites = !Filter.OnlyFavorites;
        Version++;
    }

    /// <summary>Saved, unlike the other filters: it doesn't leave out anything you could miss.</summary>
    public bool HideDuplicates => config.HideDuplicates;

    public void ToggleDuplicates()
    {
        config.HideDuplicates = !config.HideDuplicates;
        saveConfig();
        Version++;
    }

    public void ToggleFavorite(GearItem item)
    {
        Filter.ToggleFavorite(Slot, item);
        saveConfig();
        Version++;
    }

    /// <summary>Which jobs' gear to show, one bit per row of ClassJob. 0 for all.</summary>
    public void SetJobs(ulong jobs)
    {
        Filter.Jobs = jobs;
        Version++;
    }

    public void ToggleJob(uint job) => SetJobs(Filter.Jobs ^ Bit(job));

    public static ulong Bit(uint job) => 1UL << (int)job;

    /// <summary>Whether you choose the jobs for this slot. Weapons are always the current job's, and facewear is for all.</summary>
    public bool HasJobs => !Slot.IsWeapon() && Slot != GearSlot.Facewear;

    /// <summary>What the filter leaves in the grid, in words. Null when it's everything.</summary>
    public string? FilterText
    {
        get
        {
            var chosen = HasJobs ? Catalog.Jobs.Where(j => (Filter.Jobs & Bit(j.Id)) != 0).ToArray() : [];
            var jobs = chosen.Length switch
            {
                0 => null,
                1 => chosen[0].Name,
                _ => $"{chosen.Length} jobs",
            };
            var favorites = Filter.OnlyFavorites ? "Favorites" : null;
            return jobs != null && favorites != null ? $"{favorites}, {jobs}" : jobs ?? favorites;
        }
    }

    public Dictionary<GearSlot, Piece> PiecesOf(Outfit outfit)
    {
        if (!resolved.TryGetValue(outfit.Id, out var pieces))
            resolved[outfit.Id] = pieces = outfit.Resolve(Catalog);
        return pieces;
    }

    /// <summary>Saves what the character shows now, and lets you type a name for it right away.</summary>
    /// <param name="withAppearance">Not only the gear.</param>
    public void SaveOutfit(bool withAppearance)
    {
        Open(Page.Outfits);
        StartRename(Outfits.Add(Outfits.SuggestName(), Look, withAppearance));
    }

    /// <summary>Saves how the character looks now without the gear, to use by itself or with outfits.</summary>
    public void SaveCharacter()
    {
        Open(Page.Characters);
        var name = Person.IsYou || Person.Name.Length == 0 ? Characters.SuggestName() : Person.Name;
        StartRename(Characters.Add(name, Look.Appearance));
    }

    /// <summary>What an outfit makes the character look like, or null when it's only gear.</summary>
    /// <summary>A character comes with it: a linked one, or the look it was saved with.</summary>
    public bool HasCharacter(Outfit outfit) => outfit.Character == null ? outfit.Appearance != null : LinkedTo(outfit) != null;

    public Appearance? AppearanceOf(Outfit outfit)
    {
        if (outfit.Character is { } id) return Characters.Find(id)?.Appearance;
        return outfit.Appearance is { } traits ? Appearance.FromTraits(traits) : null;
    }

    public void Wear(Outfit outfit)
    {
        Look.Wear(PiecesOf(outfit));
        if (AppearanceOf(outfit) is { } appearance) Wear(appearance);
    }

    public void Wear(CharacterPreset preset) => Wear(preset.Appearance);

    private void Wear(Appearance appearance)
    {
        // A file can hold anything.
        if (Exists(appearance)) Look.Wear(appearance);
    }

    /// <summary>Replaces what is saved with what the character shows now.</summary>
    public void Update(Outfit outfit)
    {
        Outfits.Update(outfit, Look);
        resolved.Remove(outfit.Id);
        Version++;
    }

    public void Update(CharacterPreset preset)
    {
        Characters.Update(preset, Look.Appearance);
        Version++;
    }

    /// <summary>The saved character an outfit is linked to, if it still exists.</summary>
    public CharacterPreset? LinkedTo(Outfit outfit) => outfit.Character is { } id ? Characters.Find(id) : null;

    /// <summary>Which of <see cref="LinksFor"/> it is now. A character whose file is gone counts as none.</summary>
    public Guid? LinkOf(Outfit outfit)
        => outfit.Character is { } id && id != Outfit.NoCharacter && Characters.Find(id) == null ? LinksFor(outfit)[0].Id : outfit.Character;

    /// <summary>What an outfit can be linked to: nothing, what was saved with it, or any saved character.</summary>
    public List<LinkChoice> LinksFor(Outfit outfit)
    {
        // Without an appearance of its own, not being linked already means only the gear.
        var choices = new List<LinkChoice> { new(outfit.Appearance == null ? null : Outfit.NoCharacter, "Only the gear") };
        if (outfit.Appearance != null) choices.Add(new LinkChoice(null, "Gear and Character"));
        choices.AddRange(Characters.All.Select(c => new LinkChoice(c.Id, c.Name)));
        return choices;
    }

    /// <summary>A click on an outfit's character button.</summary>
    /// <param name="y">How far down the list it is.</param>
    public void ToggleLink(Outfit outfit, float y)
    {
        FinishRename();
        Deleting = null;
        Menu = Menu == Menu.Link && Linking == outfit ? Menu.None : Menu.Link;
        Linking = outfit;
        LinkingY = y;
        Version++;
    }

    public void Link(Guid? character)
    {
        if (Menu == Menu.Link && Linking is { } outfit) Outfits.Link(outfit, character);
        CloseMenu();
    }

    /// <summary>How many outfits are linked to a character.</summary>
    public int UsesOf(CharacterPreset preset) => Outfits.All.Count(o => o.Character == preset.Id);

    public void StartRename(SavedItem item)
    {
        FinishRename();
        Deleting = null;
        Renaming = item;
        NewName = item.Name;
        Version++;
    }

    public void TypeName(string name)
    {
        NewName = name;
        Version++;
    }

    /// <summary>Keeps the typed name. An empty one leaves the old.</summary>
    public void FinishRename()
    {
        if (Renaming is not { } item) return;

        Renaming = null;
        var name = NewName.Trim();
        if (name.Length > 0 && name != item.Name)
        {
            if (item is Outfit outfit) Outfits.Rename(outfit, name);
            else if (item is CharacterPreset preset) Characters.Rename(preset, name);
        }

        Version++;
    }

    public void CancelRename()
    {
        Renaming = null;
        Version++;
    }

    public void AskDelete(SavedItem? item)
    {
        FinishRename();
        Deleting = item;
        Version++;
    }

    public void Delete(Outfit outfit)
    {
        if (Renaming == outfit) Renaming = null;
        Deleting = null;
        Outfits.Delete(outfit);
        resolved.Remove(outfit.Id);
        Version++;
    }

    /// <summary>Deletes a character. The outfits that were linked to it are as they were before that.</summary>
    public void Delete(CharacterPreset preset)
    {
        if (Renaming == preset) Renaming = null;
        Deleting = null;
        Characters.Delete(preset);
        foreach (var outfit in Outfits.All)
            if (outfit.Character == preset.Id) Outfits.Link(outfit, null);
        Version++;
    }
}
