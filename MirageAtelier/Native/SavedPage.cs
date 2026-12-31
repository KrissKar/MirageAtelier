using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using KamiToolKit.UI.Nodes.Components;
using MirageAtelier.Outfits;

namespace MirageAtelier.Native;

/// <summary>The saved outfits.</summary>
public sealed class OutfitsPage(Atelier atelier) : SavedPage<Outfit, OutfitRowNode>(atelier, atelier.Outfits, () => new OutfitRowNode(atelier),
    "No outfits yet.\nDress up, then save it with the button at the top right.", OutfitRowNode.NameX, outfit => OutfitRowNode.HeightOf(atelier, outfit));

/// <summary>The saved characters.</summary>
public sealed class CharactersPage(Atelier atelier) : SavedPage<CharacterPreset, CharacterRowNode>(atelier, atelier.Characters, () => new CharacterRowNode(atelier),
    "No characters yet.\nChange how you look, then save it with the button at the top right.", CharacterRowNode.NameX, _ => CharacterRowNode.RowHeight);

/// <summary>What both lists of saved things share.</summary>
public abstract class SavedPage : SlicedNode
{
    private const float TabWidth = 110f;

    /// <summary>Where the list starts, under the two tabs.</summary>
    public const float ListY = Layout.Top + 31f;

    protected SavedPage(Atelier atelier, Page page)
    {
        (string Name, Page Page)[] tabs = [("Outfits", Page.Outfits), ("Characters", Page.Characters)];
        for (var i = 0; i < tabs.Length; i++)
        {
            var tab = tabs[i];
            new PlateTabNode(tab.Name, TabWidth)
            {
                Position = new Vector2(Layout.AreaX + 2f + i * (TabWidth - PlateTabNode.Overlap), Layout.Top),
                IsOpen = tab.Page == page,
                OnClick = () => atelier.Open(tab.Page),
            }.AttachNode(this);
        }
    }
}

/// <summary>A list of what you saved, newest first. A name is typed right where it stands.</summary>
public abstract class SavedPage<T, TRow> : SavedPage, IPart
    where T : SavedItem
    where TRow : SavedRowNode<T>
{
    private const float DoneWidth = 60f;

    private readonly Atelier atelier;
    private readonly Store<T> store;
    private readonly StackListNode<T, TRow> list;
    private readonly TextInputNode newName;
    private readonly TextButtonNode nameDone;
    private readonly float nameX;
    private List<T>? shown;
    private T? naming;

    /// <param name="message">What to say when there is nothing yet.</param>
    /// <param name="nameX">Where the names start in the rows.</param>
    /// <param name="heightOf">How high the row of one is.</param>
    protected SavedPage(Atelier atelier, Store<T> store, Func<TRow> makeRow, string message, float nameX, Func<T, float> heightOf)
        : base(atelier, typeof(T) == typeof(Outfit) ? Page.Outfits : Page.Characters)
    {
        this.atelier = atelier;
        this.store = store;
        this.nameX = nameX - 4f;
        var size = new Vector2(Layout.AreaWidth, Layout.Top + Layout.AreaHeight - ListY);
        list = new StackListNode<T, TRow>(size, SavedRowNode<T>.RowHeight, heightOf, makeRow)
        {
            Position = new Vector2(Layout.AreaX, ListY),
            Message = message,
            OnScrolled = atelier.Moved,
        };
        list.AttachNode(this);
        // So that the rows can load their pictures as they are made.
        Later(Refresh);
        Later(list.MakeMore);

        // One for the whole page, laid over the row it belongs to.
        newName = new TextInputNode
        {
            Size = new Vector2(SavedRowNode<T>.UseX - 6f - DoneWidth - this.nameX, 28f),
            MaxCharacters = 60,
            PlaceholderString = "Name",
            OnInputReceived = text => atelier.TypeName(text.ExtractText()),
            OnInputComplete = _ => atelier.FinishRename(),
            OnEscapeEntered = atelier.CancelRename,
        };
        newName.AttachNode(this);

        nameDone = new TextButtonNode
        {
            Size = new Vector2(DoneWidth, 28f),
            String = "OK",
            OnClick = atelier.FinishRename,
        };
        nameDone.AttachNode(this);
    }

    public void Refresh()
    {
        var saved = store.All;
        if (shown == null || !shown.SequenceEqual(saved))
        {
            // A new one goes on top, so show the top. After deleting one, stay in place.
            var samePlace = shown != null && saved.Count < shown.Count;
            shown = saved.ToList();
            list.Show(shown, samePlace);
        }
        else
        {
            list.Refresh();
        }

        ShowNaming();
    }

    private void ShowNaming()
    {
        var item = atelier.Renaming as T;
        newName.IsVisible = item != null;
        nameDone.IsVisible = item != null;
        OnFrame();

        if (item != null && item != naming)
        {
            // Ready to type, with the old name selected.
            newName.SetValueSilent(atelier.NewName);
            newName.SetFocus();
        }
        else if (item == null && naming != null)
        {
            // Give the keyboard back to the game.
            newName.ClearFocus();
        }

        naming = item;
    }

    /// <summary>The name box moves with its row while the list scrolls. Out of view, the name is done.</summary>
    public void OnFrame()
    {
        if (atelier.Renaming is not T item) return;
        if (list.InView.FirstOrDefault(r => r.Item == item) is not { } row)
        {
            atelier.FinishRename();
            return;
        }

        var place = list.Position + row.Position + new Vector2(nameX, 4f);
        if (newName.Position == place) return;
        newName.Position = place;
        nameDone.Position = place + new Vector2(newName.Width + 4f, 0f);
    }

    public Pointed? PointedAt
    {
        get
        {
            foreach (var row in list.InView)
                if (row.IsVisible && row.PointedAt is { } pointed) return pointed;
            return null;
        }
    }

    /// <summary>The name is kept by then, but the box still has the keyboard.</summary>
    public void Leave()
    {
        if (naming == null) return;
        naming = null;
        newName.ClearFocus();
    }
}
