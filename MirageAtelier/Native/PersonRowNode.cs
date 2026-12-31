using System;
using FFXIVClientStructs.FFXIV.Component.GUI;
using MirageAtelier.Gear;

namespace MirageAtelier.Native;

/// <summary>Someone in the list: their name and how far away they are. The one the window is about has the gold marker.</summary>
public sealed class PersonRowNode : RowNode<PersonRow>
{
    public const float TabWidth = 208f;
    public const float RowHeight = 28f;

    private readonly Atelier atelier;
    private readonly PlateTabNode tab;
    private bool hovered;

    public PersonRowNode(Atelier atelier)
    {
        this.atelier = atelier;
        tab = PlateTabNode.Line(TabWidth);
        tab.OnClick = () =>
        {
            if (Item is { } row) atelier.Choose(row.Id);
        };
        tab.AddEvent(AtkEventType.MouseOver, () => hovered = true);
        tab.AddEvent(AtkEventType.MouseOut, () => hovered = false);
        tab.AttachNode(this);
    }

    /// <summary>The mouse is on it.</summary>
    public bool IsPointedAt => hovered && IsVisible;

    protected override void Fill(PersonRow row)
    {
        var name = row.Name.Length > 0 ? row.Name : "No name";
        var distance = $"{MathF.Round(row.Distance)}y";
        if (row.IsYou) tab.ShowLine(name, "You", 30f);
        else if (row.IsPlayer) tab.ShowLine(name, distance, 30f);
        else tab.ShowLine(name, $"NPC {distance}", 58f);
        tab.IsOpen = atelier.Person.Id == row.Id;
    }
}
