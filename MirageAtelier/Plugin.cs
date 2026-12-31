using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Game.Command;
using Dalamud.Interface.Textures;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Component.GUI;
using KamiToolKit;
using MirageAtelier.Body;
using MirageAtelier.Gear;
using MirageAtelier.Glamourer;
using MirageAtelier.Native;
using MirageAtelier.Outfits;
using MirageAtelier.Sources;
using Serilog.Events;

namespace MirageAtelier;

public sealed class Plugin : IAsyncDalamudPlugin
{
    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ICommandManager CommandManager { get; private set; } = null!;
    [PluginService] internal static IDataManager DataManager { get; private set; } = null!;
    [PluginService] internal static IClientState ClientState { get; private set; } = null!;
    [PluginService] internal static ICondition Condition { get; private set; } = null!;
    [PluginService] internal static ITargetManager Targets { get; private set; } = null!;
    [PluginService] internal static IKeyState Keys { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static IGameInteropProvider Interop { get; private set; } = null!;
    [PluginService] internal static ITextureProvider Textures { get; private set; } = null!;
    [PluginService] internal static ISeStringEvaluator Names { get; private set; } = null!;
    [PluginService] internal static IPlayerState Player { get; private set; } = null!;
    [PluginService] internal static IGameGui Gui { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    private const string CommandName = "/mirage";
    private const string ShortCommandName = "/ma";

    private GlamourerIpc? glamourer;
    private Dresser? dresser;
    private Atelier? atelier;
    private AtelierAddon? window;
    private PeopleAddon? people;
    private SettingsAddon? settings;
    private CharacterButton? characterButton;
    private Workshop? workshop;
    private ItemGuide? guide;
    private Task warmup = Task.CompletedTask;
    private Task reading = Task.CompletedTask;
    private readonly CancellationTokenSource unloading = new();
    private long nextGlamourerCheck;
    private bool glamourerOn;

    // For the log: how long the frames take while a window opens or closes.
    private int watchedFrames;
    private double slowestFrame;
    private bool isOpening;

    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        await KamiToolKitLibrary.InitializeAsync(PluginInterface, "Mirage Atelier");
        // The library has something to say about every single button it makes, which adds up.
        Log.MinimumLogLevel = LogEventLevel.Debug;
        warmup = Warmup.Start(Log, unloading.Token, typeof(Plugin).Assembly, typeof(KamiToolKitLibrary).Assembly);

        var config = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        void SaveConfig() => PluginInterface.SavePluginConfig(config);

        // Reading every item takes a moment, and so does drawing the button. All of it happens next to the game.
        var catalog = await Task.Run(() => GameData.Load(DataManager), cancellationToken);
        var bodies = await Task.Run(() => BodyData.Load(DataManager, DataManager.GetFile(BodyData.ColorFile)?.Data,
            icon => Textures.TryGetIconPath(new GameIconLookup(icon), out _)), cancellationToken);
        characterButton = await Task.Run(() => new CharacterButton(DataManager, Textures, Log, ClientState.ClientLanguage, () => Framework.RunOnTick(ToggleWindow)), cancellationToken);
        var saved = PluginInterface.GetPluginConfigDirectory();
        var outfits = new OutfitStore(Path.Combine(saved, "outfits"), (ex, message) => Log.Error(ex, message));
        var characters = new CharacterStore(Path.Combine(saved, "characters"), (ex, message) => Log.Error(ex, message));
        glamourer = new GlamourerIpc(PluginInterface, ClientState, Log);
        dresser = await Framework.RunOnFrameworkThread(() => new Dresser(catalog, glamourer, Framework, ClientState, Targets, Condition, Interop, Log));

        SymbolNode.Textures = Textures;
        atelier = new Atelier(dresser, catalog, bodies, outfits, characters, ChosenParts, config, SaveConfig) { IsShiftDown = () => Keys[VirtualKey.SHIFT] };
        guide = new ItemGuide(DataManager, Names, Player, Gui, Framework, Log, PluginInterface.Manifest.AssemblyVersion.ToString(3));
        workshop = new Workshop(StyleOfGame, Log);
        var parts = new WindowParts(workshop, atelier, guide);
        people = new PeopleAddon(atelier, parts.People)
        {
            InternalName = AtelierAddon.AddonName + "People",
            Title = string.Empty,
            Subtitle = string.Empty,
        };
        window = new AtelierAddon(atelier, parts, people, ShowPeople, config, SaveConfig, Notice)
        {
            InternalName = AtelierAddon.AddonName,
            Title = "MIRAGE ATELIER",
            Subtitle = string.Empty,
        };

        void ShowCharacterButton(bool show)
        {
            config.CharacterButton = show;
            SaveConfig();
            // Not while the game goes through its windows.
            Framework.RunOnTick(() => characterButton.Show(show));
        }

        settings = new SettingsAddon(() => new SettingsNode(atelier, config.CharacterButton, ShowCharacterButton))
        {
            InternalName = AtelierAddon.AddonName + "Settings",
            Title = "MIRAGE ATELIER",
            Subtitle = "Settings",
        };

        if (config.CharacterButton) await Framework.RunOnFrameworkThread(() => characterButton.Show(true));

        CommandManager.AddHandler(CommandName, new CommandInfo((_, _) => ToggleWindow())
        {
            HelpMessage = "Open or close Mirage Atelier.",
        });
        CommandManager.AddHandler(ShortCommandName, new CommandInfo((_, _) => ToggleWindow())
        {
            HelpMessage = $"Short for {CommandName}.",
            DisplayOrder = 1,
        });
        PluginInterface.UiBuilder.OpenMainUi += ToggleWindow;
        PluginInterface.UiBuilder.OpenConfigUi += ToggleSettings;
        Framework.Update += OnUpdate;
        reading = guide.LoadAsync(unloading.Token);
    }

    public async ValueTask DisposeAsync()
    {
        Framework.Update -= OnUpdate;
        await unloading.CancelAsync();
        await warmup;
        await reading;
        PluginInterface.UiBuilder.OpenMainUi -= ToggleWindow;
        PluginInterface.UiBuilder.OpenConfigUi -= ToggleSettings;
        if (characterButton != null) await characterButton.DisposeAsync();
        if (window != null)
        {
            CommandManager.RemoveHandler(CommandName);
            CommandManager.RemoveHandler(ShortCommandName);
            await window.DisposeAsync();
            if (people != null) await people.DisposeAsync();
        }

        if (settings != null) await settings.DisposeAsync();

        if (workshop != null) await Framework.RunOnFrameworkThread(workshop.Clear);
        await KamiToolKitLibrary.DisposeAsync();

        // Puts the character's own gear and appearance back, which has to happen on the game's thread.
        if (dresser != null)
        {
            await Framework.RunOnFrameworkThread(dresser.GiveBack);
            // The time to do it. When the game is closing there may be no more frames.
            await Task.WhenAny(Framework.DelayTicks(5), Task.Delay(500));
            await Framework.RunOnFrameworkThread(dresser.Dispose);
        }

        guide?.Dispose();
        glamourer?.Dispose();
    }

    private void OnUpdate(IFramework framework)
    {
        if (watchedFrames > 0)
        {
            slowestFrame = Math.Max(slowestFrame, framework.UpdateDelta.TotalMilliseconds);
            if (--watchedFrames == 0) Log.Debug("{What} the window, the slowest frame took {Time:0} ms", isOpening ? "Opened" : "Closed", slowestFrame);
            return;
        }

        // Gets the windows ready while you play. Not in a loading screen, where the game has enough to do.
        if (warmup.IsCompleted && atelier is { Look.HasCharacter: true } && !Condition.Any(ConditionFlag.BetweenAreas, ConditionFlag.BetweenAreas51))
            workshop?.Work();
    }

    /// <summary>The theme of the game's windows, and whether their art is the big one.</summary>
    private static unsafe int StyleOfGame()
    {
        var stage = AtkStage.Instance();
        return stage->AtkUIColorHolder->ActiveColorThemeType * 10 + stage->AtkTextureResourceManager->DefaultTextureScale;
    }

    private void ToggleWindow() => Framework.RunOnFrameworkThread(() =>
    {
        // The title screen has no character to dress and no room for a game window.
        if (window == null || (!window.IsOpen && !ClientState.IsLoggedIn)) return;
        (watchedFrames, slowestFrame, isOpening) = (5, 0.0, !window.IsOpen);
        window.Toggle();
    });

    private void ToggleSettings() => Framework.RunOnFrameworkThread(() =>
    {
        // As above.
        if (settings == null || (!settings.IsOpen && !ClientState.IsLoggedIn)) return;
        settings.Toggle();
    });

    /// <summary>In the next frame: a window can't be made while the game goes through the ones it has.</summary>
    private void ShowPeople(bool show) => Framework.RunOnTick(() =>
    {
        if (show) people?.Open();
        else people?.Close();
    });

    /// <summary>As in Glamourer: Ctrl for only the gear, Shift for only the appearance.</summary>
    private static Parts ChosenParts() => (Keys[VirtualKey.CONTROL], Keys[VirtualKey.SHIFT]) switch
    {
        (true, false) => Parts.Gear,
        (false, true) => Parts.Appearance,
        _ => Parts.Both,
    };

    /// <summary>A short message for the window's title bar, or null when all is well.</summary>
    private string? Notice()
    {
        if (dresser is { Failed: true }) return "Stopped after an error. See /xllog.";

        if (atelier?.Message is { } message) return message;
        if (dresser is not { IsLinked: false }) return dresser?.Problem;

        // Only when Glamourer is on but doesn't answer. Looked up once a second, not every frame.
        if (Environment.TickCount64 >= nextGlamourerCheck)
        {
            nextGlamourerCheck = Environment.TickCount64 + 1000;
            glamourerOn = PluginInterface.InstalledPlugins.Any(p => p is { InternalName: "Glamourer", IsLoaded: true });
        }

        return glamourerOn ? "Glamourer doesn't answer. Up to date?" : null;
    }
}
