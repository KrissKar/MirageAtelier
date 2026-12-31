using KamiToolKit.UI.Nodes;

namespace MirageAtelier.Native;

/// <summary>
/// The place of one part in the window. The part itself comes from its shelf when it's needed for the first
/// time, but what lies over what is always the same.
/// </summary>
public sealed class PartNode : ResNode
{
    private readonly Shelf shelf;

    public PartNode(Shelf shelf)
    {
        this.shelf = shelf;
        IsVisible = false;
    }

    /// <summary>Null while it hasn't been needed.</summary>
    public IPart? Part { get; private set; }

    /// <summary>Shows the part as things are now, or hides it.</summary>
    public void Show(bool isNeeded)
    {
        if (!isNeeded)
        {
            if (IsVisible) Part!.Leave();
            IsVisible = false;
            return;
        }

        if (Part == null)
        {
            var part = shelf.Take();
            part.AttachNode(this);
            Part = (IPart)part;
        }

        // First of all, because something that can't be seen can't get the keyboard.
        IsVisible = true;
        Part.Refresh();
    }

    public void OnFrame()
    {
        if (IsVisible) Part!.OnFrame();
    }

    /// <summary>The piece of gear in it that the mouse is on.</summary>
    public Pointed? PointedAt => IsVisible ? Part!.PointedAt : null;

    /// <summary>Call when the window closes, and the part with it.</summary>
    public void GiveUp()
    {
        if (Part != null) shelf.Return();
    }
}
