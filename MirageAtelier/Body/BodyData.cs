using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using Dalamud.Game;
using Dalamud.Plugin.Services;
using Lumina.Excel;
using Lumina.Excel.Sheets;

namespace MirageAtelier.Body;

/// <summary>
/// Reads what every tribe and sex can choose from, from the game's own character creation, so new
/// hairstyles show up by themselves after a patch. Thanks to Ottermandias, whose Glamourer shows where
/// it all is.
/// </summary>
public static class BodyData
{
    /// <summary>The colours aren't in a sheet but in this file.</summary>
    public const string ColorFile = "chara/xls/charamake/human.cmp";

    private const int Tribes = 16;
    private const byte Hrothgar = 7;

    /// <summary>The one picture that isn't in the sheets.</summary>
    private const uint LegacyTattooIcon = 137905;

    /// <param name="colors">What's in <see cref="ColorFile"/>.</param>
    /// <param name="iconExists">The sheets already have hairstyles that aren't in the game yet.</param>
    public static BodyCatalog Load(IDataManager data, byte[]? colors, Func<uint, bool> iconExists)
    {
        var rows = data.GetExcelSheet<CharaMakeType>();
        var names = data.GetExcelSheet<Lobby>(ClientLanguage.English);
        var hair = data.GetExcelSheet<RawRow>(name: "HairMakeType");
        var pictures = data.GetExcelSheet<CharaMakeCustomize>();
        var file = new Colors(colors);

        var all = new Dictionary<(byte, byte), BodyOptions>();
        for (byte tribe = 1; tribe <= Tribes; tribe++)
        {
            for (byte sex = 0; sex <= 1; sex++)
            {
                var row = (uint)((tribe - 1) * 2 + sex);
                all[(tribe, sex)] = Read(data, rows.GetRow(row), hair.GetRow(row), names, pictures, file, tribe, sex, iconExists);
            }
        }

        return new BodyCatalog(all);
    }

    private static BodyOptions Read(IDataManager data, CharaMakeType row, RawRow hair, ExcelSheet<Lobby> names, ExcelSheet<CharaMakeCustomize> pictures,
        Colors colors, byte tribe, byte sex, Func<uint, bool> iconExists)
    {
        var race = BodyCatalog.RaceOf(tribe);

        // The menus of the character creation. Facial features have two: the first five, and the last two.
        var menus = row.CharaMakeStruct.Where(m => m.SubMenuNum > 0).ToArray();
        CharaMakeType.CharaMakeStructStruct? Menu(Trait trait)
        {
            foreach (var menu in menus)
                if (menu.Customize == trait.Index()) return menu;
            return null;
        }

        string NameIn(CharaMakeType.CharaMakeStructStruct menu) => Sentence(names.GetRowOrDefault(menu.Menu.RowId)?.Text.ExtractText() ?? string.Empty);
        string Name(Trait trait, string otherwise) => Menu(trait) is { } menu && NameIn(menu) is { Length: > 0 } name ? name : otherwise;

        var choices = new Dictionary<Trait, IReadOnlyList<Choice>>
        {
            // Every Hrothgar face is in the game twice, and the players' are the second ones.
            [Trait.Face] = Pictures(Trait.Face, race == Hrothgar ? 5 : 1),
            [Trait.Hairstyle] = Unlockable(30, 66),
            [Trait.FacePaint] = Unlockable(37, 73),
        };
        // Tails and the long ears have pictures. Other ears are just numbers.
        if (Menu(Trait.TailShape) is { SubMenuType: PictureMenu }) choices[Trait.TailShape] = Pictures(Trait.TailShape, 1);
        if (Menu(Trait.LipColor) is { SubMenuType: PictureMenu }) choices[Trait.LipColor] = Pictures(Trait.LipColor, 1);

        Choice[] Pictures(Trait trait, int first)
        {
            if (Menu(trait) is not { } menu) return [];
            return menu.SubMenuParam.Take(menu.SubMenuNum).Select((icon, i) => new Choice((byte)(first + i), icon)).ToArray();
        }

        // Hairstyles and face paints are in a sheet of their own, because some have to be unlocked.
        Choice[] Unlockable(int count, int first)
        {
            var found = new List<Choice>();
            for (var i = 0; i < hair.ReadUInt8Column(count); i++)
            {
                if (pictures.GetRowOrDefault(hair.ReadUInt32Column(first + i * 9)) is not { } picture) continue;
                if (picture.Icon != 0 && !iconExists(picture.Icon)) continue;
                found.Add(new Choice(picture.FeatureID, picture.Icon, race == Hrothgar && count == 30 ? (byte)picture.Unknown0 : (byte)0));
            }

            return found.DistinctBy(c => c.Value).OrderBy(c => c.Value).ToArray();
        }

        var sliders = new List<SliderOption>();
        foreach (var trait in new[] { Trait.Height, Trait.Build, Trait.TailShape, Trait.Bust, Trait.Eyebrows, Trait.EyeShape, Trait.Nose, Trait.Jaw, Trait.Mouth })
        {
            if (Menu(trait) is not { } menu || choices.ContainsKey(trait)) continue;
            var name = Name(trait, trait.ToString());
            sliders.Add(trait switch
            {
                Trait.Height or Trait.Build or Trait.Bust => new SliderOption(trait, name, 0, 100, 0),
                Trait.TailShape => new SliderOption(trait, name, 1, menu.SubMenuNum, 1),
                _ => new SliderOption(trait, name, 0, menu.SubMenuNum - 1, 1),
            });
        }

        // Tattoos, ear clasps or limbal rings.
        var pair = menus.Where(m => m.Customize == Trait.Feature1.Index() && m.SubMenuNum == 2).Select(NameIn).FirstOrDefault("Tattoo").TrimEnd('s');
        var featureNames = Enumerable.Range(0, 5).ToDictionary(i => Trait.Feature1 + i, i => $"Facial feature {i + 1}");
        featureNames[Trait.Feature6] = pair + " 1";
        featureNames[Trait.Feature7] = pair + " 2";
        if (choices.ContainsKey(Trait.TailShape)) featureNames[Trait.TailShape] = Name(Trait.TailShape, "Tail shape");
        if (choices.ContainsKey(Trait.LipColor)) featureNames[Trait.LipColor] = Name(Trait.LipColor, "Fur pattern");

        var palettes = new List<Palette>
        {
            new(Trait.SkinColor, "Skin color", "Skin", colors.Skin(tribe, sex)),
            new(Trait.FeatureColor, pair + " color", pair, colors.Features),
            new(Trait.HairColor, Name(Trait.HairColor, "Hair color"), race == Hrothgar ? "Fur" : "Hair", colors.Hair(tribe, sex)),
            new(Trait.HighlightsColor, "Highlights color", "Highlights", colors.Highlights),
            new(Trait.RightEyeColor, "Right eye", "Eyes", colors.Eyes),
            new(Trait.LeftEyeColor, "Left eye", "Eyes", colors.Eyes),
            new(Trait.FacePaintColor, "Face paint color", "Face paint", colors.FacePaint),
        };
        if (!choices.ContainsKey(Trait.LipColor)) palettes.Add(new Palette(Trait.LipColor, "Lip color", "Lips", colors.Lips));

        var features = new Dictionary<byte, uint[]>();
        for (var i = 0; i < choices[Trait.Face].Count && i < row.FacialFeatureOption.Count; i++)
        {
            var o = row.FacialFeatureOption[i];
            features[choices[Trait.Face][i].Value] =
                [(uint)o.Option1, (uint)o.Option2, (uint)o.Option3, (uint)o.Option4, (uint)o.Option5, (uint)o.Option6, (uint)o.Option7, LegacyTattooIcon];
        }

        var raceName = data.GetExcelSheet<Race>(ClientLanguage.English).GetRow(race);
        var tribeName = data.GetExcelSheet<Tribe>(ClientLanguage.English).GetRow(tribe);
        return new BodyOptions
        {
            Race = (sex == 0 ? raceName.Masculine : raceName.Feminine).ExtractText(),
            Tribe = (sex == 0 ? tribeName.Masculine : tribeName.Feminine).ExtractText(),
            Choices = choices,
            Sliders = sliders,
            Palettes = palettes.ToDictionary(p => p.Trait),
            Names = featureNames,
            FeatureIcons = features,
            Heights = colors.Heights(tribe, sex),
        };
    }

    /// <summary>The kind of menu with pictures.</summary>
    private const byte PictureMenu = 1;

    /// <summary>"Tail Length" as the window writes it: "Tail length".</summary>
    private static string Sentence(string title)
        => title.Length == 0 ? title : title[..1] + title[1..].ToLower(CultureInfo.InvariantCulture);

    /// <summary>
    /// The file with the colours. It starts with those that are the same for everyone, followed by the same
    /// colours again as the character creation shows them. Then come the skin and hair of every tribe and sex, and
    /// at the end how big they are.
    /// </summary>
    private sealed class Colors(byte[]? file)
    {
        private const int All = 192;
        private const int Tones = 96;

        // Both are in the first part only.
        private const int LipsDark = 2048;
        private const int PaintDark = 2560;
        private const int LipsLight = 4096;
        private const int PaintLight = 4608;

        // The second part.
        private const int Shown = 9216;
        private const int HighlightsAt = Shown + 1024;
        private const int FeaturesAt = Shown + 3072;

        // The third part, for each tribe and sex.
        private const int Tribes = Shown * 2;
        private const int TribeSize = 5120;
        private const int SkinAt = 3072;
        private const int HairAt = 4096;

        private const int SizesAt = Tribes + BodyData.Tribes * 2 * TribeSize;
        private const int SizesOfRace = 10 * SizesOfTribe;
        private const int SizesOfTribe = 14 * sizeof(float);
        private const int Length = SizesAt + BodyData.Tribes / 2 * SizesOfRace;

        // Another size means the game changed the file: rather no colours than wrong ones.
        private readonly byte[] data = file is { Length: Length } ? file : new byte[Length];

        public (byte, uint)[] Eyes => Read(Shown);
        public (byte, uint)[] Highlights => Read(HighlightsAt);
        public (byte, uint)[] Features => Read(FeaturesAt);
        public (byte, uint)[] Lips => [.. Read(LipsDark, Tones), .. Read(LipsLight, Tones, 128)];
        public (byte, uint)[] FacePaint => [.. Read(PaintDark, Tones), .. Read(PaintLight, Tones, 128)];
        public (byte, uint)[] Skin(byte tribe, byte sex) => Read(At(tribe, sex) + SkinAt);
        public (byte, uint)[] Hair(byte tribe, byte sex) => Read(At(tribe, sex) + HairAt);

        private static int At(byte tribe, byte sex) => Tribes + ((tribe - 1) * 2 + sex) * TribeSize;

        private (byte, uint)[] Read(int at, int count = All, int first = 0)
            => MemoryMarshal.Cast<byte, uint>(data.AsSpan(at, count * sizeof(uint))).ToArray().Select((color, i) => ((byte)(first + i), color | 0xFF000000)).ToArray();

        public (float Min, float Max) Heights(byte tribe, byte sex)
        {
            var race = (tribe - 1) / 2;
            var sizes = MemoryMarshal.Cast<byte, float>(data.AsSpan(SizesAt + race * SizesOfRace + (tribe - 1) % 2 * SizesOfTribe, SizesOfTribe));
            var min = sizes[sex * 4];
            var max = sizes[sex * 4 + 1];
            return min > 0.1f && max >= min ? (min, max) : (1f, 1f);
        }
    }
}
