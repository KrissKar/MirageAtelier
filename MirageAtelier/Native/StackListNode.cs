using System;
using System.Collections.Generic;
using System.Numerics;
using FFXIVClientStructs.FFXIV.Component.GUI;
using KamiToolKit.Core.Enums;
using KamiToolKit.Core.Extensions;
using KamiToolKit.UI.Nodes;
using KamiToolKit.UI.Nodes.Components;

namespace MirageAtelier.Native;

/// <summary>One line of a <see cref="StackListNode{T,TRow}"/>.</summary>
public abstract class RowNode<T> : SlicedNode where T : class
{
    // The mouse wheel gets from what's in the row to the list through these.
    protected RowNode() => AddNodeFlags(NodeFlags.EmitsEvents, NodeFlags.RespondToMouse);

    /// <summary>What it shows.</summary>
    public T? Item { get; private set; }

    public void Show(T item)
    {
        Item = item;
        Fill(item);
    }

    /// <summary>For when something about its item changed.</summary>
    public void Refresh()
    {
        if (Item is { } item) Fill(item);
    }

    protected abstract void Fill(T item);

    /// <summary>It's somewhere else now, so the mouse isn't on it any more.</summary>
    public virtual void Moved() { }
}

/// <summary>
/// A scrolling list that only has nodes for what is in view, and only shows whole rows. Rows can have different
/// heights. While scrolling, a row that stays in view only moves, so just the new ones have something to load.
/// </summary>
public sealed unsafe class StackListNode<T, TRow> : SlicedNode where T : class where TRow : RowNode<T>
{
    /// <summary>What the list keeps free on its right for the scroll bar.</summary>
    public const float BarSpace = 16f;

    private const float BarWidth = 8f;

    private readonly Func<T, float> heightOf;
    private readonly Func<TRow> makeRow;
    private readonly int most;
    private readonly List<TRow> rows = [];
    private readonly List<TRow?> inView = [];
    private readonly ScrollBarNode bar;
    private readonly TextNode message;
    private IReadOnlyList<T> items = [];
    private TRow? unfinished;
    private int first;

    /// <param name="size">How big it is at most. It can be made smaller later.</param>
    /// <param name="smallest">How high a row is at least, which says how many can be in view.</param>
    public StackListNode(Vector2 size, float smallest, Func<T, float> heightOf, Func<TRow> makeRow)
    {
        this.heightOf = heightOf;
        this.makeRow = makeRow;
        most = (int)(size.Y / smallest);

        // The game asks this one about the wheel anywhere on the list.
        AddEvent(AtkEventType.MouseWheel, OnWheel);
        AddNodeFlags(NodeFlags.HasCollision);

        bar = new ScrollBarNode { ScrollSpeed = (int)smallest, HideWhenDisabled = true, OnScrollChanged = OnBar };
        bar.AttachNode(this);
        message = new TextNode
        {
            TextFlags = TextFlags.MultiLine | TextFlags.WordWrap,
            AlignmentType = AlignmentType.Center,
            LineSpacing = 20,
            FontSize = 14,
            TextColor = Layout.Ink,
        };
        message.AttachNode(this);
        Size = size;
        Later(MakeRow);
    }

    private bool MakeRow()
    {
        if (unfinished == null)
        {
            unfinished = makeRow();
            unfinished.IsVisible = false;
            unfinished.AttachNode(this);
            return true;
        }

        if (unfinished.MakeMore()) return true;
        rows.Add(unfinished);
        unfinished = null;
        // It can load its pictures already.
        Place(refresh: false);
        return rows.Count < most;
    }

    /// <summary>What to say when there is nothing in the list.</summary>
    public string Message
    {
        set => message.String = value;
    }

    public IReadOnlyList<T> Items => items;

    /// <summary>The rows in view, from top to bottom.</summary>
    public IReadOnlyList<TRow> InView => inView!;

    /// <summary>The first item in view.</summary>
    public int First => first;

    /// <summary>Called when the list was scrolled: something else can be clicked now.</summary>
    public Action? OnScrolled { get; init; }

    /// <summary>Shows these, from the top or where the list was.</summary>
    public void Show(IReadOnlyList<T> newItems, bool samePlace)
    {
        items = newItems;
        if (!samePlace) first = 0;
        Refresh();
    }

    /// <summary>Call when something about the items changed, also how high one is.</summary>
    public void Refresh()
    {
        message.IsVisible = items.Count == 0;
        var last = LastFirst();
        first = Math.Clamp(first, 0, last);
        bar.UpdateScrollParams((int)Height, (int)(Height + TopOf(last)));
        // Not while it's dragged, where it's between two rows.
        if (At(bar.ScrollPosition) != first) bar.ScrollPosition = TopOf(first);
        Place(refresh: true);
    }

    /// <summary>Scrolls some rows down, or up with less than nothing.</summary>
    public void Scroll(int by)
    {
        var next = Math.Clamp(first + by, 0, LastFirst());
        if (next == first) return;
        bar.ScrollPosition = TopOf(next);
        ScrollTo(next);
    }

    private void OnBar(int position)
    {
        if (At(position) != first) ScrollTo(At(position));
    }

    private void OnWheel(AtkEventListener* listener, AtkEventType type, int param, AtkEvent* atkEvent, AtkEventData* data)
    {
        Scroll(data->IsScrollUp ? -1 : 1);
        atkEvent->SetEventIsHandled();
    }

    private void ScrollTo(int index)
    {
        first = index;
        Place(refresh: false);
        OnScrolled?.Invoke();
    }

    /// <summary>How far down a row would be without scrolling.</summary>
    private float TopOf(int index)
    {
        var top = 0f;
        for (var i = 0; i < index; i++) top += heightOf(items[i]);
        return top;
    }

    /// <summary>The row that is at the top with the scroll bar here.</summary>
    private int At(float position)
    {
        var index = 0;
        for (var end = 0f; index < items.Count; index++)
            if ((end += heightOf(items[index])) > position) break;
        return Math.Clamp(index, 0, LastFirst());
    }

    /// <summary>The first row in view when scrolled to the end, with as many above the last one as fit.</summary>
    private int LastFirst()
    {
        var index = items.Count;
        for (var used = 0f; index > 0; index--)
            if ((used += heightOf(items[index - 1])) > Height) break;
        return Math.Min(index, Math.Max(items.Count - 1, 0));
    }

    /// <param name="refresh">Whether the rows that stay have to look at their item again.</param>
    private void Place(bool refresh)
    {
        inView.Clear();
        var end = 0f;
        while (inView.Count < rows.Count && first + inView.Count < items.Count)
        {
            var item = items[first + inView.Count];
            end += heightOf(item);
            if (end > Height) break;
            // One that has it already keeps it.
            inView.Add(rows.Find(row => ReferenceEquals(row.Item, item)));
        }

        var y = 0f;
        var free = 0;
        for (var i = 0; i < inView.Count; i++)
        {
            var item = items[first + i];
            var isNew = inView[i] == null;
            if (isNew)
            {
                while (inView.Contains(rows[free])) free++;
                inView[i] = rows[free];
            }

            var row = inView[i]!;
            var place = new Vector2(0f, y);
            if (row.Position != place)
            {
                row.Position = place;
                row.Moved();
            }

            row.Size = new Vector2(Width - BarSpace, heightOf(item));
            row.IsVisible = true;
            if (isNew) row.Show(item);
            else if (refresh) row.Refresh();
            y += row.Height;
        }

        foreach (var row in rows)
            if (!inView.Contains(row)) row.IsVisible = false;
    }

    protected override void OnSizeChanged()
    {
        base.OnSizeChanged();
        bar.Position = new Vector2(Width - BarWidth, 0f);
        bar.Size = new Vector2(BarWidth, Height);
        message.Size = new Vector2(Width - BarWidth, Height);
    }
}
