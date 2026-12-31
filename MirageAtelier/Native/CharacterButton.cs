using System;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Dalamud.Game;
using Dalamud.Interface.Textures;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Component.GUI;
using KamiToolKit.Core.Enums;
using KamiToolKit.Services.Controllers;
using KamiToolKit.UI.Nodes;
using KamiToolKit.UI.Nodes.Components;
using Lumina.Data.Files;

namespace MirageAtelier.Native;

/// <summary>
/// The button in the game's character window that opens Mirage Atelier: in the row of the gear set, right after
/// the one for the glamour plates. What comes after it makes room.
/// </summary>
public sealed unsafe class CharacterButton : IAsyncDisposable
{
    // From the window's layout file (Character.uld): the row, and in it the button with the list of gear sets
    // and the three texts after that.
    private const uint RowId = 11;
    private const uint ListId = 14;
    private static readonly uint[] MovedIds = [ListId, 15, 16, 17];

    /// <summary>From one button to the next.</summary>
    private const float Pitch = 30f;

    private readonly AddonController controller;
    private readonly ITextureProvider textures;
    private readonly IPluginLog log;
    private readonly Action onClick;
    private readonly string name;
    private readonly byte[]? picture;
    private CharacterButtonNode? button;

    /// <param name="language">What the game is in, so the name fits in with those of the other buttons.</param>
    /// <param name="onClick">Opens or closes the window. Not while the game goes through its windows.</param>
    public CharacterButton(IDataManager data, ITextureProvider textures, IPluginLog log, ClientLanguage language, Action onClick)
    {
        this.textures = textures;
        this.log = log;
        this.onClick = onClick;
        name = NameIn(language);
        if (data.GetFile<TexFile>(CharacterButtonArt.Buttons) is { } buttons && data.GetFile<TexFile>(CharacterButtonArt.Plate) is { } plate)
            picture = CharacterButtonArt.Draw(buttons.ImageData, plate.ImageData);

        controller = new AddonController { AddonName = "Character", OnPostSetup = Attach, OnFinalize = Detach, OnPostUpdate = Follow };
    }

    /// <summary>The plugin's name, from the words the game itself has for glamour plates and dressers in every language.</summary>
    private static string NameIn(ClientLanguage language) => language switch
    {
        ClientLanguage.Japanese => "ミラージュアトリエ",
        ClientLanguage.German => "Projektionsatelier",
        ClientLanguage.French => "Atelier mirage",
        _ => "Mirage Atelier",
    };

    /// <summary>Adds the button or takes it away, also while the character window is open. Call it on the game's thread.</summary>
    public void Show(bool show)
    {
        if (show) controller.Enable();
        else controller.Disable();
    }

    public ValueTask DisposeAsync() => controller.DisposeAsync();

    private void Attach(AtkUnitBase* addon)
    {
        if (button != null) return;

        var row = addon->GetNodeById(RowId);
        if (picture == null || row == null || MovedIds.Any(id => addon->GetNodeById(id) == null))
        {
            log.Warning("The character window isn't as expected, so it gets no button");
            return;
        }

        button = new CharacterButtonNode(textures, picture) { TextTooltip = name, OnClick = onClick };
        button.AttachNode(row);
        Move(addon, Pitch);
        Follow(addon);
    }

    private void Detach(AtkUnitBase* addon)
    {
        if (button == null) return;
        Move(addon, -Pitch);
        button.Dispose();
        button = null;
    }

    /// <summary>Moves what comes after the button, for good: the game itself keeps them there from then on.</summary>
    private void Move(AtkUnitBase* addon, float by)
    {
        foreach (var id in MovedIds)
        {
            var node = addon->GetNodeById(id);
            var places = TimelineShift.MoveX(node->Timeline, by);
            log.Debug("Character window: node {Id} from {X} by {By}, with {Places} places in its timeline", id, node->X, by, places);
            node->SetXFloat(node->X + by);
        }
    }

    /// <summary>The game moves the row when the button for the glamour plates comes or goes. Ours stays right before the list.</summary>
    private void Follow(AtkUnitBase* addon)
    {
        if (button == null) return;
        var list = addon->GetNodeById(ListId);
        button.Place(new Vector2(list->X - Pitch, list->Y));
    }
}

/// <summary>The button itself, which looks and reacts like those next to it.</summary>
public sealed class CharacterButtonNode : ButtonBase
{
    // The game's have some space around them, for the shadow. This much of that can be clicked.
    private static readonly Vector2 Space = new(2f, 1f);

    public CharacterButtonNode(ITextureProvider textures, byte[] picture)
    {
        var size = new Vector2(28f);
        var body = new ResNode { Size = size };
        body.AttachNode(this);

        var image = new ImGuiImageNode
        {
            WrapMode = WrapMode.Stretch,
            TextureSize = new Vector2(CharacterButtonArt.Size),
            Size = new Vector2(32f),
            Position = -Space,
        };
        image.LoadTexture(textures.CreateFromRaw(RawImageSpecification.Rgba32(CharacterButtonArt.Size, CharacterButtonArt.Size), picture, "MirageAtelier button"));
        image.AttachNode(body);

        LoadTwoPartTimelines(this, body);
        InitializeComponentEvents();
        Size = size;
    }

    /// <summary>Puts it where one of the game's buttons would be.</summary>
    public void Place(Vector2 place) => Position = place + Space;
}
