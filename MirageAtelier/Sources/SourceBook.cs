using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using Dalamud.Game.Text;
using Dalamud.Plugin.Services;
using Lumina.Excel;
using Lumina.Excel.Sheets;

namespace MirageAtelier.Sources;

/// <summary>
/// Knows where every item comes from: recipes, shops, quests and achievements from the game's own sheets, and
/// what drops where from the <see cref="Lists"/>. Reading it all takes a moment: run it in the background.
/// </summary>
public sealed class SourceBook
{
    private const uint Gil = 1;

    // The seals of the first grand company. The other two come after it.
    private const uint FirstSeal = 20;

    // Icons of the ClassJob rows in a frame. The crafters start with the carpenter.
    private const uint JobIcons = 62100;
    private const uint FirstCrafter = 8;

    // Rows of ContentType, and the ones that the duty finder has.
    private const uint DeepDungeon = 21;
    private const uint VariantDungeon = 30;
    private static readonly HashSet<uint> InDutyFinder = [2, 3, 4, 5, 6, 28, 37];

    private const uint FateIcon = 61809;
    private const uint HuntIcon = 61819;
    private const uint QuestIcon = 61411;
    private const uint StoreIcon = 60412;
    private const uint UnknownIcon = 66313;

    // Rows of ItemUICategory.
    private const uint Crystals = 59;

    /// <summary>A row of MainCommand: the finder that the variant dungeons have for themselves.</summary>
    private const uint VariantFinder = 94;

    /// <summary>
    /// Who lets people into the deep dungeons, by the name of the dungeon: rows of PlaceName and ENpcBase. The
    /// duty finder doesn't have them.
    /// </summary>
    private static readonly Dictionary<uint, uint> Doorkeepers = new() { [1793] = 1017323, [2775] = 1025846 };

    private readonly IDataManager data;
    private readonly Func<uint, string> nameOfNpc;
    private readonly Func<uint> company;

    private readonly ExcelSheet<Item> items;
    private readonly ExcelSheet<Recipe> recipes;
    private readonly ExcelSheet<Quest> quests;
    private readonly ExcelSheet<ContentFinderCondition> duties;

    private readonly Dictionary<uint, List<uint>> recipesOf = [];
    private readonly Dictionary<uint, List<Offer>> offersOf = [];
    private readonly Dictionary<uint, List<uint>> questsOf = [];
    private readonly Dictionary<uint, List<uint>> achievementsOf = [];
    private readonly Dictionary<uint, List<uint>> dutiesOf = [];
    private readonly Dictionary<uint, List<uint>> containersOf = [];
    private readonly Dictionary<uint, List<uint>> reducedFrom = [];
    private readonly Dictionary<uint, List<uint>> fatesOf = [];
    private readonly Dictionary<uint, List<uint>> monstersOf = [];
    private readonly Dictionary<uint, List<uint>> fieldsOf = [];
    private readonly Dictionary<uint, List<(uint Quest, uint Before)>> relicsOf = [];
    private readonly HashSet<uint> inStore = [];
    private readonly HashSet<uint> gathered = [];
    private readonly HashSet<uint> fished = [];
    private readonly HashSet<uint> speared = [];
    private readonly HashSet<uint> gone = [];

    /// <summary>What a shop wants for something.</summary>
    /// <param name="IsAgain">It's only for those who have earned it before, and lost it.</param>
    private sealed record Offer(uint Shop, bool IsSeasonal, (uint Item, uint Count)[] Costs, bool IsAgain = false);

    public Vendors Vendors { get; }

    public Haunts Haunts { get; }

    /// <summary>Goes up when more places are known.</summary>
    public int Version { get; private set; }

    /// <param name="nameOfNpc">The name of someone (a row of ENpcResident) as the game writes it.</param>
    /// <param name="company">The player's grand company, a row of GrandCompany.</param>
    /// <param name="currencies">The items behind the numbers that some shops have for scrips and the like.</param>
    public SourceBook(IDataManager data, Func<uint, string> nameOfNpc, Func<uint> company, IReadOnlyDictionary<uint, uint> currencies)
    {
        this.data = data;
        this.nameOfNpc = nameOfNpc;
        this.company = company;
        items = data.GetExcelSheet<Item>();
        recipes = data.GetExcelSheet<Recipe>();
        quests = data.GetExcelSheet<Quest>();
        duties = data.GetExcelSheet<ContentFinderCondition>();
        Vendors = new Vendors(data, Doorkeepers.Values);

        foreach (var recipe in recipes) Add(recipesOf, recipe.ItemResult.RowId, recipe.RowId);
        ReadShops(currencies);
        ReadRewards();
        ReadGathering();
        ReadLists();
        Haunts = new Haunts(data, [.. monstersOf.Values.SelectMany(names => names)], fatesOf.Values.SelectMany(fates => fates), Vendors);
    }

    /// <summary>Finds the shopkeepers and fates that take a little longer. Returns how many fates it found.</summary>
    public int FindTheRest(CancellationToken stop)
    {
        var placed = EventFile.ReadAll(data, stop).ToLookup(found => found.Kind, found => (found.Number, found.Place));
        Vendors.Learn(placed[EventFile.Npc]);
        var fates = Haunts.Learn(placed[EventFile.Fate]);
        Version++;
        return fates;
    }

    // ---------------------------------------------------------------------------------------- reading it all

    private static void Add<T>(Dictionary<uint, List<T>> to, uint item, T what)
    {
        if (item == 0) return;
        if (!to.TryGetValue(item, out var list)) to[item] = list = [];
        if (!list.Contains(what)) list.Add(what);
    }

    private void ReadShops(IReadOnlyDictionary<uint, uint> currencies)
    {
        // The tomestones that are in use have a number of their own.
        var tomestones = data.GetExcelSheet<TomestonesItem>().Where(t => t.Tomestones.RowId != 0).ToDictionary(t => t.Tomestones.RowId, t => t.Item.RowId);

        uint Currency(byte kind, uint number) => kind switch
        {
            2 or 4 when tomestones.TryGetValue(number, out var tomestone) => tomestone,
            _ => currencies.GetValueOrDefault(number),
        };

        foreach (var shop in data.GetExcelSheet<SpecialShop>())
        {
            foreach (var entry in shop.Item)
            {
                var costs = new List<(uint, uint)>();
                foreach (var cost in entry.ItemCosts)
                {
                    // The low numbers aren't items, except where the shop says so.
                    var item = cost.ItemCost.RowId;
                    if (item is > 0 and < 8 && shop.UseCurrencyType is (2 or 4 or 16)) item = Currency(shop.UseCurrencyType, item);
                    if (item != 0 && cost.CurrencyCost > 0) costs.Add((item, cost.CurrencyCost));
                }

                if (costs.Count == 0) continue;
                var offer = new Offer(shop.RowId, shop.RequiredFestival.RowId != 0, [.. costs]);
                foreach (var received in entry.ReceiveItems) Add(offersOf, received.Item.RowId, offer);
            }
        }

        var gilShops = data.GetExcelSheet<GilShop>();
        foreach (var shop in data.GetSubrowExcelSheet<GilShopItem>())
        {
            var isSeasonal = gilShops.GetRowOrDefault(shop.RowId)?.FestivalId is > 0;
            foreach (var entry in shop)
            {
                if (entry.Item.ValueNullable is not { RowId: > 0 } item) continue;
                var isAgain = entry.AchievementRequired.RowId != 0 || entry.QuestRequired.Any(quest => quest.RowId != 0);
                Add(offersOf, item.RowId, new Offer(shop.RowId, isSeasonal, [(Gil, item.PriceMid)], isAgain));
            }
        }

        var shopOfCompany = data.GetExcelSheet<GCShop>().Where(s => s.GrandCompany.RowId != 0).ToDictionary(s => s.GrandCompany.RowId, s => s.RowId);
        var categories = data.GetExcelSheet<GCScripShopCategory>();
        foreach (var category in data.GetSubrowExcelSheet<GCScripShopItem>())
        {
            if (categories.GetRowOrDefault(category.RowId)?.GrandCompany.RowId is not (> 0 and { } gc)) continue;
            foreach (var entry in category)
                Add(offersOf, entry.Item.RowId, new Offer(shopOfCompany.GetValueOrDefault(gc), false, [(FirstSeal + gc - 1, entry.CostGCSeals)]));
        }
    }

    private void ReadRewards()
    {
        foreach (var quest in quests)
        {
            foreach (var reward in quest.Reward)
                if (reward.Is<Item>()) Add(questsOf, reward.RowId, quest.RowId);
            foreach (var reward in quest.OptionalItemReward) Add(questsOf, reward.RowId, quest.RowId);
        }

        foreach (var achievement in data.GetExcelSheet<Achievement>()) Add(achievementsOf, achievement.Item.RowId, achievement.RowId);
    }

    private void ReadGathering()
    {
        foreach (var row in data.GetExcelSheet<GatheringItem>())
            if (row.Item.Is<Item>()) gathered.Add(row.Item.RowId);
        foreach (var row in data.GetExcelSheet<FishParameter>())
            if (row.Item.Is<Item>()) fished.Add(row.Item.RowId);
        foreach (var row in data.GetExcelSheet<SpearfishingItem>()) speared.Add(row.Item.RowId);
    }

    private void ReadLists()
    {
        static uint Number(string text) => uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 0;

        foreach (var line in Lists.Read("DungeonBossChest")) Add(dutiesOf, Number(line[1]), Number(line[2]));
        foreach (var line in Lists.Read("DungeonBossDrop")) Add(dutiesOf, Number(line[3]), Number(line[1]));
        foreach (var line in Lists.Read("DungeonDrop")) Add(dutiesOf, Number(line[1]), Number(line[2]));
        var chests = Lists.Read("DungeonChest").ToDictionary(line => line[0], line => Number(line[2]));
        foreach (var line in Lists.Read("DungeonChestItem"))
            if (chests.TryGetValue(line[2], out var duty)) Add(dutiesOf, Number(line[1]), duty);

        // The first kind is what's left of something after desynthesis, the second after aetherial reduction.
        foreach (var line in Lists.Read("ItemSupplement"))
            if (line[2] != "1") Add(line[2] == "2" ? reducedFrom : containersOf, Number(line[0]), Number(line[1]));

        foreach (var line in Lists.Read("FateItem")) Add(fatesOf, Number(line[0]), Number(line[1]));
        foreach (var line in Lists.Read("MobDrop")) Add(monstersOf, Number(line[0]), Number(line[1]));
        foreach (var line in Lists.Read("FieldOpCoffer")) Add(fieldsOf, Number(line[0]), FieldOf(line[1]));
        foreach (var line in Lists.Read("StoreItem")) inStore.Add(Number(line[0]));
        foreach (var line in Lists.Read("UnobtainableItem")) gone.Add(Number(line[0]));

        // A relic's quest, or the stage before it.
        var weapons = Lists.Read("RelicWeapon").ToArray();
        var weaponOf = weapons.ToDictionary(line => line[0], line => Number(line[1]));
        foreach (var line in weapons)
        {
            var step = (Number(line[7]), weaponOf.GetValueOrDefault(line[8]));
            Add(relicsOf, Number(line[1]), step);
            Add(relicsOf, Number(line[2]), step);
        }

        var tools = Lists.Read("RelicTool").ToArray();
        var toolOf = tools.ToDictionary(line => line[0], line => Number(line[1]));
        foreach (var line in tools) Add(relicsOf, Number(line[1]), (Number(line[6]), toolOf.GetValueOrDefault(line[7])));
    }

    /// <summary>The territory of one of the places with a whole map to explore.</summary>
    private static uint FieldOf(string name) => name switch
    {
        "Pagos" => 763,
        "Pyros" => 795,
        "Hydatos" => 827,
        _ when name.StartsWith("OccultNorthHorn", StringComparison.Ordinal) => 1346,
        _ => 1252,
    };

    // ---------------------------------------------------------------------------------------- asking about one

    /// <summary>The ways to get an item, the best first. There is always at least one row.</summary>
    /// <param name="item">A row of the Item sheet.</param>
    public IReadOnlyList<Source> Of(uint item)
    {
        var found = new List<Source>();
        foreach (var recipe in recipesOf.GetValueOrDefault(item, [])) found.Add(Craft(recipes.GetRow(recipe)));
        var offers = Offers(item, withNeeds: true).ToLookup(offer => offer.IsAgain, offer => offer.Source);
        found.AddRange(offers[false]);
        foreach (var quest in questsOf.GetValueOrDefault(item, []).Take(2)) found.Add(Reward(quests.GetRow(quest)));
        foreach (var achievement in achievementsOf.GetValueOrDefault(item, []).Take(2))
        {
            var row = data.GetExcelSheet<Achievement>().GetRow(achievement);
            found.Add(new Source(row.Icon, row.Name.ExtractText()) { Link = new AchievementLink(achievement) });
        }

        found.AddRange(Duties(item));
        foreach (var container in containersOf.GetValueOrDefault(item, []).Take(3))
            found.Add(new Source(IconOf(container), NameOf(container)) { Needs = Origin(container).Sources });
        found.AddRange(InTheField(item));
        foreach (var (quest, before) in relicsOf.GetValueOrDefault(item, []).Take(1))
        {
            Source[] needs = before == 0 ? [] : [new Source(IconOf(before), NameOf(before))];
            if (quest != 0 && !questsOf.GetValueOrDefault(item, []).Contains(quest) && quests.GetRowOrDefault(quest) is { } row)
                found.Add(Reward(row) with { Needs = needs });
            else if (found.Count == 0) found.AddRange(needs);
        }

        found.AddRange(offers[true]);
        if (inStore.Contains(item)) found.Add(new Source(StoreIcon, "Online store"));
        if (found.Count == 0) found.Add(new Source(UnknownIcon, gone.Contains(item) ? "Not available any more" : "No known source"));
        return found;
    }

    /// <summary>
    /// Where something comes from that's only needed for something else: what a click on it opens, or else a
    /// few rows of their own.
    /// </summary>
    private (Link? Link, IReadOnlyList<Source> Sources) Origin(uint item)
    {
        const int most = 4;
        if (recipesOf.TryGetValue(item, out var known)) return (new RecipeLink(known[0]), []);
        if (gathered.Contains(item)) return (new GatheringLink(item), []);
        if (fished.Contains(item) || speared.Contains(item)) return (new FishLink(item, speared.Contains(item)), []);

        var shops = offersOf.GetValueOrDefault(item, []).Where(offer => offer.Costs is [(Gil, _)] && !offer.IsSeasonal).Select(offer => offer.Shop);
        if (Vendors.Find(shops) is { Place: { } place }) return (new MapLink(place), []);

        var found = Duties(item).ToList();
        if (found.Count == 0) found.AddRange(Offers(item, withNeeds: false).Take(2).Select(offer => offer.Source));
        if (found.Count == 0) found.AddRange(containersOf.GetValueOrDefault(item, []).Take(2).Select(from => new Source(IconOf(from), NameOf(from))));
        if (found.Count == 0) found.AddRange(InTheField(item).Take(2));
        if (found.Count == 0) found.AddRange(reducedFrom.GetValueOrDefault(item, []).Take(2).Select(from => new Source(IconOf(from), NameOf(from)) { Link = Origin(from).Link }));
        return (null, found.Count > most ? found[..most] : found);
    }

    /// <summary>Something that's needed, and how many.</summary>
    private Source Need(uint item, uint count)
    {
        var (link, sources) = Origin(item);
        return new Source(IconOf(item), $"{NameOf(item)} x{Amount(count)}") { Link = link, Needs = sources };
    }

    private Source Craft(Recipe recipe)
    {
        var crafter = FirstCrafter + recipe.CraftType.RowId;
        var level = recipe.RecipeLevelTable.Value;
        var needs = new List<Source>();
        for (var i = 0; i < recipe.Ingredient.Count; i++)
        {
            // Everyone has crystals.
            if (recipe.Ingredient[i].ValueNullable is not { RowId: > 0 } item || recipe.AmountIngredient[i] == 0 || item.ItemUICategory.RowId == Crystals) continue;
            needs.Add(Need(item.RowId, recipe.AmountIngredient[i]));
        }

        var name = Capital(data.GetExcelSheet<ClassJob>().GetRow(crafter).Name.ExtractText());
        return new Source(JobIcons + crafter, $"{name} Lv{level.ClassJobLevel}{new string('★', level.Stars)}")
        {
            Link = new RecipeLink(recipe.RowId),
            Needs = needs,
        };
    }

    /// <summary>What the shops want for it, each price once.</summary>
    private List<(Source Source, bool IsAgain)> Offers(uint item, bool withNeeds)
    {
        var offers = offersOf.GetValueOrDefault(item, []);
        // Every grand company has its own, so only the player's.
        var seal = FirstSeal + company() - 1;
        if (offers.Exists(offer => offer.Costs[0].Item == seal))
            offers = offers.FindAll(offer => offer.Costs[0].Item == seal || offer.Costs[0].Item is < FirstSeal or > FirstSeal + 2);

        var found = new List<(Source Source, bool IsAgain, int Order)>();
        foreach (var same in offers.GroupBy(offer => string.Join(' ', offer.Costs)))
        {
            var seller = Vendors.Find(same.Select(offer => offer.Shop));
            var isSeasonal = same.All(offer => offer.IsSeasonal);
            var order = isSeasonal ? 2 : seller == null ? 3 : seller.Value.Place == null ? 1 : 0;
            found.Add((Offered(same.First(), isSeasonal, seller, withNeeds), same.All(offer => offer.IsAgain), order));
        }

        // Old shops are still in the game's files after the one who had them is gone.
        var hasBetter = found.Exists(f => f.Order < 3) || recipesOf.ContainsKey(item) || dutiesOf.ContainsKey(item) || questsOf.ContainsKey(item);
        if (hasBetter) found.RemoveAll(f => f.Order == 3);
        return [.. found.OrderBy(f => f.Order).Select(f => (f.Source, f.IsAgain))];
    }

    private Source Offered(Offer offer, bool isSeasonal, (uint Npc, Place? Place, int Others)? seller, bool withNeeds)
    {
        var costs = offer.Costs;
        var needs = new List<Source>();
        if (withNeeds)
        {
            // Where the currencies are from is no secret, and for only one thing the row itself says what it is.
            foreach (var (item, count) in costs)
                if (!IsCurrency(item)) needs.Add(Need(item, count));
            if (costs.Length == 1 && needs.Count == 1) needs = [.. needs[0].Needs];
            else needs.RemoveAll(need => need.Link == null && need.Needs.Count == 0);
        }

        string? detail = null;
        MapLink? link = null;
        if (isSeasonal)
        {
            detail = "Seasonal event";
        }
        else if (seller is { } who)
        {
            detail = Whereabouts(who);
            if (who.Place is { } place) link = new MapLink(place);
        }

        var price = string.Join(" + ", Array.ConvertAll(costs, Price));
        return new Source(IconOf(costs[0].Item), price) { Detail = detail, Link = link, Needs = needs };
    }

    private string Price((uint Item, uint Count) cost)
        => cost.Item == Gil ? $"{Amount(cost.Count)}{SeIconChar.Gil.ToIconString()}" : $"{NameOf(cost.Item)} x{Amount(cost.Count)}";

    /// <summary>They all have their icons in one place.</summary>
    private bool IsCurrency(uint item) => IconOf(item) / 1000 == 65;

    private string Whereabouts((uint Npc, Place? Place, int Others) who)
    {
        var name = Capital(nameOfNpc(who.Npc));
        if (who.Place is not { } place) return name;
        return $"{name}, {PlaceName(place.Territory)}{More(who.Others)}";
    }

    private Source Reward(Quest quest)
    {
        var genre = quest.JournalGenre.ValueNullable?.Icon ?? 0;
        var isSeasonal = quest.Festival.RowId != 0;
        var level = quest.IssuerLocation.ValueNullable;
        var place = level is { } at && at.Map.RowId != 0 ? new Place(at.Territory.RowId, at.Map.RowId, new System.Numerics.Vector3(at.X, at.Y, at.Z)) : (Place?)null;
        return new Source(genre > 0 ? (uint)genre : QuestIcon, Plain(quest.Name.ExtractText()))
        {
            Detail = isSeasonal ? "Seasonal event" : place is { } there ? $"{Capital(nameOfNpc(quest.IssuerStart.RowId))}, {PlaceName(there.Territory)}" : null,
            Link = !isSeasonal && place is { } where ? new MapLink(where) : null,
        };
    }

    private IEnumerable<Source> Duties(uint item)
    {
        var dungeons = new HashSet<uint>();
        foreach (var id in dutiesOf.GetValueOrDefault(item, []))
        {
            if (duties.GetRowOrDefault(id) is not { } duty) continue;
            var kind = duty.ContentType;
            var icon = kind.ValueNullable?.Icon ?? FateIcon;
            if (kind.RowId == DeepDungeon)
            {
                // Every ten floors of these are a duty of their own.
                var name = duty.TerritoryType.Value.PlaceName;
                if (!dungeons.Add(name.RowId)) continue;
                var dungeon = new Source(icon, Capital(name.Value.Name.ExtractText()));
                if (Doorkeepers.TryGetValue(name.RowId, out var npc) && Vendors.PlaceOf(npc) is { } door)
                    dungeon = dungeon with { Detail = Whereabouts((npc, door, 0)), Link = new MapLink(door) };
                yield return dungeon;
                continue;
            }

            yield return new Source(icon, Capital(duty.Name.ExtractText()))
            {
                Link = InDutyFinder.Contains(kind.RowId) ? new DutyLink(id) : kind.RowId == VariantDungeon ? new MenuLink(VariantFinder) : null,
            };
        }
    }

    /// <summary>From fates, monsters and the coffers of the places with a whole map to explore.</summary>
    private IEnumerable<Source> InTheField(uint item)
    {
        foreach (var id in fieldsOf.GetValueOrDefault(item, []).Take(2))
        {
            var territory = data.GetExcelSheet<TerritoryType>().GetRowOrDefault(id);
            var icon = territory?.ContentFinderCondition.ValueNullable?.ContentType.ValueNullable?.Icon ?? FateIcon;
            yield return new Source(icon, PlaceName(id)) { Link = territory is { Map.RowId: > 0 and var map } ? new WholeMapLink(id, map) : null };
        }

        foreach (var id in fatesOf.GetValueOrDefault(item, []).Take(2))
            if (data.GetExcelSheet<Fate>().GetRowOrDefault(id) is { } fate)
                yield return Around(new Source(FateIcon, fate.Name.ExtractText()), Haunts.OfFate(id));

        foreach (var id in monstersOf.GetValueOrDefault(item, []).Take(2))
            if (data.GetExcelSheet<BNpcName>().GetRowOrDefault(id) is { } monster)
                yield return Around(new Source(HuntIcon, Capital(monster.Singular.ExtractText())), Haunts.OfMonster(id)?.Place, Haunts.OfMonster(id)?.Others ?? 0);
    }

    /// <summary>With the place it's at: on the map, or in the duty finder when it's inside a duty.</summary>
    private Source Around(Source source, Place? place, int others = 0)
    {
        if (place is not { } there) return source;
        var duty = data.GetExcelSheet<TerritoryType>().GetRow(there.Territory).ContentFinderCondition.ValueNullable;
        return source with
        {
            Detail = PlaceName(there.Territory) + More(others),
            Link = duty is { } inside && InDutyFinder.Contains(inside.ContentType.RowId) ? new DutyLink(inside.RowId) : new MapLink(there),
        };
    }

    /// <summary>In how many other territories something is.</summary>
    private static string More(int others) => others > 0 ? $" (+{others})" : string.Empty;

    // ---------------------------------------------------------------------------------------- names

    private uint IconOf(uint item) => items.GetRowOrDefault(item)?.Icon ?? 0;

    private string NameOf(uint item) => items.GetRowOrDefault(item)?.Name.ExtractText() ?? string.Empty;

    private string PlaceName(uint territory) => data.GetExcelSheet<TerritoryType>().GetRowOrDefault(territory)?.PlaceName.ValueNullable?.Name.ExtractText() ?? string.Empty;

    private static string Amount(uint count) => count.ToString("N0", CultureInfo.InvariantCulture);

    /// <summary>Some names are written as they'd be in the middle of a sentence.</summary>
    private static string Capital(string name) => name.Length == 0 ? name : char.ToUpperInvariant(name[0]) + name[1..];

    /// <summary>Without the symbols that only the journal's font has.</summary>
    private static string Plain(string name) => new string([.. name.Where(c => c is < '\uE000' or > '\uF8FF')]).Trim();
}
