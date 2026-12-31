using System.Numerics;
using MirageAtelier.Outfits;

namespace MirageAtelier.Native;

/// <summary>A saved character, and what they look like.</summary>
public sealed class CharacterRowNode : SavedRowNode<CharacterPreset>
{
    public const float NameX = 12f;

    private readonly AppearanceStripNode strip = new(RowWidth - IconsX - 4f, IconSize, IconPitch) { Position = new Vector2(IconsX, IconsY) };

    public CharacterRowNode(Atelier atelier) : base(atelier, NameX, 174f, "Apply", "Replace with the look shown now") => Later(() => strip.AttachNode(this));

    protected override void Use(CharacterPreset preset) => Atelier.Wear(preset);

    protected override void Replace(CharacterPreset preset) => Atelier.Update(preset);

    protected override void Delete(CharacterPreset preset) => Atelier.Delete(preset);

    protected override string AskDelete(CharacterPreset preset) => Atelier.UsesOf(preset) switch
    {
        1 => "1 outfit uses it. Delete?",
        > 1 and var count => $"{count} outfits use it. Delete?",
        _ => "Delete this character?",
    };

    protected override void Fill(CharacterPreset preset)
    {
        base.Fill(preset);
        strip.Show(preset.Appearance, Atelier.Bodies.For(preset.Appearance));
    }
}
