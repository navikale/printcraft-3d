namespace PrintCraft3D.Updates;

/// <summary>A version such as 1.2.0, or 1.2.0-beta.1 for one that comes before it.</summary>
public sealed record AppVersion(Version Number, string Preview) : IComparable<AppVersion>
{
    /// <param name="text">May begin with a v, as tags do, and end with a + and the commit it was built from.</param>
    public static AppVersion? Parse(string? text)
    {
        var parts = (text ?? "").Trim().TrimStart('v', 'V').Split('+')[0].Split('-', 2);
        return Version.TryParse(parts[0], out var number) && number.Build >= 0 ? new(new(number.Major, number.Minor, number.Build), parts.Length > 1 ? parts[1] : "") : null;
    }

    /// <summary>The version that an assembly was built with, as the project says.</summary>
    public static string Of(System.Reflection.Assembly assembly) => System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(assembly)?.InformationalVersion.Split('+')[0] ?? "";

    public int CompareTo(AppVersion? other)
    {
        if (other is null) return 1;
        int order = Number.CompareTo(other.Number);
        if (order != 0 || Preview == other.Preview) return order;
        if (Preview.Length == 0 || other.Preview.Length == 0) return Preview.Length == 0 ? 1 : -1;
        var (own, others) = (Preview.Split('.'), other.Preview.Split('.'));
        for (int i = 0; i < Math.Min(own.Length, others.Length); i++)
        {
            order = int.TryParse(own[i], out int a) && int.TryParse(others[i], out int b) ? a.CompareTo(b) : string.CompareOrdinal(own[i], others[i]);
            if (order != 0) return order;
        }
        return own.Length.CompareTo(others.Length);
    }

    public override string ToString() => Preview.Length > 0 ? $"{Number}-{Preview}" : Number.ToString();
}
