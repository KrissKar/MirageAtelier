using FFXIVClientStructs.FFXIV.Component.GUI;
using KamiToolKit.UI.Nodes;

namespace MirageAtelier.Native;

/// <summary>
/// The mirage plate's background, for a menu that lies over the window, as see-through as the window
/// itself. Takes the clicks, so what's under it doesn't.
/// </summary>
public sealed class PlatePanelNode : ResNode
{
    /// <summary>The empty space in the art around the plate itself.</summary>
    public const float Margin = 8f;

    private readonly CollisionNode clicks;
    private readonly PlateBackground background = new();

    public PlatePanelNode()
    {
        clicks = new CollisionNode();
        clicks.AddEvent(AtkEventType.MouseClick, () => { });
        clicks.AttachNode(this);

        background.Ornate.AttachNode(this);
        foreach (var part in background.Small) part.AttachNode(this);
    }

    protected override void OnSizeChanged()
    {
        base.OnSizeChanged();
        clicks.Size = Size;
        background.Resize(Size);
    }
}

/// <summary>Two of them on top of each other, for a menu over sliders and text that shouldn't shine through as much.</summary>
public sealed class DensePanelNode : ResNode
{
    private readonly PlatePanelNode[] layers = [new(), new()];

    public DensePanelNode()
    {
        foreach (var layer in layers) layer.AttachNode(this);
    }

    protected override void OnSizeChanged()
    {
        base.OnSizeChanged();
        foreach (var layer in layers) layer.Size = Size;
    }
}
