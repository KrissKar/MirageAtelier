using System;
using System.Numerics;
using KamiToolKit.UI.Nodes;
using Lumina.Text.ReadOnly;

namespace MirageAtelier.Native;

/// <summary>
/// A text that changes all the time, but often to what it was already. Working out where every letter goes is
/// what takes the game's time, so this only has it done when there's something new, and once instead of for
/// every change by itself.
/// </summary>
public sealed class SteadyTextNode : TextNode
{
    private (string? Text, Vector2 Size) shown;

    /// <param name="text">What it says.</param>
    /// <param name="size">The room it has.</param>
    /// <param name="styled">The same with its colours or lines, for when it needs any.</param>
    public void Show(string text, Vector2 size, Func<ReadOnlySeString>? styled = null)
    {
        if (shown == (text, size)) return;
        shown = (text, size);
        TextRoom.Set(this, size);
        String = styled?.Invoke() ?? text;
    }

    /// <summary>The same in the room it has.</summary>
    public void Show(string text, Func<ReadOnlySeString>? styled = null) => Show(text, Size, styled);
}
