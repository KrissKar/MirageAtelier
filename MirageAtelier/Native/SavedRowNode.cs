using System;
using System.Numerics;
using FFXIVClientStructs.FFXIV.Component.GUI;
using KamiToolKit.Core.Enums;
using KamiToolKit.UI.Nodes;
using KamiToolKit.UI.Nodes.Components;
using KamiToolKit.UI.Nodes.Simplified;
using MirageAtelier.Outfits;

namespace MirageAtelier.Native;

/// <summary>One of the saved things: its name and its buttons. What it looks like goes under them.</summary>
public abstract class SavedRowNode<T> : RowNode<T> where T : SavedItem
{
    protected const float RowWidth = Layout.TilesWidth;
    public const float RowHeight = 78f;

    /// <summary>The pictures under the name: how big, how far apart, and where they are.</summary>
    protected const float IconSize = 35.2f;
    protected const float IconPitch = 34f;
    protected const float IconsX = 6f;
    protected const float IconsY = 34f;

    /// <summary>Where the button to use it starts.</summary>
    public const float UseX = RowWidth - 172f;

    // Between two rows.
    private const float Gap = 4f;

    private readonly SimpleNineGridNode panel;
    private readonly TextNode name;
    private readonly TextButtonNode use;
    private readonly CircleButtonNode[] replace;
    private readonly CircleButtonNode rename;
    private readonly CircleButtonNode delete;

    // These take the buttons' place to ask "are you sure?".
    private readonly TextNode question;
    private readonly TextButtonNode yes;
    private readonly TextButtonNode no;

    /// <param name="questionWidth">The room for <see cref="AskDelete"/>. The name gets the rest, and the game cuts a text that only just fits.</param>
    /// <param name="useText">What the button to use it says.</param>
    /// <param name="replaceTips">What replacing does. More than one when that depends on the row, see <see cref="ReplaceTip"/>.</param>
    protected SavedRowNode(Atelier atelier, float nameX, float questionWidth, string useText, params string[] replaceTips)
    {
        Atelier = atelier;
        panel = new SimpleNineGridNode
        {
            TexturePath = Art.Character,
            TextureCoordinates = new Vector2(224f, 72f),
            TextureSize = new Vector2(16f),
            Offsets = new Vector4(6f),
            // Lighter than the game uses it, for the dark text.
            AddColor = new Vector3(0.45f),
            Size = new Vector2(RowWidth, RowHeight - Gap),
        };
        panel.AttachNode(this);

        name = Art.Text(new Vector2(nameX, 5f), new Vector2(UseX - nameX - 8f, 26f), 14, Layout.Ink);
        name.AttachNode(this);

        delete = Circle(CircleButtonIcon.CrossSmall, RowWidth - 36f, "Delete", item => Atelier.AskDelete(item));
        rename = Circle(CircleButtonIcon.EditSmall, RowWidth - 64f, "Rename", item => Atelier.StartRename(item));
        replace = Array.ConvertAll(replaceTips, tip => Circle(CircleButtonIcon.Update, RowWidth - 92f, tip, Replace));
        use = Button(useText, UseX, 72f, Use);

        no = Button("Cancel", RowWidth - 78f, 70f, _ => Atelier.AskDelete(null));
        yes = Button("Delete", RowWidth - 152f, 70f, Delete);
        question = Art.Text(new Vector2(RowWidth - 160f - questionWidth, 5f), new Vector2(questionWidth, 26f), 12, Layout.Ink, AlignmentType.Right);
        question.AttachNode(this);
    }

    protected Atelier Atelier { get; }

    /// <summary>The piece of gear in it that the mouse is on.</summary>
    public virtual Pointed? PointedAt => null;

    protected abstract void Use(T item);

    protected abstract void Replace(T item);

    protected abstract void Delete(T item);

    /// <summary>What to ask before deleting it.</summary>
    protected abstract string AskDelete(T item);

    /// <summary>Which of the tooltips for replacing it goes with it.</summary>
    protected virtual int ReplaceTip(T item) => 0;

    /// <summary>A second line under the name, or null.</summary>
    protected virtual string? Subtitle(T item) => null;

    private TextNode? subtitle;

    private CircleButtonNode Circle(CircleButtonIcon icon, float x, string tooltip, Action<T> onClick)
    {
        var button = new CircleButtonNode
        {
            Icon = icon,
            Position = new Vector2(x, 6f),
            Size = new Vector2(24f),
            TextTooltip = tooltip,
            OnClick = () => Run(onClick),
        };
        button.AttachNode(this);
        return button;
    }

    private TextButtonNode Button(string text, float x, float width, Action<T> onClick)
    {
        var button = new TextButtonNode
        {
            Position = new Vector2(x, 4f),
            Size = new Vector2(width, 28f),
            String = text,
            OnClick = () => Run(onClick),
        };
        button.AttachNode(this);
        return button;
    }

    protected void Run(Action<T> action)
    {
        if (Item is { } item) action(item);
    }

    protected override void Fill(T item)
    {
        panel.Height = Height - Gap;
        var asking = Atelier.Deleting == item;
        question.IsVisible = asking;
        if (asking) question.String = AskDelete(item);
        yes.IsVisible = asking;
        no.IsVisible = asking;
        use.IsVisible = !asking;
        for (var i = 0; i < replace.Length; i++) replace[i].IsVisible = !asking && i == ReplaceTip(item);
        rename.IsVisible = !asking;
        delete.IsVisible = !asking;

        // First the text: the game shows a hidden one again when it changes.
        name.Width = (asking ? question.X : UseX) - name.X - 8f;
        name.String = item.Name;
        // The page puts the box to type a new one here.
        name.IsVisible = Atelier.Renaming != item;

        var second = name.IsVisible ? Subtitle(item) : null;
        name.Y = second == null ? 5f : 0f;
        if (second != null && subtitle == null)
        {
            subtitle = Art.Text(new Vector2(name.X, 18f), new Vector2(name.Width, 14f), 11, Layout.Ink);
            subtitle.AttachNode(this);
        }

        if (subtitle == null) return;
        subtitle.IsVisible = second != null;
        subtitle.Width = name.Width;
        if (second != null) subtitle.String = second;
    }
}
