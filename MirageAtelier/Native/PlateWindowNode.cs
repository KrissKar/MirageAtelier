using System.Numerics;
using FFXIVClientStructs.FFXIV.Component.GUI;
using KamiToolKit.Services.Timelines;
using KamiToolKit.UI;
using KamiToolKit.UI.Nodes;
using KamiToolKit.UI.Nodes.Components;
using KamiToolKit.UI.Nodes.Parts;
using KamiToolKit.UI.Nodes.Simplified;
using Lumina.Text.ReadOnly;

namespace MirageAtelier.Native;

/// <summary>
/// The mirage plate window's frame: its background, title, line and round close button, with every
/// position and colour from its layout file (component 1021 of MiragePrismPlate.uld). The parts have
/// the node ids of KamiToolKit's own WindowNode.
/// </summary>
public sealed unsafe class PlateWindowNode : WindowNodeBase
{
    private const NodeFlags Shown = NodeFlags.AnchorTop | NodeFlags.AnchorLeft | NodeFlags.Visible | NodeFlags.Enabled | NodeFlags.EmitsEvents;

    private readonly PlateBackground background = new();
    private readonly CollisionNode headerCollision;
    private readonly ResNode header;
    private readonly SimpleNineGridNode line;
    private readonly SimpleImageNode ring;
    private readonly TextureButtonNode closeButton;
    private readonly TextureButtonNode configButton;
    private readonly TextureButtonNode helpButton;
    private readonly TextNode subtitle;
    private readonly TextNode title;

    /// <param name="hasTitle">Without one there is no line under it either, and nothing to drag the window by.</param>
    public PlateWindowNode(bool hasTitle = true)
    {
        NodeFlags = Shown;

        CollisionNode.NodeId = 13;
        CollisionNode.NodeFlags = Shown | NodeFlags.Fill | NodeFlags.HasCollision;

        Component->ShowFlags = 1;

        // The part you drag the window by.
        headerCollision = new CollisionNode
        {
            Uses = 2,
            NodeId = 12,
            Size = new Vector2(0f, 30f),
            Position = new Vector2(8f, 9f),
            NodeFlags = Shown | NodeFlags.AnchorRight | NodeFlags.HasCollision | NodeFlags.RespondToMouse,
        };
        headerCollision.AttachNode(this);
        headerCollision.IsVisible = hasTitle;

        AddBackground(background.Ornate, 10, Shown | NodeFlags.Fill);
        for (var i = 0; i < background.Small.Count; i++) AddBackground(background.Small[i], 14 + (uint)i, Shown);

        header = new ResNode
        {
            NodeId = 2,
            Size = new Vector2(0f, 38f),
            NodeFlags = Shown | NodeFlags.AnchorRight,
        };
        header.AttachNode(this);

        line = new SimpleNineGridNode
        {
            NodeId = 8,
            TexturePath = "ui/uld/WindowA_Line.tex",
            TextureCoordinates = Vector2.Zero,
            TextureSize = new Vector2(32f, 4f),
            Size = new Vector2(0f, 4f),
            LeftOffset = 12f,
            RightOffset = 12f,
            Position = new Vector2(10f, 33f),
            Alpha = 0.5f,
            NodeFlags = Shown | NodeFlags.AnchorRight,
        };
        line.AttachNode(header);
        line.IsVisible = hasTitle;

        ring = Art.Image(Art.AreaMap, Art.Ring, new Vector2(40f));
        ring.NodeId = 9;
        ring.AttachNode(header);

        closeButton = HeaderButton(7, 28f, 0f, visible: true);
        configButton = HeaderButton(6, 16f, 44f, visible: false);
        helpButton = HeaderButton(5, 16f, 28f, visible: false);

        subtitle = HeaderText(4, 12, FontType.Axis, new Vector2(120f, 16f), new Vector2(13f, 19f));
        title = HeaderText(3, 23, FontType.TrumpGothic, new Vector2(200f, 24f), new Vector2(13f, 10f));
        title.TextFlags = TextFlags.AutoAdjustNodeSize;
        subtitle.TextFlags = TextFlags.AutoAdjustNodeSize;

        Data->ShowCloseButton = 1;
        Data->ShowConfigButton = 0;
        Data->ShowHelpButton = 0;
        Data->ShowHeader = 1;
        Data->Nodes[0] = title.NodeId;
        Data->Nodes[1] = subtitle.NodeId;
        Data->Nodes[2] = closeButton.NodeId;
        Data->Nodes[3] = configButton.NodeId;
        Data->Nodes[4] = helpButton.NodeId;
        Data->Nodes[5] = 0;
        Data->Nodes[6] = header.NodeId;
        Data->Nodes[7] = 0;

        // The states the game switches a window between: behind, in front, disabled.
        AddTimeline(new TimelineBuilder()
            .BeginFrameSet(1, 29)
            .AddLabelPair(1, 9, 17)
            .AddLabelPair(10, 19, 18)
            .AddLabelPair(20, 29, 7)
            .EndFrameSet()
            .Build());

        InitializeComponentEvents();
    }

    private void AddBackground(SimpleNineGridNode part, uint id, NodeFlags flags)
    {
        part.NodeId = id;
        part.NodeFlags = flags;
        part.AttachNode(this);
        // Behind another window the plate is a little darker.
        part.AddTimeline(new TimelineBuilder()
            .AddFrameSetWithFrame(1, 9, 1, multiplyColor: new Vector3(80f))
            .AddFrameSetWithFrame(10, 19, 10, multiplyColor: new Vector3(100f))
            .AddFrameSetWithFrame(20, 29, 20, multiplyColor: new Vector3(80f))
            .Build());
    }

    private TextureButtonNode HeaderButton(uint id, float size, float textureX, bool visible)
    {
        var flags = NodeFlags.AnchorTop | NodeFlags.AnchorRight | NodeFlags.Enabled | NodeFlags.EmitsEvents;
        var button = new TextureButtonNode
        {
            NodeId = id,
            Size = new Vector2(size),
            Position = new Vector2(0f, 8f),
            NodeFlags = visible ? flags | NodeFlags.Visible : flags,
            TexturePath = "ui/uld/WindowA_Button.tex",
            TextureCoordinates = new Vector2(textureX, 0f),
            TextureSize = new Vector2(size),
        };
        button.AttachNode(header);
        return button;
    }

    private TextNode HeaderText(uint id, uint fontSize, FontType font, Vector2 size, Vector2 position)
    {
        var text = new TextNode
        {
            NodeId = id,
            TextFlags = 0,
            LineSpacing = 24,
            AlignmentType = AlignmentType.Left,
            FontSize = fontSize,
            FontType = font,
            NodeFlags = Shown,
            TextColor = Layout.Ink,
            TextOutlineColor = ColorHelper.GetColor(7),
            SelectionColor = Vector4.Zero,
            Size = size,
            Position = position,
        };
        text.AttachNode(header);
        return text;
    }

    public override void SetTitle(string title, string? subtitle = null)
    {
        base.SetTitle(title, subtitle);
        // The second title follows the first.
        this.subtitle.X = this.title.Bounds.Right + 7f;
    }

    /// <summary>Where the title and what follows it end.</summary>
    public float TitleEnd => subtitle.String.IsEmpty ? title.Bounds.Right : subtitle.Bounds.Right;

    public override ReadOnlySeString Title
    {
        get => title.String;
        set => title.String = value;
    }

    public override ReadOnlySeString Subtitle
    {
        get => subtitle.String;
        set => subtitle.String = value;
    }

    public override bool ShowCloseButton
    {
        get => closeButton.IsVisible;
        set
        {
            closeButton.IsVisible = value;
            ring.IsVisible = value;
        }
    }

    public override bool ShowConfigButton
    {
        get => configButton.IsVisible;
        set => configButton.IsVisible = value;
    }

    public override bool ShowHelpButton
    {
        get => helpButton.IsVisible;
        set => helpButton.IsVisible = value;
    }

    /// <summary>The plate's own animation shows it.</summary>
    public override bool Focused { get; set; }

    public override float HeaderHeight => header.Height;

    public override Vector2 ContentSize => new(Width, Height - HeaderHeight);

    public override Vector2 ContentStartPosition => new(0f, HeaderHeight);

    public override ResNode WindowHeaderFocusNode => header;

    protected override void OnSizeChanged()
    {
        base.OnSizeChanged();

        header.Width = Width;
        headerCollision.Width = Width - 48f;
        background.Resize(Size);
        line.Width = Width - 50f;
        closeButton.X = Width - 35f;
        ring.Position = new Vector2(Width - 41f, 3f);
        configButton.X = Width - 58f;
        helpButton.X = Width - 72f;
    }
}
