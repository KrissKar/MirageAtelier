using System;

namespace MirageAtelier.Outfits;

/// <summary>Something you saved and gave a name: an outfit or a character.</summary>
public abstract class SavedItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public DateTime Saved { get; set; } = DateTime.UtcNow;
}
