using System;
using FFXIVClientStructs.FFXIV.Component.GUI;
using KamiToolKit.Core.Primitives;

namespace MirageAtelier.Native;

/// <summary>The settings window. What's in it is <see cref="SettingsNode"/>.</summary>
public sealed unsafe class SettingsAddon : NativeAddon
{
    private readonly Func<SettingsNode> make;
    private SettingsNode? content;

    /// <param name="make">Makes the content, with the settings as they are then.</param>
    public SettingsAddon(Func<SettingsNode> make)
    {
        this.make = make;
        Size = SettingsNode.WindowSize;
        CreateWindowNode = () => new PlateWindowNode { NodeId = 2 };
    }

    protected override void OnSetup(AtkUnitBase* addon, Span<AtkValue> atkValueSpan)
    {
        content = make();
        content.Refresh();
        content.AttachNode(this);
    }

    protected override void OnUpdate(AtkUnitBase* addon) => content?.Refresh();

    // The game deletes the nodes with the window.
    protected override void OnFinalize(AtkUnitBase* addon) => content = null;
}
