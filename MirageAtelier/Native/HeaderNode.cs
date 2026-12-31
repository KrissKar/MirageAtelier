using System.Collections.Generic;
using System.Numerics;
using KamiToolKit.UI.Nodes;
using KamiToolKit.UI.Nodes.Components;
using MirageAtelier.Gear;

namespace MirageAtelier.Native;

/// <summary>
/// The row under the title. On the left the three tabs, the mirage plate's three round toggles, the list of
/// characters and the search, whose box opens in the middle. On the right sort, filter, Revert to Game and Save.
/// About the character there are other buttons in place of those for the gear.
/// </summary>
public sealed class HeaderNode : SlicedNode, IPart
{
    private const float TabX = 18f;
    private const float TogglesX = TabX + PlateTabNode.Pitch * 3f + 15f;
    private const float RoundSize = PlateToggleNode.ButtonSize;
    private const float RoundY = Layout.HeaderY + 2f;

    private const float PeopleX = TogglesX + RoundSize * 3f;
    private const float BodyPeopleX = TogglesX + BodyToolsNode.ToolsWidth;
    private const float SearchX = PeopleX + RoundSize;
    private const float SaveX = Layout.Right - PlateButtonNode.ArtWidth;
    private const float RevertX = SaveX - 6f - RoundSize;
    private const float FilterX = RevertX - RoundSize;
    private const float SortX = FilterX - RoundSize;

    /// <summary>Where the race menu starts on the left.</summary>
    public const float RaceStart = TogglesX - PlatePanelNode.Margin;

    /// <summary>Where the menus of these buttons end on the right: just past the button.</summary>
    public const float SortEnd = SortX + RoundSize + PlatePanelNode.Margin;
    public const float FilterEnd = FilterX + RoundSize + PlatePanelNode.Margin;

    private readonly Atelier atelier;
    private readonly PlateTabNode character;
    private readonly PlateTabNode equipment;
    private readonly PlateTabNode outfits;
    private readonly List<(PlateToggleNode Node, Toggle Toggle)> toggles = [];
    private readonly PlateToggleNode revert;
    private readonly PlateToggleNode people;
    private readonly PlateToggleNode search;
    private readonly PlateToggleNode sort;
    private readonly PlateToggleNode filter;
    private readonly TextInputNode searchBox;
    private readonly ResNode gearTools;
    private readonly BodyToolsNode bodyTools;
    private readonly PlateButtonNode save;
    private bool boxOpen;

    public HeaderNode(Atelier atelier)
    {
        this.atelier = atelier;

        // The game's golden person as a shape only: see-through black, like the armour next to it.
        var person = Art.Image(Art.Character, Art.Bust, new Vector2(24f));
        person.MultiplyColor = Vector3.Zero;
        person.Alpha = 0.48f;
        character = new PlateTabNode(person)
        {
            Position = new Vector2(TabX, Layout.HeaderY),
            TextTooltip = "Character",
            OnClick = () => atelier.Open(Page.Character),
        };
        character.AttachNode(this);

        equipment = new PlateTabNode(Art.Image(Art.Character, Art.Armor, new Vector2(32f)))
        {
            Position = new Vector2(TabX + PlateTabNode.Pitch, Layout.HeaderY),
            TextTooltip = "Equipment",
            OnClick = () => atelier.Open(Page.Equipment),
        };
        equipment.AttachNode(this);

        // A glamour prism. The plate's own art only has the black dispeller, which has the same shape:
        // with some light added it's the clear prism.
        var prism = Art.Image(Art.PlateParts, Art.Prism, new Vector2(32f));
        prism.AddColor = new Vector3(0.4f, 0.4f, 0.42f);
        outfits = new PlateTabNode(prism)
        {
            Position = new Vector2(TabX + PlateTabNode.Pitch * 2f, Layout.HeaderY),
            TextTooltip = "Outfits and characters",
            OnClick = () => atelier.Open(atelier.SavedPage),
        };
        outfits.AttachNode(this);

        gearTools = new ResNode();
        gearTools.AttachNode(this);
        bodyTools = new BodyToolsNode(atelier) { Position = new Vector2(TogglesX, RoundY) };
        bodyTools.AttachNode(this);

        // Named as in Glamourer.
        AddToggle(Toggle.Weapon, Art.Weapon, "Weapon Visible");
        AddToggle(Toggle.Hat, Art.Hat, "Hat Visible");
        AddToggle(Toggle.Visor, Art.Visor, "Visor Toggled");

        save = new PlateButtonNode(Art.Plates)
        {
            Position = new Vector2(SaveX, Layout.HeaderY),
            TextTooltip = "Save",
            OnClick = () => atelier.ToggleMenu(Menu.Save),
        };
        save.AttachNode(this);

        revert = new PlateToggleNode(Art.Revert, 28f)
        {
            Position = new Vector2(RevertX, RoundY),
            TextTooltip = "Revert to Game",
            OnClick = () => atelier.Look.RestoreAll(),
        };
        revert.AttachNode(this);

        people = new PlateToggleNode(Art.Target)
        {
            TextTooltip = "Character List",
            OnClick = atelier.ToggleList,
        };
        people.AttachNode(this);

        search = new PlateToggleNode(Art.Search)
        {
            Position = new Vector2(SearchX, RoundY),
            TextTooltip = "Search",
            OnClick = atelier.ToggleSearch,
        };
        search.AttachNode(gearTools);

        filter = new PlateToggleNode(Art.Funnel, 28f, Art.GoldenFunnel)
        {
            Position = new Vector2(FilterX, RoundY),
            TextTooltip = "Filter",
            OnClick = () => atelier.ToggleMenu(Menu.Filter),
        };
        filter.AttachNode(gearTools);

        sort = new PlateToggleNode(Art.Sort, 28f)
        {
            Position = new Vector2(SortX, RoundY),
            TextTooltip = "Sort",
            OnClick = () => atelier.ToggleMenu(Menu.Sort),
        };
        sort.AttachNode(gearTools);

        const float boxX = SearchX + RoundSize + 5f;
        searchBox = new TextInputNode
        {
            Position = new Vector2(boxX, Layout.HeaderY - 1f),
            Size = new Vector2(SortX - 6f - boxX, 28f),
            PlaceholderString = "Search",
            OnInputReceived = text => atelier.SetSearch(text.ExtractText().Trim()),
            OnEscapeEntered = atelier.ToggleSearch,
        };
        // The search outlives the window. Opening the window again shows it, without taking the keyboard.
        searchBox.SetValueSilent(atelier.Filter.Search);
        boxOpen = atelier.IsSearching;
        searchBox.IsVisible = false;
        searchBox.AttachNode(gearTools);
    }

    private void AddToggle(Toggle toggle, Vector2 icon, string tooltip)
    {
        var node = new PlateToggleNode(icon)
        {
            Position = new Vector2(TogglesX + toggles.Count * RoundSize, RoundY),
            TextTooltip = tooltip,
            OnClick = () => atelier.Look.Switch(toggle),
        };
        node.AttachNode(gearTools);
        toggles.Add((node, toggle));
    }

    public void Refresh()
    {
        character.IsOpen = atelier.Page == Page.Character;
        equipment.IsOpen = atelier.Page == Page.Equipment;
        outfits.IsOpen = atelier.IsSavedPage;
        gearTools.IsVisible = !atelier.ShowsBody;
        bodyTools.IsVisible = !gearTools.IsVisible;
        bodyTools.Refresh();
        foreach (var (node, toggle) in toggles) node.IsOn = atelier.Look.IsOn(toggle);
        people.Position = new Vector2(atelier.ShowsBody ? BodyPeopleX : PeopleX, RoundY);
        people.IsOn = atelier.IsListOpen;
        revert.IsEnabled = atelier.Look.HasCharacter;

        // These three are about the grid.
        var hasGrid = atelier.HasGrid;
        search.IsEnabled = hasGrid;
        search.IsOn = atelier.IsSearching;
        sort.IsEnabled = hasGrid;
        sort.IsOn = atelier.Menu == Menu.Sort;
        sort.TextTooltip = $"Sort: {SortMenuNode.NameOf(atelier.Sort)}";
        filter.IsEnabled = hasGrid;
        filter.IsOn = atelier.Menu == Menu.Filter;
        filter.IsGolden = atelier.FilterText != null;
        filter.TextTooltip = atelier.FilterText is { } text ? $"Filter: {text}" : "Filter";

        var showBox = atelier.IsSearching && hasGrid;
        // Going away: give the keyboard back to the game.
        if (searchBox.IsVisible && !showBox) searchBox.ClearFocus();
        searchBox.IsVisible = showBox;
        if (boxOpen == atelier.IsSearching) return;

        boxOpen = atelier.IsSearching;
        searchBox.SetValueSilent(string.Empty);
        // Ready to type.
        if (showBox) searchBox.SetFocus();
    }
}
