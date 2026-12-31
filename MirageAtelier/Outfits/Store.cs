using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace MirageAtelier.Outfits;

/// <summary>
/// Everything saved of one kind, one small file each in a folder of its own, so a damaged file costs one
/// outfit and not the whole wardrobe.
/// </summary>
public abstract class Store<T> where T : SavedItem
{
    private static readonly JsonSerializerSettings Json = new()
    {
        Formatting = Formatting.Indented,
        Converters = { new StringEnumConverter() },
    };

    private readonly string folder;
    private readonly string kind;
    private readonly Action<Exception, string> onError;
    private readonly List<T> items = [];

    /// <summary>Newest first.</summary>
    public IReadOnlyList<T> All => items;

    /// <param name="kind">What one of them is called. The first name they get is made of it: "Outfit 1".</param>
    protected Store(string folder, string kind, Action<Exception, string> onError)
    {
        this.folder = folder;
        this.kind = kind;
        this.onError = onError;
        Load();
    }

    private void Load()
    {
        if (!Directory.Exists(folder)) return;
        foreach (var file in Directory.GetFiles(folder, "*.json"))
        {
            try
            {
                if (JsonConvert.DeserializeObject<T>(File.ReadAllText(file), Json) is { } item) items.Add(item);
            }
            catch (Exception ex)
            {
                onError(ex, $"Could not read {Path.GetFileName(file)}");
            }
        }

        items.Sort((a, b) => b.Saved.CompareTo(a.Saved));
    }

    public T? Find(Guid id) => items.Find(i => i.Id == id);

    protected T Insert(T item)
    {
        items.Insert(0, item);
        Write(item);
        return item;
    }

    public void Rename(T item, string name)
    {
        item.Name = name;
        Write(item);
    }

    public void Delete(T item)
    {
        items.Remove(item);
        try
        {
            File.Delete(FileOf(item));
        }
        catch (Exception ex)
        {
            onError(ex, $"Could not delete {item.Name}");
        }
    }

    /// <summary>A name that isn't taken yet, for the save box.</summary>
    public string SuggestName()
    {
        for (var i = items.Count + 1; ; i++)
        {
            var name = $"{kind} {i}";
            if (items.All(o => o.Name != name)) return name;
        }
    }

    private string FileOf(T item) => Path.Combine(folder, item.Id + ".json");

    // Written next to the old file and then swapped in, so a crash can't leave half of one.
    protected void Write(T item)
    {
        try
        {
            Directory.CreateDirectory(folder);
            var file = FileOf(item);
            File.WriteAllText(file + ".tmp", JsonConvert.SerializeObject(item, Json));
            File.Move(file + ".tmp", file, overwrite: true);
        }
        catch (Exception ex)
        {
            onError(ex, $"Could not save {item.Name}");
        }
    }
}
