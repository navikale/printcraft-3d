using System.Text.Json;
using System.Text.Json.Serialization;

namespace PrintCraft3D.Geometry;

/// <summary>Where dividers stand, from 0 to 1 of the room they divide, so they follow when its size changes. Without places, they are spread evenly.</summary>
[JsonConverter(typeof(Converter))]
public sealed class Shares : IEquatable<Shares>
{
    readonly double[] values;
    public Shares(IEnumerable<double> values) => this.values = values.Select(v => double.IsFinite(v) ? Math.Clamp(v, 0, 1) : 0).ToArray();

    public IReadOnlyList<double> Values => values;

    /// <summary>The place of a divider. Places for another number of cells do not count.</summary>
    /// <param name="k">From 1 to one less than the number of cells.</param>
    public static double At(Shares? shares, int cells, int k) => shares is not null && shares.values.Length == cells - 1 ? shares.values[k - 1] : (double)k / cells;

    /// <summary>The places with one divider somewhere else.</summary>
    public static Shares Moved(Shares? shares, int cells, int k, double to) => new(Enumerable.Range(1, cells - 1).Select(i => i == k ? to : At(shares, cells, i)));

    /// <summary>The slots that loose dividers stand in. They are spread evenly if there are no places for this number of them.</summary>
    public static int[] Slots(Shares? shares, int dividers, int slots)
    {
        var free = Enumerable.Range(0, slots).ToList();
        var result = new int[Math.Min(dividers, slots)];
        for (int k = 0; k < result.Length; k++)
        {
            double share = shares is not null && shares.values.Length == dividers ? shares.values[k] : (k + .5) / result.Length;
            int wanted = Math.Min(slots - 1, (int)(share * slots));
            free.Remove(result[k] = free.MinBy(i => Math.Abs(i - wanted)));
        }
        return result;
    }

    public bool Equals(Shares? other) => other is not null && values.SequenceEqual(other.values);
    public override bool Equals(object? other) => Equals(other as Shares);
    public override int GetHashCode() => values.Aggregate(0, HashCode.Combine);
    public static bool operator ==(Shares? a, Shares? b) => a is null ? b is null : a.Equals(b);
    public static bool operator !=(Shares? a, Shares? b) => !(a == b);

    sealed class Converter : JsonConverter<Shares>
    {
        public override Shares? Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) => JsonSerializer.Deserialize<double[]>(ref reader) is { } values ? new(values) : null;
        public override void Write(Utf8JsonWriter writer, Shares value, JsonSerializerOptions options) => JsonSerializer.Serialize(writer, value.values.Select(v => Math.Round(v, 6)).ToArray());
    }
}
