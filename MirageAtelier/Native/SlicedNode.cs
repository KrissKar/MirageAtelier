using System;
using System.Collections.Generic;
using KamiToolKit.UI.Nodes;

namespace MirageAtelier.Native;

/// <summary>
/// A part of a window that can be made a bit at a time, because all at once would hold up the game. Its
/// constructor only lines up the work with <see cref="Later(Action)"/>. It can be used after <see cref="Finish"/>.
/// </summary>
public abstract class SlicedNode : ResNode
{
    private readonly Queue<Func<bool>> work = new();

    /// <summary>For work that takes a while.</summary>
    protected void Later(Action make) => work.Enqueue(() =>
    {
        make();
        return false;
    });

    /// <summary>For work in several steps: called until it returns false.</summary>
    protected void Later(Func<bool> makeMore) => work.Enqueue(makeMore);

    /// <summary>Does the next bit. Returns false when there was nothing left to do.</summary>
    public bool MakeMore()
    {
        if (!work.TryPeek(out var next)) return false;
        if (!next()) work.Dequeue();
        return true;
    }

    /// <summary>Does all that is left.</summary>
    public void Finish()
    {
        while (MakeMore()) { }
    }
}
