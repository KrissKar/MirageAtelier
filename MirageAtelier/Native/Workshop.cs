using System;
using System.Collections.Generic;
using System.Diagnostics;
using Dalamud.Plugin.Services;

namespace MirageAtelier.Native;

/// <summary>
/// Makes the parts of the windows ahead of time, a little in every frame, so a click only has to put them
/// together. When a window closes, the game deletes everything that was in it, and new ones are made.
/// </summary>
/// <param name="style">What the parts are made for: the game's colour theme and the size of its art.</param>
public sealed class Workshop(Func<int> style, IPluginLog log)
{
    /// <summary>How long this can take in one frame, which no one notices.</summary>
    private const double FrameMs = 1.0;

    private readonly List<Shelf> shelves = [];
    private int madeFor;
    private bool failed;

    // For the log.
    private double spent;
    private double longest;
    private int frames;

    public Shelf Add(Func<SlicedNode> make)
    {
        var shelf = new Shelf(this, make);
        shelves.Add(shelf);
        return shelf;
    }

    /// <summary>Call every frame while there is time for it.</summary>
    public void Work()
    {
        if (failed) return;
        try
        {
            CheckStyle();
            WorkFor(FrameMs);
        }
        catch (Exception ex)
        {
            // Then everything is made when it's needed.
            failed = true;
            log.Error(ex, "Could not make the window's parts ahead of time");
        }
    }

    private void WorkFor(double ms)
    {
        var start = Stopwatch.GetTimestamp();
        var last = 0.0;
        foreach (var shelf in shelves)
        {
            while (shelf.Work())
            {
                var now = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                longest = Math.Max(longest, now - last);
                last = now;
                if (now < ms) continue;

                spent += now;
                frames++;
                return;
            }
        }

        if (frames == 0) return;
        log.Debug("Made the window's parts in {Spent:0} ms over {Frames} frames, the longest step took {Longest:0.0} ms", spent + last, frames, longest);
        (spent, longest, frames) = (0, 0, 0);
    }

    /// <summary>What was made for other colours is of no use any more.</summary>
    internal void CheckStyle()
    {
        var now = style();
        if (now == madeFor) return;
        madeFor = now;
        Clear();
    }

    /// <summary>Throws away what no window has. Call it before the library that makes the nodes is gone.</summary>
    public void Clear()
    {
        foreach (var shelf in shelves) shelf.Clear();
    }
}

/// <summary>The place in the <see cref="Workshop"/> for one part. It has one of them at most.</summary>
public sealed class Shelf(Workshop workshop, Func<SlicedNode> make)
{
    private SlicedNode? part;
    private bool isReady;
    private bool isOut;

    /// <summary>For a window. What isn't finished yet is finished now.</summary>
    public SlicedNode Take()
    {
        workshop.CheckStyle();
        var taken = part ?? make();
        taken.Finish();
        part = null;
        isReady = false;
        isOut = true;
        return taken;
    }

    /// <summary>The window that had it is gone, so it's time for a new one.</summary>
    public void Return() => isOut = false;

    /// <summary>Returns false when there is nothing to do.</summary>
    internal bool Work()
    {
        if (isOut || isReady) return false;
        if (part == null)
        {
            part = make();
        }
        else if (!part.MakeMore())
        {
            // With what there is to see now, so its pictures are there too.
            (part as IPart)?.Refresh();
            isReady = true;
        }

        return true;
    }

    internal void Clear()
    {
        part?.Dispose();
        part = null;
        isReady = false;
    }
}
