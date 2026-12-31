using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Numerics;
using System.Text;
using System.Threading;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;

namespace MirageAtelier.Sources;

/// <summary>
/// Reads who stands where and where the fates are from the territories' planevent.lgb, the file with everything
/// that's placed there for events. Only the few things that are needed: the whole file is far more than that.
/// </summary>
internal static class EventFile
{
    // Kinds of objects, in the game's numbers.
    public const int Npc = 8;
    public const int Fate = 49;

    // Up to the first group: "LGB1", the file's size, the number of parts, then the part's own header.
    private const int HeaderSize = 12;
    private const int GroupHeaderSize = 24;

    /// <summary>
    /// All of them, from a few hundred small files. An NPC's number is its row in the ENpcBase sheet, a fate's is
    /// the location in its row of the Fate sheet.
    /// </summary>
    public static IEnumerable<(int Kind, uint Number, Place Place)> ReadAll(IDataManager data, CancellationToken stop)
    {
        var seen = new HashSet<string>();
        foreach (var territory in data.GetExcelSheet<TerritoryType>())
        {
            stop.ThrowIfCancellationRequested();
            if (PathOf(territory.Bg.ExtractText()) is not { } path || !seen.Add(path) || data.GetFile(path) is not { } file) continue;
            foreach (var (kind, number, position) in Read(file.Data)) yield return (kind, number, new Place(territory.RowId, territory.Map.RowId, position));
        }
    }

    /// <summary>
    /// The path of the file, from the TerritoryType's Bg ("ffxiv/sea_s1/twn/s1t1/level/s1t1"), or null when the
    /// territory has none.
    /// </summary>
    private static string? PathOf(string bg)
    {
        var end = bg.LastIndexOf("/level/", StringComparison.Ordinal);
        return end < 0 ? null : $"bg/{bg[..end]}/level/planevent.lgb";
    }

    /// <summary>What's in one file, without what is only there for a seasonal event.</summary>
    private static IEnumerable<(int Kind, uint Number, Vector3 Position)> Read(byte[] file)
    {
        if (file.Length < HeaderSize + GroupHeaderSize || Encoding.ASCII.GetString(file, 0, 4) != "LGB1") yield break;

        int Int(int at) => BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(at));
        float Float(int at) => BinaryPrimitives.ReadSingleLittleEndian(file.AsSpan(at));

        const int layers = HeaderSize + GroupHeaderSize;
        var count = Int(layers - 4);
        for (var i = 0; i < count; i++)
        {
            var layer = layers + Int(layers + i * 4);
            var festival = BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(layer + 24));
            if (festival != 0) continue;

            var objects = layer + Int(layer + 8);
            var objectCount = Int(layer + 12);
            for (var j = 0; j < objectCount; j++)
            {
                // Its kind, number and name, then where it is, how it's turned and how big, then what it is.
                var found = objects + Int(objects + j * 4);
                var kind = Int(found);
                if (kind is not (Npc or Fate)) continue;
                yield return (kind, (uint)Int(found + (kind == Npc ? 48 : 4)), new Vector3(Float(found + 12), Float(found + 16), Float(found + 20)));
            }
        }
    }
}
