using System;
using System.Globalization;
using System.Numerics;
using FFXIVClientStructs.FFXIV.Component.GUI;
using KamiToolKit.Core.Enums;
using KamiToolKit.UI.Nodes;
using KamiToolKit.UI.Nodes.Components;
using KamiToolKit.UI.Nodes.Simplified;
using MirageAtelier.Body;

namespace MirageAtelier.Native;

/// <summary>
/// One option with a number: a box to type it in, a slider, and its name. The slider's bar has the colours
/// of the mirage plate's background, from left to right as they are there from top to bottom.
/// </summary>
public sealed unsafe class BodySliderNode : ResNode
{
    public const float RowHeight = 22f;

    private const float BoxWidth = 46f;
    private const float TrackX = BoxWidth + 10f;
    private const float TrackWidth = 228f;
    private const float KnobWidth = 14f;
    private const float NameX = TrackX + TrackWidth + 10f;

    /// <summary>About how wide a digit is.</summary>
    private const float DigitWidth = 7f;

    // The colours of the plate, stronger than they are there, because the bar is thin and lies on black.
    private static readonly Vector3[] Shimmer =
    [
        new(1.00f, 0.80f, 0.98f), new(0.86f, 0.70f, 1.00f), new(0.72f, 0.76f, 1.00f), new(0.62f, 0.92f, 1.00f),
        new(0.64f, 1.00f, 0.90f), new(0.72f, 1.00f, 0.74f), new(0.86f, 1.00f, 0.68f),
    ];

    private const string SliderArt = "ui/uld/SliderGaugeHorizontalA.tex";
    private const float BarHeight = 7f;
    private const float BarY = 4f;
    private const float CapWidth = 8f;
    private const float PieceWidth = 10f;

    private readonly SimpleImageNode cap;
    private readonly SimpleImageNode[] pieces = new SimpleImageNode[(int)((TrackWidth - CapWidth) / PieceWidth)];
    private float filledTo = -1f;

    private readonly Action<Trait, byte> onPick;
    private readonly TextInputNode box;
    private readonly SliderNode slider;
    private readonly HintTextNode name;
    private SliderOption? option;
    private byte value;

    // The slider is being set by us, which isn't a pick.
    private bool setting;
    private bool typing;
    private bool typed;

    public BodySliderNode(Action<Trait, byte> onPick)
    {
        this.onPick = onPick;
        Size = new Vector2(Layout.Right - Layout.Left, RowHeight);

        box = new TextInputNode
        {
            Size = new Vector2(BoxWidth, RowHeight),
            MaxCharacters = 3,
            ShowLimitText = false,
            TextInputFlags = TextInputFlags.AllowNumberInput,
            OnFocused = () => typing = true,
            OnUnfocused = StopTyping,
            OnInputComplete = _ => typed = true,
            OnEscapeEntered = ShowNumber,
        };
        // How many characters fit. The game may show that again, so no one can see its colour either.
        box.TextLimitsNode.TextColor = Vector4.Zero;
        box.TextLimitsNode.TextOutlineColor = Vector4.Zero;
        // Lower than the game's own boxes, so its text goes up a little.
        box.CurrentTextNode.Y = 4f;
        box.CursorNode.Y = 0f;
        box.AttachNode(this);

        slider = new SliderNode
        {
            Position = new Vector2(TrackX, 3f),
            // The game keeps this much free on the right for a number, which is in the box here.
            Size = new Vector2(TrackWidth - KnobWidth + 54f, 16f),
            Step = 1,
            OnValueUpdate = OnSlide,
        };
        // The game shows it again whenever the number changes, so it also gets a colour that no one can see.
        slider.ValueNode.IsVisible = false;
        slider.ValueNode.TextColor = Vector4.Zero;
        slider.ValueNode.TextOutlineColor = Vector4.Zero;
        slider.SliderBackgroundButtonNode.Size = new Vector2(TrackWidth, 16f);
        slider.SliderBackgroundButtonNode.Position = Vector2.Zero;
        slider.SliderForegroundButtonNode.Size = new Vector2(KnobWidth, 15f);
        slider.ProgressTextureNode.MultiplyColor = Vector3.Zero;
        slider.AttachNode(this);

        // The game's own bar has one colour. These lie over it up to the knob: the round end, and then the
        // middle of the same art in pieces.
        cap = Piece(0f, CapWidth, new Vector2(16f, 8f));
        for (var i = 0; i < pieces.Length; i++) pieces[i] = Piece(CapWidth + i * PieceWidth, PieceWidth, new Vector2(24f, 8f));

        name = new HintTextNode
        {
            TextFlags = TextFlags.Ellipsis,
            FontSize = 13,
            TextColor = Layout.Ink,
            AlignmentType = AlignmentType.Left,
            Position = new Vector2(NameX, -1f),
            Size = new Vector2(Layout.Right - Layout.Left - NameX, RowHeight),
            TextTooltip = Art.TooltipLater,
        };
        name.AttachNode(this);
    }

    private SimpleImageNode Piece(float x, float width, Vector2 art)
    {
        var piece = Art.Image(SliderArt, art, new Vector2(CapWidth, BarHeight));
        piece.Position = slider.Position + new Vector2(x, BarY);
        piece.Size = new Vector2(width, BarHeight);
        piece.MultiplyColor = Vector3.Zero;
        piece.AddColor = ColorAt(x + width / 2f);
        piece.IsVisible = false;
        piece.AttachNode(this);
        return piece;
    }

    private static Vector3 ColorAt(float x)
    {
        var place = Math.Clamp(x / TrackWidth, 0f, 1f) * (Shimmer.Length - 1);
        var left = Math.Min((int)place, Shimmer.Length - 2);
        return Vector3.Lerp(Shimmer[left], Shimmer[left + 1], place - left);
    }

    /// <summary>Fills the bar up to the knob.</summary>
    private void Fill(float knob)
    {
        if (knob == filledTo) return;
        filledTo = knob;

        // Just under the knob's edge. What the game's own bar shows past it is behind the knob.
        var end = knob + 2f;
        slider.ProgressTextureNode.AddColor = ColorAt(end);
        cap.IsVisible = end >= CapWidth;
        for (var i = 0; i < pieces.Length; i++)
        {
            var width = Math.Min(end - CapWidth - i * PieceWidth, PieceWidth);
            pieces[i].IsVisible = width >= 1f;
            if (pieces[i].IsVisible) pieces[i].Width = width;
        }
    }

    /// <param name="label">Its name, and more if there's more to say.</param>
    /// <param name="hint">What to say with the mouse on the name, if anything.</param>
    public void Show(SliderOption shown, byte now, string label, string? hint)
    {
        var sameNumber = ReferenceEquals(option, shown) && value == now;
        value = now;
        setting = true;
        if (!ReferenceEquals(option, shown))
        {
            option = shown;
            slider.Range = new Range(shown.Min, shown.Max);
        }

        if (slider.Value != now) slider.SetValueSilent(now);
        setting = false;

        name.String = label;
        name.Hint = hint;
        if (!typing && !sameNumber) ShowNumber();
    }

    private void OnSlide(int number)
    {
        if (!setting && option is { } shown) onPick(shown.Trait, (byte)Math.Clamp(number, shown.Min, shown.Max));
    }

    /// <summary>Puts the number in the box, in the middle.</summary>
    private void ShowNumber()
    {
        if (option is not { } shown) return;

        var text = (value - shown.Min + shown.FirstNumber).ToString(CultureInfo.InvariantCulture);
        var x = (BoxWidth - text.Length * DigitWidth) / 2f;
        box.CurrentTextNode.X = x;
        box.CursorNode.X = x;
        box.SetValueSilent(text);
    }

    private void StopTyping()
    {
        if (!typing || option is not { } shown) return;

        typing = false;
        if (int.TryParse(box.String.ExtractText(), NumberStyles.None, CultureInfo.InvariantCulture, out var number))
        {
            var wanted = (byte)Math.Clamp(number - shown.FirstNumber + shown.Min, shown.Min, shown.Max);
            if (wanted != value)
            {
                value = wanted;
                onPick(shown.Trait, wanted);
            }
        }

        ShowNumber();
    }

    /// <summary>Every frame: the bar follows the knob, and after Enter the keyboard goes back to the game.</summary>
    public void OnFrame()
    {
        Fill(slider.SliderForegroundButtonNode.X);
        if (!typed) return;
        typed = false;
        box.ClearFocus();
    }

    /// <summary>For when it goes out of view.</summary>
    public void Leave()
    {
        if (typing) box.ClearFocus();
    }
}

/// <summary>A text with a tooltip that is only written when the mouse is on it, because it changes all the time.</summary>
public sealed class HintTextNode : TextNode
{
    public string? Hint { get; set; }

    public override void ShowTooltip()
    {
        if (Hint == null) return;
        TextTooltip = Hint;
        base.ShowTooltip();
    }
}
