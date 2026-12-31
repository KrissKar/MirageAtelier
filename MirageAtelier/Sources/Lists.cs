using System.Collections.Generic;
using System.IO;

namespace MirageAtelier.Sources;

/// <summary>
/// The lists in the Data folder: what the game's own files don't say, such as what drops where. They come from
/// LuminaSupplemental (github.com/Critical-Impact/LuminaSupplemental, GPL-3.0) as they are, so newer ones can
/// simply replace them after a patch.
/// </summary>
internal static class Lists
{
    /// <summary>The lines of a list, cut into their columns, without the first one that names them.</summary>
    public static IEnumerable<string[]> Read(string name)
    {
        using var file = typeof(Lists).Assembly.GetManifestResourceStream($"MirageAtelier.Data.{name}.csv")
                         ?? throw new FileNotFoundException($"The list {name} is missing.");
        using var reader = new StreamReader(file);
        reader.ReadLine();
        while (reader.ReadLine() is { } line)
            if (line.Length > 0) yield return line.Split(',');
    }
}
