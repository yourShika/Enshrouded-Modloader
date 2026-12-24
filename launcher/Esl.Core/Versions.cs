using System.Globalization;

namespace Esl.Core;

/// <summary>Version x.y.z with numbers only.</summary>
public readonly record struct ModVersion(ulong Major, ulong Minor, ulong Patch) : IComparable<ModVersion>
{
    public static bool TryParse(string? text, out ModVersion version)
    {
        version = default;
        string[] parts = (text ?? "").Split('.');
        if (parts.Length != 3)
            return false;
        Span<ulong> numbers = stackalloc ulong[3];
        for (int i = 0; i < 3; ++i)
        {
            if (!ulong.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[i]))
                return false;
        }
        version = new ModVersion(numbers[0], numbers[1], numbers[2]);
        return true;
    }

    public static ModVersion Parse(string text) =>
        TryParse(text, out ModVersion version) ? version : throw new FormatException($"Keine gültige Version: {text}");

    public int CompareTo(ModVersion other)
    {
        int result = Major.CompareTo(other.Major);
        if (result == 0)
            result = Minor.CompareTo(other.Minor);
        return result != 0 ? result : Patch.CompareTo(other.Patch);
    }

    public override string ToString() => $"{Major}.{Minor}.{Patch}";
}

/// <summary>Comparators separated by one space; all of them must hold. Example: "&gt;=0.9.0 &lt;2.0.0".</summary>
public sealed class VersionRange
{
    private readonly List<(string Operator, ModVersion Version)> comparators = new();
    private readonly string text;

    private VersionRange(string text) => this.text = text;

    public static bool TryParse(string? text, out VersionRange range)
    {
        range = new VersionRange(text ?? "");
        foreach (string part in range.text.Split(' '))
        {
            int length = part.StartsWith(">=", StringComparison.Ordinal) || part.StartsWith("<=", StringComparison.Ordinal) ? 2 : 1;
            if (part.Length <= length || !"<>=".Contains(part[0]) || !ModVersion.TryParse(part[length..], out ModVersion version))
                return false;
            range.comparators.Add((part[..length], version));
        }
        return true;
    }

    public static VersionRange Parse(string text) =>
        TryParse(text, out VersionRange range) ? range : throw new FormatException($"Kein gültiger Versionsbereich: {text}");

    public bool Contains(ModVersion version) => comparators.All(c =>
    {
        int order = version.CompareTo(c.Version);
        return c.Operator switch
        {
            ">=" => order >= 0,
            "<=" => order <= 0,
            ">" => order > 0,
            "<" => order < 0,
            _ => order == 0,
        };
    });

    public override string ToString() => text;
}
