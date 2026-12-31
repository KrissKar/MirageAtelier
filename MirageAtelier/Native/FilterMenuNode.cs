using System.Collections.Generic;
using System.Numerics;
using FFXIVClientStructs.FFXIV.Component.GUI;
using KamiToolKit.UI.Nodes;
using KamiToolKit.UI.Nodes.Components;
using KamiToolKit.UI.Nodes.Simplified;
using MirageAtelier.Gear;

namespace MirageAtelier.Native;

/// <summary>
/// The menu of the filter button: only favorites, no duplicates, and the jobs to show gear for, one line
/// per role. Any number of jobs, or none for all.
/// </summary>
public sealed class FilterMenuNode : SlicedNode, IPart
{
    private const float TileSize = 30f;
    private const float Pitch = 33f;
    private const float TabPitch = 30f;
    private const float Inset = PlatePanelNode.Margin + 10f;

    // As wide as the longest line, the eight crafters.
    private const float ContentWidth = 7f * Pitch + TileSize;

    private readonly Atelier atelier;
    private readonly PlatePanelNode panel;
    private readonly PlateTabNode favorites;
    private readonly PlateTabNode duplicates;
    private readonly PlateTabNode allJobs;
    private readonly PlateTabNode currentJob;
    private readonly TextNode note;
    private readonly List<(JobTileNode Node, JobInfo Job)> tiles = [];
    private readonly float jobsEnd;

    public FilterMenuNode(Atelier atelier)
    {
        this.atelier = atelier;
        panel = new PlatePanelNode();
        panel.AttachNode(this);

        const float half = (ContentWidth + PlateTabNode.Overlap) / 2f;
        favorites = Tab("Only favorites", half, 0f, 0f);
        favorites.OnClick = atelier.ToggleOnlyFavorites;
        duplicates = Tab("Hide duplicates", half, half - PlateTabNode.Overlap, 0f);
        duplicates.TextTooltip = "Show only one of the pieces that look exactly the same when worn";
        duplicates.OnClick = atelier.ToggleDuplicates;
        allJobs = Tab("All jobs", half, 0f, TabPitch);
        allJobs.OnClick = () => atelier.SetJobs(0);
        currentJob = Tab("Current job", half, half - PlateTabNode.Overlap, TabPitch);
        currentJob.OnClick = () => atelier.SetJobs(Atelier.Bit(atelier.Look.Job));

        note = Art.Text(new Vector2(Inset, Inset + TabPitch), new Vector2(ContentWidth, 20f), 12, Layout.Ink, AlignmentType.Center);
        note.AttachNode(this);

        var y = Inset + TabPitch * 2f + 2f - Pitch;
        var line = -1;
        var column = 0;
        foreach (var job in atelier.Catalog.Jobs)
        {
            if (job.Line != line)
            {
                line = job.Line;
                y += Pitch;
                column = 0;
            }

            var place = new Vector2(Inset + column * Pitch, y);
            Later(() =>
            {
                var tile = new JobTileNode(job.Icon, TileSize)
                {
                    Position = place,
                    TextTooltip = job.Name,
                    OnClick = () => atelier.ToggleJob(job.Id),
                };
                tile.AttachNode(this);
                tiles.Add((tile, job));
            });
            column++;
        }

        jobsEnd = y + TileSize;
    }

    private PlateTabNode Tab(string text, float width, float x, float y)
    {
        var tab = new PlateTabNode(text, width) { Position = new Vector2(Inset + x, Inset - 3f + y) };
        tab.AttachNode(this);
        return tab;
    }

    public void Refresh()
    {
        var jobs = atelier.Filter.Jobs;
        var hasJobs = atelier.HasJobs;
        favorites.IsOpen = atelier.Filter.OnlyFavorites;
        duplicates.IsOpen = atelier.HideDuplicates;
        allJobs.IsOpen = jobs == 0;
        allJobs.IsVisible = hasJobs;
        currentJob.IsOpen = jobs == Atelier.Bit(atelier.Look.Job);
        currentJob.IsVisible = hasJobs;
        foreach (var (node, job) in tiles)
        {
            node.IsLit = (jobs & Atelier.Bit(job.Id)) != 0;
            node.IsVisible = hasJobs;
        }

        // First the text: the game shows a hidden one again when it changes.
        note.String = atelier.Slot.IsWeapon() ? "Weapons are always for the current job." : "Every job can wear these.";
        note.IsVisible = !hasJobs;

        Size = new Vector2(Inset * 2f + ContentWidth, (hasJobs ? jobsEnd : note.Y + note.Height) + Inset);
        panel.Size = Size;
        Position = new Vector2(HeaderNode.FilterEnd - Width, Layout.Top - PlatePanelNode.Margin - 2f);
    }
}

/// <summary>A job's icon on a dark tile, glowing while it's chosen.</summary>
public sealed class JobTileNode : ButtonBase
{
    // Laid out at this size, then scaled as a whole.
    private const float FullSize = 48f;
    private const float IconSize = 36f;
    private const float GlowSize = 72f;

    private readonly SimpleImageNode glow;

    public JobTileNode(uint iconId, float tileSize)
    {
        var body = new ResNode { Size = new Vector2(FullSize), Scale = new Vector2(tileSize / FullSize) };
        body.AttachNode(this);

        new SimpleNineGridNode
        {
            TexturePath = Art.Parts,
            TextureCoordinates = new Vector2(33f, 65f),
            TextureSize = new Vector2(32f),
            Offsets = new Vector4(8f),
            Size = new Vector2(FullSize),
        }.AttachNode(body);

        new IconImageNode
        {
            IconId = iconId,
            Position = new Vector2((FullSize - IconSize) / 2f),
            Size = new Vector2(IconSize),
        }.AttachNode(body);

        glow = Art.Image(Art.Frames, Art.Glow, new Vector2(72f));
        glow.Position = new Vector2((FullSize - GlowSize) / 2f);
        glow.Size = new Vector2(GlowSize);
        glow.IsVisible = false;
        glow.AttachNode(body);

        LoadTwoPartTimelines(this, body);
        InitializeComponentEvents();
        Size = new Vector2(tileSize);
    }

    public bool IsLit
    {
        set => glow.IsVisible = value;
    }
}
