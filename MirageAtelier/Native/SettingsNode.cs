using System;
using System.Numerics;
using FFXIVClientStructs.FFXIV.Component.GUI;
using KamiToolKit.UI.Nodes;
using KamiToolKit.UI.Nodes.Components;

namespace MirageAtelier.Native;

/// <summary>Everything inside the settings window.</summary>
public sealed class SettingsNode : ResNode
{
    private const float WindowWidth = 312f;
    public static readonly Vector2 WindowSize = new(WindowWidth, 118f);

    private const float Edge = 22f;
    private const float ButtonY = 47f;
    private const float SideY = 75f;
    private const float TabWidth = 66f;

    private readonly Atelier atelier;
    private readonly PlateTabNode left;
    private readonly PlateTabNode right;
    private bool? shown;

    /// <param name="hasButton">The game's character window has our button.</param>
    /// <param name="showButton">Adds that button, or takes it away.</param>
    public SettingsNode(Atelier atelier, bool hasButton, Action<bool> showButton)
    {
        this.atelier = atelier;
        Size = WindowSize;

        var button = new CheckboxNode
        {
            Position = new Vector2(Edge, ButtonY),
            Size = new Vector2(WindowWidth - Edge * 2f, 20f),
            FontSize = 13,
            TextColor = Layout.Ink,
            TextFlags = TextFlags.AutoAdjustNodeSize,
            String = "Button in the character window",
            TextTooltip = "The one next to the glamour plates",
            OnChecked = showButton,
        };
        button.SetValueSilent(hasButton);
        button.AttachNode(this);

        // The same setting as the arrow in the list itself.
        const float tabsX = WindowWidth - Edge + 4f - TabWidth * 2f + PlateTabNode.Overlap;
        var label = Art.Text(new Vector2(Edge, SideY), new Vector2(tabsX - Edge - 4f, 24f), 13, Layout.Ink);
        label.String = "Character List side";
        label.AttachNode(this);
        left = Tab("Left", tabsX, () => atelier.IsListOnLeft = true);
        right = Tab("Right", tabsX + TabWidth - PlateTabNode.Overlap, () => atelier.IsListOnLeft = false);
    }

    private PlateTabNode Tab(string text, float x, Action onClick)
    {
        var tab = new PlateTabNode(text, TabWidth) { Position = new Vector2(x, SideY), OnClick = onClick };
        tab.AttachNode(this);
        return tab;
    }

    /// <summary>Call every frame: the list has a button of its own to change sides.</summary>
    public void Refresh()
    {
        if (shown == atelier.IsListOnLeft) return;
        shown = atelier.IsListOnLeft;
        left.IsOpen = atelier.IsListOnLeft;
        right.IsOpen = !atelier.IsListOnLeft;
    }
}
