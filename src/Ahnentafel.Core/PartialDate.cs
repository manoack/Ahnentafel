using System.Globalization;

namespace Ahnentafel.Core;

/// <summary>Datum, bei dem nur das Jahr, Monat und Jahr oder alles bekannt ist.</summary>
public readonly record struct PartialDate : IComparable<PartialDate>
{
    public int Year { get; }
    public int? Month { get; }
    public int? Day { get; }

    public PartialDate(int year, int? month = null, int? day = null)
    {
        if (year is < 1 or > 9999) throw new ArgumentOutOfRangeException(nameof(year));
        if (month is < 1 or > 12) throw new ArgumentOutOfRangeException(nameof(month));
        if (day is not null && (month is null || day < 1 || day > DateTime.DaysInMonth(year, month.Value)))
            throw new ArgumentOutOfRangeException(nameof(day));
        Year = year;
        Month = month;
        Day = day;
    }

    /// <summary>Akzeptiert JJJJ, MM.JJJJ und TT.MM.JJJJ. Leere Eingabe ergibt null.</summary>
    public static bool TryParse(string? text, out PartialDate? result)
    {
        result = null;
        if (string.IsNullOrWhiteSpace(text)) return true;

        var parts = text.Trim().Split('.');
        if (parts.Length > 3 || parts[^1].Length != 4) return false;

        var numbers = new int[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            if (parts[i].Length == 0 || (i < parts.Length - 1 && parts[i].Length > 2) ||
                !int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[i]))
                return false;
        }

        try
        {
            result = numbers.Length switch
            {
                1 => new PartialDate(numbers[0]),
                2 => new PartialDate(numbers[1], numbers[0]),
                _ => new PartialDate(numbers[2], numbers[1], numbers[0]),
            };
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
    }

    public override string ToString() => (Month, Day) switch
    {
        (null, _) => $"{Year:0000}",
        (_, null) => $"{Month:00}.{Year:0000}",
        _ => $"{Day:00}.{Month:00}.{Year:0000}",
    };

    /// <summary>Sortierbare Speicherform: JJJJ, JJJJ-MM oder JJJJ-MM-TT.</summary>
    public string ToStorage() => (Month, Day) switch
    {
        (null, _) => $"{Year:0000}",
        (_, null) => $"{Year:0000}-{Month:00}",
        _ => $"{Year:0000}-{Month:00}-{Day:00}",
    };

    public static PartialDate? FromStorage(string? text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        var p = text.Split('-').Select(s => int.Parse(s, CultureInfo.InvariantCulture)).ToArray();
        return new PartialDate(p[0], p.Length > 1 ? p[1] : null, p.Length > 2 ? p[2] : null);
    }

    public int CompareTo(PartialDate other) =>
        (Year, Month ?? 0, Day ?? 0).CompareTo((other.Year, other.Month ?? 0, other.Day ?? 0));
}
