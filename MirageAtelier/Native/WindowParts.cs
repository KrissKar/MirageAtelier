using MirageAtelier.Sources;

namespace MirageAtelier.Native;

/// <summary>Everything that both windows are made of, in the order it's made in: what's needed first comes first.</summary>
public sealed class WindowParts(Workshop workshop, Atelier atelier, IItemGuide guide)
{
    public Shelf Header { get; } = workshop.Add(() => new HeaderNode(atelier));
    public Shelf Slots { get; } = workshop.Add(() => new SlotColumnNode(atelier));
    public Shelf Equipment { get; } = workshop.Add(() => new EquipmentPage(atelier));
    public Shelf BodySlots { get; } = workshop.Add(() => new BodySlotsNode(atelier));
    public Shelf Character { get; } = workshop.Add(() => new CharacterPage(atelier));
    public Shelf Outfits { get; } = workshop.Add(() => new OutfitsPage(atelier));
    public Shelf Characters { get; } = workshop.Add(() => new CharactersPage(atelier));
    public Shelf People { get; } = workshop.Add(() => new PeopleNode(atelier));
    public Shelf Item { get; } = workshop.Add(() => new ItemPopupNode(atelier, guide));
    public Shelf Dyes { get; } = workshop.Add(() => new DyePopupNode(atelier));
    public Shelf Filter { get; } = workshop.Add(() => new FilterMenuNode(atelier));
    public Shelf Sort { get; } = workshop.Add(() => new SortMenuNode(atelier));
    public Shelf Save { get; } = workshop.Add(() => new SaveMenuNode(atelier));
    public Shelf Race { get; } = workshop.Add(() => new RaceMenuNode(atelier));
    public Shelf Link { get; } = workshop.Add(() => new LinkMenuNode(atelier));

    public Shelf For(Page page) => page switch
    {
        Page.Character => Character,
        Page.Outfits => Outfits,
        Page.Characters => Characters,
        _ => Equipment,
    };
}
