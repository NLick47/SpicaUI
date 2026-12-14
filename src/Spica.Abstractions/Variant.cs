using System;
using System.Collections.Generic;

namespace Spica.Abstractions;

public readonly struct Variant : IEquatable<Variant>
{
    private static readonly object Gate = new();
    private static readonly Dictionary<string, int> Lookup = new(StringComparer.Ordinal);
    private static readonly List<string> Names = new(["", "primary", "danger", "ghost"]);

    public readonly int Id;

    static Variant()
    {
        for (int i = 1; i < Names.Count; i++) Lookup.Add(Names[i], i);
    }

    internal Variant(int id) => Id = id;

    public static Variant None => default;

    public static Variant FromId(int id) => new(id);

    public static int Count
    {
        get { lock (Gate) return Names.Count; }
    }

    public bool IsNone => Id == 0;

    public static Variant Of(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        lock (Gate)
        {
            if (Lookup.TryGetValue(name, out int id)) return new Variant(id);
            id = Names.Count;
            Names.Add(name);
            Lookup.Add(name, id);
            return new Variant(id);
        }
    }

    public bool Equals(Variant other) => Id == other.Id;

    public override bool Equals(object? obj) => obj is Variant other && Equals(other);

    public override int GetHashCode() => Id;

    public static bool operator ==(Variant a, Variant b) => a.Id == b.Id;

    public static bool operator !=(Variant a, Variant b) => a.Id != b.Id;
}

public static class Variants
{
    public static Variant Primary => new(1);
    public static Variant Danger => new(2);
    public static Variant Ghost => new(3);
}
