using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Game;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Networking.Http;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using Lumina.Excel.Sheets;

namespace MirageAtelier.Sources;

/// <summary>Answers the item popup, and opens the game's windows for it.</summary>
public sealed class ItemGuide : IItemGuide, IDisposable
{
    private readonly IDataManager data;
    private readonly ISeStringEvaluator names;
    private readonly IPlayerState player;
    private readonly IGameGui gui;
    private readonly IFramework framework;
    private readonly IPluginLog log;
    private readonly HappyEyeballsCallback connecting = new();
    private readonly MarketPrices prices;

    private volatile SourceBook? book;

    // For the log.
    private const int FillsPerLine = 50;
    private int fills;
    private TimeSpan filling;
    private TimeSpan slowest;

    // What was asked before, as long as nothing new is known.
    private readonly Dictionary<uint, IReadOnlyList<Source>> asked = [];
    private int askedVersion;

    /// <param name="version">The plugin's own, so Universalis knows who's asking.</param>
    public ItemGuide(IDataManager data, ISeStringEvaluator names, IPlayerState player, IGameGui gui, IFramework framework, IPluginLog log, string version)
    {
        this.data = data;
        this.names = names;
        this.player = player;
        this.gui = gui;
        this.framework = framework;
        this.log = log;
        var handler = new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
            ConnectCallback = connecting.ConnectCallback,
        };
        prices = new MarketPrices(handler, version, ex => log.Warning(ex, "Universalis doesn't answer"));
    }

    /// <summary>Reads the game's files, next to the game and only when nothing else needs the processor.</summary>
    public async Task LoadAsync(CancellationToken stop)
    {
        try
        {
            var currencies = await framework.RunOnFrameworkThread(Currencies).ConfigureAwait(false);
            await Task.Factory.StartNew(() => Read(currencies, stop), stop, TaskCreationOptions.LongRunning, TaskScheduler.Default).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // The plugin is closing.
        }
        catch (Exception ex)
        {
            log.Error(ex, "Could not read where the items are from");
        }
    }

    private void Read(Dictionary<uint, uint> currencies, CancellationToken stop)
    {
        Thread.CurrentThread.Priority = ThreadPriority.Lowest;
        var time = Stopwatch.StartNew();
        var read = new SourceBook(data, npc => names.EvaluateObjStr(ObjectKind.EventNpc, npc, data.Language), () => player.GrandCompany.RowId, currencies);
        book = read;
        log.Debug("Read where the items are from in {Time} ms, with {Count} currencies", time.ElapsedMilliseconds, currencies.Count);

        stop.ThrowIfCancellationRequested();
        time.Restart();
        var fates = read.FindTheRest(stop);
        log.Debug("Found the other shopkeepers and {Fates} of {Count} fates in {Time} ms", fates, read.Haunts.FateCount, time.ElapsedMilliseconds);
    }

    /// <summary>The scrips and the like. The game knows which ones are in use now.</summary>
    private static unsafe Dictionary<uint, uint> Currencies()
    {
        var found = new Dictionary<uint, uint>();
        for (byte number = 1; number < 8; number++)
            if (CurrencyManager.Instance()->GetItemIdBySpecialId(number) is > 0 and var item) found[number] = item;
        return found;
    }

    public int Version => book is { } read ? 1 + read.Version : 0;

    public string LevelText(int level) => data.Language == ClientLanguage.Japanese ? $"Lv{level}～" : $"Lv. {level}";

    public IReadOnlyList<Source>? SourcesOf(uint item)
    {
        if (book is not { } read) return null;
        if (askedVersion != Version)
        {
            askedVersion = Version;
            asked.Clear();
        }

        if (!asked.TryGetValue(item, out var sources)) asked[item] = sources = read.Of(item);
        return sources;
    }

    public void Filled(TimeSpan time)
    {
        filling += time;
        if (time > slowest) slowest = time;
        if (++fills < FillsPerLine) return;
        log.Debug("The popup had {Count} new pieces, {Average:0.0} ms each and {Slowest:0.0} ms at most", fills, filling.TotalMilliseconds / fills, slowest.TotalMilliseconds);
        (fills, filling, slowest) = (0, TimeSpan.Zero, TimeSpan.Zero);
    }

    public Market PriceOf(uint item, bool ask)
    {
        var price = prices.Get(player.CurrentWorld.RowId, item, ask, out var hasFailed);
        if (price == null) return new Market(hasFailed ? MarketState.NoAnswer : MarketState.Waiting);
        return price.Gil == 0 ? new Market(MarketState.NotForSale)
            : new Market(MarketState.ForSale, price.Gil, data.GetExcelSheet<World>().GetRowOrDefault(price.World)?.Name.ExtractText() ?? string.Empty);
    }

    /// <summary>In the next frame, when the game isn't busy with the click any more.</summary>
    public void Open(Link link) => framework.RunOnTick(() => OpenNow(link));

    private unsafe void OpenNow(Link link)
    {
        switch (link)
        {
            case RecipeLink recipe:
                AgentRecipeNote.Instance()->OpenRecipeByRecipeId(recipe.Recipe);
                break;
            case MapLink { Place: var place }:
                gui.OpenMapWithMapLink(place.Territory, place.Map, place.Position);
                break;
            case WholeMapLink whole:
                AgentMap.Instance()->OpenMapByMapId(whole.Map, whole.Territory);
                break;
            case DutyLink duty:
                AgentContentsFinder.Instance()->OpenRegularDuty(duty.Duty);
                break;
            case AchievementLink achievement:
                AgentAchievement.Instance()->OpenById(achievement.Achievement);
                break;
            case GatheringLink gathering:
                AgentGatheringNote.Instance()->OpenGatherableByItemId((ushort)gathering.Item);
                break;
            case FishLink fish:
                AgentFishGuide.Instance()->OpenForItemId(fish.Item, fish.IsSpearfishing);
                break;
            case MenuLink menu:
                UIModule.Instance()->ExecuteMainCommand(menu.Command);
                break;
        }
    }

    public void Dispose()
    {
        prices.Dispose();
        connecting.Dispose();
    }
}
