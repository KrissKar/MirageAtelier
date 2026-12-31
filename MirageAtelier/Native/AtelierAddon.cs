using System;
using System.Numerics;
using FFXIVClientStructs.FFXIV.Client.System.Input;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using KamiToolKit.Core.Primitives;

namespace MirageAtelier.Native;

/// <summary>
/// The Mirage Atelier window: a real game window (built with KamiToolKit) that looks like the mirage
/// plates. This is the window itself. What's in it is <see cref="AtelierNode"/>.
/// </summary>
public sealed unsafe class AtelierAddon : NativeAddon
{
    public const string AddonName = "MirageAtelier";

    private readonly Atelier atelier;
    private readonly WindowParts parts;
    private readonly Configuration config;
    private readonly Action saveConfig;
    private readonly Func<string?> notice;
    private readonly PeopleAddon people;
    private readonly Action<bool> showPeople;

    private AtelierNode? content;
    private PlateWindowNode? frame;
    private bool placed;
    private bool peopleShown;

    // The side the list was put on last, or null while it's closed.
    private bool? peopleSide;
    private string? name;

    /// <param name="people">The window that opens next to this one.</param>
    /// <param name="showPeople">Opens or closes that one, when the game isn't busy with its windows.</param>
    /// <param name="notice">A short message for the title bar, or null when all is well.</param>
    public AtelierAddon(Atelier atelier, WindowParts parts, PeopleAddon people, Action<bool> showPeople, Configuration config, Action saveConfig, Func<string?> notice)
    {
        this.people = people;
        this.showPeople = showPeople;
        this.atelier = atelier;
        this.parts = parts;
        this.config = config;
        this.saveConfig = saveConfig;
        this.notice = notice;

        Size = Layout.Window;
        CreateWindowNode = () => frame = new PlateWindowNode { NodeId = 2 };
        // Kept on screen by Place instead, once the window's real scale is known.
        OpenInBounds = false;
    }

    protected override void OnSetup(AtkUnitBase* addon, Span<AtkValue> atkValueSpan)
    {
        placed = false;
        name = null;
        peopleSide = null;
        people.Neighbor = addon;
        content = new AtelierNode(atelier, parts);
        // Before it's in the window, which looks through all it has after every change to what's in it.
        Refresh();
        content.AttachNode(this);
    }

    protected override void OnUpdate(AtkUnitBase* addon)
    {
        if (content == null) return;
        if (!placed) Place(addon);
        LookAround(addon);
        var changed = Refresh();
        // The game gives a window no clicks outside of its edges, except on these.
        addon->AdditionalFocusableNodes[0] = content.BeyondEdges is { } beyond ? (AtkResNode*)beyond : null;
        // What can be clicked changes with what is shown.
        if (changed) addon->UpdateCollisionNodeList(false);
        content.OnFrame();

        bool? side = atelier.IsListOpen ? atelier.IsListOnLeft : null;
        if (peopleSide != side && side is { } onLeft) MakeRoom(addon, onLeft);
        peopleSide = side;
        ShowPeople(atelier.IsListOpen);
    }

    private void ShowPeople(bool show)
    {
        if (peopleShown == show) return;
        peopleShown = show;
        showPeople(show);
    }

    protected override void OnFinalize(AtkUnitBase* addon)
    {
        // Closing the window while typing a name keeps it.
        atelier.FinishRename();
        atelier.CloseMenu();
        atelier.CloseList();
        ShowPeople(false);
        people.Neighbor = null;
        addon->AdditionalFocusableNodes[0] = null;
        // The game deletes the nodes with the window.
        content?.GiveUp();
        content = null;
        frame = null;
    }

    /// <summary>Returns true when something changed that can be clicked.</summary>
    private bool Refresh()
    {
        // Whose look this is, where the game's own windows have their second title.
        if (name != atelier.Person.Name)
        {
            name = atelier.Person.Name;
            Subtitle = name;
            if (frame != null) content!.NoticeX = frame.TitleEnd + 10f;
        }

        var message = atelier.Look.HasCharacter ? notice() : "Log in with a character to dress them.";
        return content!.Refresh(message);
    }

    /// <summary>
    /// The first time, puts the window on the left, so the character stays in view. Later it opens
    /// where you left it, moved only if that isn't fully on screen any more.
    /// </summary>
    private void Place(AtkUnitBase* addon)
    {
        placed = true;

        var screen = new Vector2(AtkStage.Instance()->ScreenSize.Width, AtkStage.Instance()->ScreenSize.Height);
        if (screen.X < 1f || screen.Y < 1f) return;

        // Too tall for the screen at this UI scale: as tall as fits.
        if (Size.Y * addon->Scale > screen.Y)
            addon->SetScale(screen.Y / Size.Y / AtkUnitBase.GetGlobalUIScale(), true);

        var size = Size * addon->Scale;
        var position = new Vector2(addon->X, addon->Y);
        if (!config.WindowPlaced)
        {
            position = new Vector2(screen.X * 0.04f, (screen.Y - size.Y) / 2f);
            config.WindowPlaced = true;
            saveConfig();
        }

        var kept = Vector2.Max(Vector2.Zero, Vector2.Min(position, screen - size));
        if (kept != new Vector2(addon->X, addon->Y)) SetWindowPosition(kept);
    }

    /// <summary>Where the cursor is and which part of the screen the popup can use, without the side where the list is.</summary>
    private void LookAround(AtkUnitBase* addon)
    {
        var place = new Vector2(addon->X, addon->Y);
        var screen = new Vector2(AtkStage.Instance()->ScreenSize.Width, AtkStage.Instance()->ScreenSize.Height);
        var cursor = UIInputData.Instance()->CursorInputs;
        content!.Mouse = (new Vector2(cursor.PositionX, cursor.PositionY) - place) / addon->Scale;
        if (cursor.MouseButtonPressedFlags.HasFlag(MouseButtonFlags.LBUTTON)) content.OnPress();

        var (from, to) = (-place / addon->Scale, (screen - place) / addon->Scale);
        if (peopleSide == true) from.X = 0f;
        if (peopleSide == false) to.X = Size.X;
        content.Room = (from, to);
    }

    /// <summary>
    /// Moves the window over when the list next to it wouldn't be on the screen, but not so far that the
    /// window itself leaves it on the other side.
    /// </summary>
    private void MakeRoom(AtkUnitBase* addon, bool onLeft)
    {
        var screen = (float)AtkStage.Instance()->ScreenSize.Width;
        var list = addon->X + PeopleAddon.OffsetAt(addon->Scale, onLeft);
        var (missing, room) = onLeft
            ? (-list, screen - addon->X - Size.X * addon->Scale)
            : (list + PeopleNode.WindowSize.X * addon->Scale - screen, addon->X);
        var move = MathF.Min(missing, room);
        if (move >= 1f) SetWindowPosition(new Vector2(onLeft ? addon->X + move : addon->X - move, addon->Y));
    }
}
