using System.Numerics;
using KamiToolKit.UI.Nodes.Simplified;
using MirageAtelier.Body;

namespace MirageAtelier.Native;

/// <summary>A row of hairstyles, faces, tails or face paints. As big as the gear's.</summary>
public sealed class ChoiceRowNode : TileRowNode<Choice, ChoiceTileNode>
{
    private readonly Atelier atelier;

    public ChoiceRowNode(Atelier atelier) : base(_ => new ChoiceTileNode())
    {
        this.atelier = atelier;
        Later(() =>
        {
            for (var i = 0; i < Tiles.Length; i++)
            {
                var column = i;
                Tiles[i].OnClick = () => Choose(column);
            }
        });
    }

    protected override void Fill(TileRow<Choice> row)
    {
        if (atelier.Body is not { } options) return;

        var now = atelier.Look.Appearance[atelier.Trait];
        for (var i = 0; i < Tiles.Length; i++)
        {
            if (row[i] is { } choice) Tiles[i].Show(choice, options.NameOf(atelier.Trait), choice.Value == now);
            else Tiles[i].Hide();
        }
    }

    private void Choose(int column)
    {
        if (Item?[column] is { } choice) atelier.Choose(atelier.Trait, choice.Value);
    }
}

/// <summary>One picture. The one the character has glows.</summary>
public sealed class ChoiceTileNode : GearTileNode
{
    private readonly SimpleImageNode none;

    public ChoiceTileNode() : base(Layout.TileSize, hasDyes: false)
    {
        TextTooltip = Art.TooltipLater;
        // For "no face paint": a line through an empty tile.
        none = Art.Image(Art.DyeSquares, Art.NoDye, new Vector2(Art.SquareArt));
        none.Position = new Vector2(4f, 3f);
        none.MultiplyColor = new Vector3(0.45f);
        none.IsVisible = false;
        none.AttachNode(Body);
    }

    public void Show(Choice choice, string name, bool chosen)
    {
        IsVisible = true;
        IsLit = chosen;
        Picture.ShowIcon(choice.Icon);
        none.IsVisible = choice.Icon == 0;
        TooltipText = choice.Icon == 0 ? "None" : $"{name} {choice.Value}";
    }

    private string TooltipText { get; set; } = string.Empty;

    public override void ShowTooltip()
    {
        TextTooltip = TooltipText;
        base.ShowTooltip();
    }
}
