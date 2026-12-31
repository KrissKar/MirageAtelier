using System;
using System.Numerics;
using KamiToolKit.UI.Nodes;
using KamiToolKit.UI.Nodes.Simplified;
using MirageAtelier.Body;
using MirageAtelier.Gear;

namespace MirageAtelier.Native;

/// <summary>The round buttons above the character page, in place of those for the gear.</summary>
public sealed class BodyToolsNode : ResNode
{
    private const float Pitch = PlateToggleNode.ButtonSize;

    /// <summary>How much room the six of them take.</summary>
    public const float ToolsWidth = Pitch * 6f;

    private readonly Atelier atelier;
    private readonly SimpleImageNode symbol;
    private readonly PlateToggleNode sex;
    private readonly PlateToggleNode race;
    private readonly PlateToggleNode smallIris;
    private readonly PlateToggleNode lipstick;
    private readonly PlateToggleNode wet;
    private readonly PlateToggleNode highlights;
    private int count;

    public BodyToolsNode(Atelier atelier)
    {
        this.atelier = atelier;

        symbol = Art.Image(Art.Couple, Art.Female, new Vector2(24f));
        symbol.Size = new Vector2(16f);
        sex = Add(new PlateToggleNode(symbol), "Gender", atelier.ChangeSex);

        var people = Art.Image(Art.Metronome, Art.People, new Vector2(26f, 20f));
        people.Size = new Vector2(17f, 13f);
        people.MultiplyColor = new Vector3(0.95f, 0.90f, 0.82f);
        race = Add(new PlateToggleNode(people), "Race", () => atelier.ToggleMenu(Menu.Race));

        smallIris = Add(new PlateToggleNode(Art.Eye), "Small iris", () => Switch(Trait.SmallIris));
        lipstick = Add(new PlateToggleNode(new SymbolNode(Symbol.Lips, 20f)), "Lipstick", () => Switch(Trait.Lipstick));
        wet = Add(new PlateToggleNode(new SymbolNode(Symbol.Drop, 20f)), "Wet", () => atelier.Look.Switch(Toggle.Wet));

        var sparkle = Art.Image(Art.Synthesis, Art.Sparkle, new Vector2(16f));
        sparkle.Size = new Vector2(15f);
        sparkle.MultiplyColor = new Vector3(1f, 0.96f, 0.86f);
        highlights = Add(new PlateToggleNode(sparkle), "Highlights", () => Switch(Trait.Highlights));
    }

    private PlateToggleNode Add(PlateToggleNode button, string tooltip, Action onClick)
    {
        button.Position = new Vector2(count++ * Pitch, 0f);
        button.TextTooltip = tooltip;
        button.OnClick = onClick;
        button.AttachNode(this);
        return button;
    }

    private void Switch(Trait trait) => atelier.Look.Pick((trait, atelier.Look.Appearance.Has(trait) ? (byte)0 : (byte)1));

    public void Refresh()
    {
        var look = atelier.Look.Appearance;
        var options = atelier.Body;
        symbol.TextureCoordinates = look.Sex == 0 ? Art.Male : Art.Female;
        sex.IsEnabled = options != null;
        sex.TextTooltip = look.Sex == 0 ? "Gender: male" : "Gender: female";
        race.IsEnabled = options != null;
        race.IsOn = atelier.Menu == Menu.Race;
        race.TextTooltip = options == null ? "Race" : $"Race: {options.Race}, {options.Tribe}";
        smallIris.IsOn = look.Has(Trait.SmallIris);
        smallIris.IsEnabled = options != null;
        // With a pattern in their fur there are no lips to paint.
        lipstick.IsEnabled = options != null && options.Palettes.ContainsKey(Trait.LipColor);
        lipstick.IsOn = lipstick.IsEnabled && look.Has(Trait.Lipstick);
        wet.IsOn = atelier.Look.IsOn(Toggle.Wet);
        highlights.IsOn = look.Has(Trait.Highlights);
        highlights.IsEnabled = options != null;
    }
}
