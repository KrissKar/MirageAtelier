namespace MirageAtelier.Native;

/// <summary>
/// A part of the window that shows something of the <see cref="Atelier"/>: a page, a menu, a row of buttons.
/// Its <see cref="PartNode"/> decides when it can be seen.
/// </summary>
public interface IPart
{
    /// <summary>Shows the current state. Called when something changed, but only while it can be seen.</summary>
    void Refresh();

    /// <summary>Called every frame while it can be seen.</summary>
    void OnFrame() { }

    /// <summary>Called when it can't be seen any more.</summary>
    void Leave() { }

    /// <summary>The piece of gear in it that the mouse is on.</summary>
    Pointed? PointedAt => null;
}
