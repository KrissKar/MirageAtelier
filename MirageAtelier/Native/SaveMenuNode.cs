using System;
using System.Numerics;

namespace MirageAtelier.Native;

/// <summary>The menu of the save button: an outfit, with or without how you look, or only a character. Choosing saves it.</summary>
public sealed class SaveMenuNode : SlicedNode, IPart
{
    // The game cuts a text that only just fits, so the longest has some room to spare.
    private const float TabWidth = 172f;
    private const float Pitch = 28f;
    private const float Inset = PlatePanelNode.Margin + 9f;

    public SaveMenuNode(Atelier atelier)
    {
        var panel = new PlatePanelNode();
        panel.AttachNode(this);

        (string Name, string Tooltip, Action Save)[] kinds =
        [
            ("Gear only", "An outfit. Wearing it leaves your hair, face and the rest as they are.", () => atelier.SaveOutfit(false)),
            ("Gear and appearance", "An outfit. Wearing it brings back your hair, face and all the rest too.", () => atelier.SaveOutfit(true)),
            ("Appearance only", "A character: race, hair, face and all, without the gear. You can link outfits to it.", atelier.SaveCharacter),
        ];
        for (var i = 0; i < kinds.Length; i++)
        {
            var kind = kinds[i];
            new PlateTabNode(kind.Name, TabWidth)
            {
                Position = new Vector2(Inset, Inset + i * Pitch),
                TextTooltip = kind.Tooltip,
                OnClick = kind.Save,
            }.AttachNode(this);
        }

        Size = new Vector2(Inset * 2f + TabWidth, Inset * 2f + kinds.Length * Pitch - 4f);
        panel.Size = Size;
        Position = new Vector2(Layout.Right + PlatePanelNode.Margin - Width, Layout.Top - PlatePanelNode.Margin - 2f);
    }

    /// <summary>It always looks the same.</summary>
    public void Refresh() { }
}
