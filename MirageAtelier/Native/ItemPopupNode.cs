using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Dalamud.Game.Text;
using FFXIVClientStructs.FFXIV.Component.GUI;
using KamiToolKit.UI.Nodes;
using KamiToolKit.UI.Nodes.Simplified;
using MirageAtelier.Gear;
using MirageAtelier.Sources;

namespace MirageAtelier.Native;

/// <summary>
/// All about a piece of gear, at the cursor while the mouse is on it: what it is, what it costs on the market and
/// where it's from. It looks like the one the game has for the pieces on a glamour plate. Once it's
/// kept open, its links work.
/// </summary>
public sealed class ItemPopupNode : SlicedNode, IPart
{
    public const float PopupWidth = 376f;

    /// <summary>What's on the right ends here, so it stays out of the corners' ornaments.</summary>
    public const float RightEdge = 22f;

    // As in the game's own.
    private const float Edge = 17f;
    private const float LineHeight = 17f;
    private const float NameX = 62f;
    private const float NameY = 22f;

    // The frame, with the empty space in its art.
    private const float FrameWidth = 14f;

    // From the tip of the cursor to the popup: past the arrow, or on its other side.
    private const float PastCursor = 20f;
    private const float BeforeCursor = 6f;
    private const float UnderCursor = 8f;

    /// <summary>How many pictures it loads in one frame. All at once can be felt.</summary>
    private const int IconsAtOnce = 3;

    private const int MostRows = 16;
    private const float MostRowsHeight = 420f;
    private const int DeepestRow = 3;

    /// <summary>How long the mouse stays on a piece before its price is looked up.</summary>
    private const long AskAfterMs = 250;

    private readonly Atelier atelier;
    private readonly IItemGuide guide;
    private readonly ItemFrameNode frame = new();
    private readonly CollisionNode clicks;
    private readonly IconImageNode icon;
    private readonly DyeCirclesNode dyes;
    private readonly SteadyTextNode name;
    private readonly SteadyTextNode englishName;
    private readonly SteadyTextNode kind;
    private readonly SteadyTextNode dyeNames;
    private readonly SimpleNineGridNode bar;
    private readonly SteadyTextNode itemLevel;
    private readonly SteadyTextNode jobs;
    private readonly SteadyTextNode level;
    private readonly SimpleNineGridNode[] lines = new SimpleNineGridNode[2];
    private readonly IconImageNode coin;
    private readonly SimpleImageNode padlock;
    private readonly SteadyTextNode marketLabel;
    private readonly SteadyTextNode price;
    private readonly SteadyTextNode hint;
    private readonly SourceRowNode[] rows = new SourceRowNode[MostRows];

    private Pointed? shown;
    private long shownSince;
    private int guideVersion;
    private Market? market;
    private bool isKept;

    public ItemPopupNode(Atelier atelier, IItemGuide guide)
    {
        this.atelier = atelier;
        this.guide = guide;

        clicks = new CollisionNode();
        clicks.AddEvent(AtkEventType.MouseClick, () => { });
        clicks.IsVisible = false;
        clicks.AttachNode(this);

        frame.AttachNode(this);

        icon = new IconImageNode { Position = new Vector2(17f, 21f), Size = new Vector2(40f) };
        icon.AttachNode(this);
        var rim = Art.Image(Art.PlateSlots, Art.PlateFrame, new Vector2(48f));
        rim.Position = new Vector2(13f, 18f);
        rim.AttachNode(this);
        dyes = new DyeCirclesNode { Position = new Vector2(42f, 16f) };
        dyes.AttachNode(this);

        name = Text(new Vector2(NameX, NameY), new Vector2(PopupWidth - NameX - Edge, 20f), 14, TooltipInk.White);
        englishName = Text(new Vector2(NameX, 42f), new Vector2(PopupWidth - NameX - Edge, LineHeight), 12, TooltipInk.Quiet);
        kind = Text(new Vector2(Edge, 64f), new Vector2(120f, LineHeight), 12, TooltipInk.Body);
        dyeNames = Text(new Vector2(140f, 64f), new Vector2(PopupWidth - 140f - RightEdge, LineHeight), 12, TooltipInk.Quiet, AlignmentType.Right);

        bar = new SimpleNineGridNode
        {
            TexturePath = Art.ItemDetail,
            TextureCoordinates = Art.DarkBar,
            TextureSize = new Vector2(6f, 14f),
            Offsets = new Vector4(4f, 4f, 2f, 2f),
            Position = new Vector2(12f, 85f),
            Size = new Vector2(PopupWidth - 24f, 12f),
            MultiplyColor = new Vector3(0.5f),
        };
        bar.AttachNode(this);
        itemLevel = Text(new Vector2(Edge, 82.5f), new Vector2(PopupWidth - Edge * 2f, LineHeight), 12, TooltipInk.White);
        itemLevel.FontType = FontType.MiedingerMed;
        jobs = Text(new Vector2(Edge, 100f), new Vector2(PopupWidth - Edge * 2f, LineHeight), 12, TooltipInk.Body);
        jobs.TextFlags = TextFlags.Edge | TextFlags.MultiLine;
        jobs.LineSpacing = (uint)LineHeight;
        jobs.AlignmentType = AlignmentType.TopLeft;
        level = Text(new Vector2(Edge, 0f), new Vector2(PopupWidth - Edge * 2f, LineHeight), 12, TooltipInk.Quiet);

        for (var i = 0; i < lines.Length; i++)
        {
            lines[i] = new HorizontalLineNode { X = 15f, Size = new Vector2(PopupWidth - 30f, 4f) };
            lines[i].AttachNode(this);
        }

        coin = new IconImageNode { X = 14f, Size = new Vector2(24f), IconId = Art.GilIcon };
        coin.AttachNode(this);
        padlock = Art.Image(Art.ItemDetail, Art.Padlock, new Vector2(16f));
        padlock.X = 19f;
        padlock.AttachNode(this);
        marketLabel = Text(new Vector2(42f, 0f), new Vector2(100f, LineHeight), 12, TooltipInk.Label);
        price = Text(new Vector2(120f, 0f), new Vector2(PopupWidth - 120f - RightEdge, LineHeight), 14, TooltipInk.White, AlignmentType.Right);
        price.TextFlags = TextFlags.Edge;

        // Under it, on whatever is there.
        hint = Text(Vector2.Zero, new Vector2(PopupWidth, LineHeight), 12, TooltipInk.White, AlignmentType.Top);
        hint.TextOutlineColor = TooltipInk.Vector(TooltipInk.Black);
        hint.TextFlags = TextFlags.Edge | TextFlags.MultiLine;
        hint.LineSpacing = (uint)LineHeight;

        for (var i = 0; i < rows.Length; i++)
        {
            var row = i;
            Later(() =>
            {
                rows[row] = new SourceRowNode(guide.Open);
                rows[row].AttachNode(this);
            });
        }
    }

    private SteadyTextNode Text(Vector2 position, Vector2 size, uint fontSize, uint color, AlignmentType alignment = AlignmentType.Left)
    {
        var node = OutlinedText(position, size, fontSize, color, alignment);
        node.AttachNode(this);
        return node;
    }

    internal static SteadyTextNode OutlinedText(Vector2 position, Vector2 size, uint fontSize, uint color, AlignmentType alignment = AlignmentType.Left)
    {
        return new SteadyTextNode
        {
            TextFlags = TextFlags.Edge | TextFlags.Ellipsis,
            FontSize = fontSize,
            TextColor = TooltipInk.Vector(color),
            TextOutlineColor = TooltipInk.Vector(TooltipInk.Outline),
            AlignmentType = alignment,
            Position = position,
            Size = size,
        };
    }

    /// <summary>All of it that takes clicks, or null while it takes none.</summary>
    public CollisionNode? Clicks => isKept ? clicks : null;

    /// <param name="pointed">What it's about.</param>
    /// <param name="keep">It stays where it is and can be clicked.</param>
    public void Show(Pointed pointed, bool keep)
    {
        if (shown?.Piece != pointed.Piece)
        {
            var start = Stopwatch.GetTimestamp();
            shownSince = Environment.TickCount64;
            Fill(pointed.Piece);
            guide.Filled(Stopwatch.GetElapsedTime(start));
        }

        shown = pointed;
        isKept = keep;
        clicks.IsVisible = keep;
        foreach (var row in rows) row.CanBeClicked = keep;

        var text = keep ? "Click anywhere else to close it" : pointed.RightClickIsTaken ? "Shift + right-click: keep it open" : "Right-click: keep it open";
        if (keep || pointed.Hint == null) hint.Show(text, new Vector2(PopupWidth, LineHeight));
        else hint.Show(pointed.Hint + text, new Vector2(PopupWidth, LineHeight * 2f), () => Art.Lines(pointed.Hint, text));
    }

    /// <summary>
    /// Goes to the cursor: under it and to its right, or to its left where there's no room for that. It never
    /// leaves the screen.
    /// </summary>
    /// <param name="mouse">Where the cursor is, as seen from the window.</param>
    /// <param name="room">The part of the screen it can use, as seen from the window.</param>
    public void Follow(Vector2 mouse, (Vector2 From, Vector2 To) room)
    {
        var x = mouse.X + PastCursor;
        if (x + Width > room.To.X && mouse.X - BeforeCursor - Width >= room.From.X) x = mouse.X - BeforeCursor - Width;
        var last = room.To - new Vector2(Width, Height + hint.Height);
        var place = Vector2.Max(room.From, Vector2.Min(new Vector2(x, mouse.Y + UnderCursor), last));
        if (Position != place) Position = place;
    }

    // ---------------------------------------------------------------------------------------- what's in it

    private void Fill(Piece piece)
    {
        var item = piece.Item;
        icon.IconId = item.Icon;
        dyes.Show(atelier.Catalog, piece);

        var hasEnglish = item.EnglishName != item.Name;
        name.TextColor = TooltipInk.Vector(TooltipInk.Of(item.Rarity));
        name.Show(item.Name);
        name.Y = hasEnglish ? NameY : 31f;
        englishName.Show(hasEnglish ? item.EnglishName : string.Empty);
        kind.Show(item.Kind);
        dyeNames.Show(string.Join(", ", new[] { piece.ShownDye(0), piece.ShownDye(1) }.Select(dye => atelier.Catalog.Dye(dye)?.Name).OfType<string>()));

        // Facewear has no level and no jobs.
        var hasLevel = item.ItemLevel > 0;
        var y = 86f;
        if (hasLevel)
        {
            var wrapped = Wrap(item.JobsText);
            itemLevel.Show($"ITEM LEVEL {item.ItemLevel}");
            jobs.Show(item.JobsText, new Vector2(PopupWidth - Edge * 2f, wrapped.Length * LineHeight), () => Art.Lines(wrapped));
            level.Show(guide.LevelText(item.EquipLevel));
            level.Y = jobs.Y + jobs.Height;
            y = level.Y + LineHeight + 4f;
        }

        // After the texts: the game shows one again when it changes.
        bar.IsVisible = itemLevel.IsVisible = jobs.IsVisible = level.IsVisible = hasLevel;

        lines[0].Y = y;
        coin.Y = y + 4f;
        padlock.Y = y + 8f;
        marketLabel.Y = y + 7f;
        price.Y = y + 7f;
        lines[1].Y = y + 31f;
        coin.IsVisible = item.IsOnMarket;
        padlock.IsVisible = !item.IsOnMarket;
        marketLabel.TextColor = TooltipInk.Vector(item.IsOnMarket ? TooltipInk.Label : TooltipInk.Warning);
        marketLabel.Show(item.IsOnMarket ? "Market" : "Untradable");
        market = null;
        ShowPrice(item);
        price.IsVisible = item.IsOnMarket;
        ShowSources(item);
    }

    private readonly Dictionary<string, string[]> wrappedJobs = [];

    /// <summary>The jobs in as many lines as they need. The game wraps text by itself, but doesn't say into how many.</summary>
    private string[] Wrap(string text)
    {
        if (wrappedJobs.TryGetValue(text, out var known)) return known;

        var done = new List<string>();
        var line = string.Empty;
        foreach (var word in text.Split(' '))
        {
            var longer = line.Length == 0 ? word : $"{line} {word}";
            if (line.Length > 0 && jobs.GetTextDrawSize(longer, false).X > jobs.Width)
            {
                done.Add(line);
                line = word;
            }
            else
            {
                line = longer;
            }
        }

        done.Add(line);
        return wrappedJobs[text] = [.. done];
    }

    private void ShowPrice(GearItem item)
    {
        if (!item.IsOnMarket) return;
        var now = guide.PriceOf(item.Origin, ask: Environment.TickCount64 - shownSince >= AskAfterMs);
        if (market == now) return;
        market = now;

        var isForSale = now.State == MarketState.ForSale;
        var quiet = now.State switch
        {
            MarketState.ForSale => now.World.Length > 0 ? $"({now.World}) " : string.Empty,
            MarketState.Waiting => "...",
            MarketState.NotForSale => "None for sale",
            _ => "Universalis doesn't answer",
        };
        var gil = isForSale ? now.Gil.ToString("N0", CultureInfo.InvariantCulture) + SeIconChar.Gil.ToIconString() : string.Empty;
        price.Show(quiet + gil, () => Art.TwoColors(quiet, TooltipInk.Quiet, gil, TooltipInk.White));
    }

    private void ShowSources(GearItem item)
    {
        guideVersion = guide.Version;
        var all = new List<(Source Source, int Depth)>();
        void Add(Source source, int depth)
        {
            all.Add((source, depth));
            foreach (var need in source.Needs) Add(need, depth + 1);
        }

        foreach (var source in guide.SourcesOf(item.Origin) ?? [new Source(0, "Still reading the game's files...")]) Add(source, 0);
        Shorten(all);

        // The middle of the last row at every depth, or the end of the one before it: where the next branch starts.
        var branches = new float[DeepestRow + 2];
        var y = lines[1].Y + 7f;
        for (var i = 0; i < rows.Length; i++)
        {
            rows[i].IsVisible = i < all.Count;
            if (i >= all.Count) continue;

            var (source, depth) = all[i];
            var height = SourceRowNode.HeightOf(source);
            var middle = y + height / 2f;
            rows[i].Y = y;
            rows[i].Show(source, depth, middle - branches[depth]);
            branches[depth] = middle;
            y += height;
            branches[depth + 1] = y - 1f;
        }

        Size = new Vector2(PopupWidth, y + FrameWidth + 7f);
        frame.Size = Size;
        clicks.Size = Size;
        hint.Y = Height - 2f;
    }

    /// <summary>Leaves out what doesn't fit, and says how much that is.</summary>
    private static void Shorten(List<(Source Source, int Depth)> all)
    {
        all.RemoveAll(row => row.Depth > DeepestRow);
        var fits = 0;
        var height = 0f;
        while (fits < all.Count && fits < MostRows)
        {
            height += SourceRowNode.HeightOf(all[fits].Source);
            if (height > MostRowsHeight) break;
            fits++;
        }

        if (fits == all.Count) return;
        // The last row makes place for this one.
        var more = all.Count - fits + 1;
        all.RemoveRange(fits - 1, more);
        all.Add((new Source(0, $"and {more} more"), 0));
    }

    /// <summary>What it shows only changes with the piece it's about, see <see cref="Show"/>.</summary>
    public void Refresh() { }

    public void OnFrame()
    {
        if (shown is not { } pointed) return;
        LoadIcons();
        ShowPrice(pointed.Piece.Item);
        if (guideVersion == guide.Version) return;

        // It knows more now, such as where a shopkeeper stands.
        ShowSources(pointed.Piece.Item);
        Show(pointed, isKept);
    }

    private void LoadIcons()
    {
        var loaded = 0;
        foreach (var row in rows)
            if (row.LoadIcon() && ++loaded == IconsAtOnce) return;
    }

    /// <summary>So that it starts with the current state when it opens again.</summary>
    public void Leave() => shown = null;
}

/// <summary>
/// The brown frame with the ornate corners that the game has around the pieces on a glamour plate, in the same
/// parts and sizes as in the game's layout file.
/// </summary>
public sealed class ItemFrameNode : NineGridNode
{
    // The game's own spelling.
    private const string Corner = "ui/uld/BoxItemDatail_Bg.tex";
    private const string Side = "ui/uld/BoxItemDatail_BgH.tex";
    private const string TopAndBottom = "ui/uld/BoxItemDatail_BgV.tex";
    private const string Middle = "ui/uld/BoxItemDatail_BgHV.tex";

    public ItemFrameNode()
    {
        // Row by row, from the top left.
        AddPart(Corner, new Vector2(0f, 0f), new Vector2(64f, 64f));
        AddPart(TopAndBottom, new Vector2(0f, 0f), new Vector2(32f, 64f));
        AddPart(Corner, new Vector2(64f, 0f), new Vector2(64f, 64f));
        AddPart(Side, new Vector2(0f, 0f), new Vector2(64f, 32f));
        AddPart(Middle, new Vector2(0f, 0f), new Vector2(32f, 32f));
        AddPart(Side, new Vector2(64f, 0f), new Vector2(64f, 32f));
        AddPart(Corner, new Vector2(0f, 64f), new Vector2(64f, 64f));
        AddPart(TopAndBottom, new Vector2(0f, 64f), new Vector2(32f, 64f));
        AddPart(Corner, new Vector2(64f, 64f), new Vector2(64f, 64f));
        Offsets = new Vector4(32f);
        PartsRenderType = 19;
    }
}

/// <summary>
/// The colours of the text on the brown frame (0xRRGGBB). They're always the same, because the frame is too,
/// whichever theme the game has.
/// </summary>
internal static class TooltipInk
{
    public const uint White = 0xFFFFFF;
    public const uint Black = 0x000000;
    public const uint Quiet = 0xA0A0A0;
    public const uint Outline = 0x1C0F08;
    public const uint Body = 0xEEE1C5;
    public const uint Label = 0xC3BCA5;
    public const uint Warning = 0xE9624C;
    public const uint Marker = 0xF3CC64;

    /// <summary>What a name looks like: white for common things, then green, blue and purple, and pink.</summary>
    public static uint Of(byte rarity) => rarity switch
    {
        2 => 0xC0FFC0,
        3 => 0x5990FF,
        4 => 0xB38CFF,
        7 => 0xFA89B6,
        _ => 0xF3F3F3,
    };

    public static Vector4 Vector(uint color) => new(((color >> 16) & 0xFF) / 255f, ((color >> 8) & 0xFF) / 255f, (color & 0xFF) / 255f, 1f);
}
