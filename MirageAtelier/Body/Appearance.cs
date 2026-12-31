using System;
using System.Collections.Generic;
using System.Linq;

namespace MirageAtelier.Body;

/// <summary>
/// How a character looks without their gear: the 26 bytes the game makes a body from. Never changes,
/// <see cref="With"/> gives a new one.
/// </summary>
public sealed class Appearance : IEquatable<Appearance>
{
    public const int Size = 26;

    public static readonly Appearance None = new(new byte[Size]);

    private readonly byte[] data;

    public Appearance(ReadOnlySpan<byte> data) => this.data = data[..Size].ToArray();

    public ReadOnlySpan<byte> Data => data;

    public byte this[Trait trait] => (byte)(data[trait.Index()] & trait.Bits());

    public bool Has(Trait trait) => this[trait] != 0;

    public byte Race => this[Trait.Race];
    public byte Tribe => this[Trait.Tribe];
    public byte Sex => this[Trait.Sex];

    /// <summary>For a switch, anything but 0 is on.</summary>
    public Appearance With(Trait trait, byte value)
    {
        var bits = trait.Bits();
        if (trait.IsSwitch() && value != 0) value = bits;
        var copy = new Appearance(data);
        ref var place = ref copy.data[trait.Index()];
        place = (byte)((place & ~bits) | (value & bits));
        return copy;
    }

    /// <summary>With some traits from another one.</summary>
    public Appearance With(IEnumerable<Trait> traits, Appearance from) => traits.Aggregate(this, (all, trait) => all.With(trait, from[trait]));

    /// <summary>The same race, tribe and sex, so every option means the same for both.</summary>
    public bool SameKind(Appearance other)
    {
        foreach (var trait in Traits.Kind)
            if (this[trait] != other[trait]) return false;
        return true;
    }

    /// <summary>The same kind and the same face: the game can turn one into the other without a new model.</summary>
    public bool SameModel(Appearance other) => SameKind(other) && this[Trait.Face] == other[Trait.Face];

    public IEnumerable<Trait> DifferentFrom(Appearance other) => Traits.All.Where(t => this[t] != other[t]);

    public bool Equals(Appearance? other) => other != null && Data.SequenceEqual(other.data);

    public override bool Equals(object? obj) => Equals(obj as Appearance);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.AddBytes(data);
        return hash.ToHashCode();
    }

    /// <summary>For saving, by name.</summary>
    public Dictionary<Trait, byte> ToTraits() => Traits.All.ToDictionary(t => t, t => this[t]);

    public static Appearance FromTraits(IReadOnlyDictionary<Trait, byte> traits)
        => traits.Aggregate(None, (all, trait) => Enum.IsDefined(trait.Key) ? all.With(trait.Key, trait.Value) : all);
}
