using System.Text.RegularExpressions;

namespace Ahnentafel.Core;

public enum Gender { Unknown = 0, Male = 1, Female = 2, Diverse = 3 }

public enum FileKind { Picture = 0, Document = 1 }

public sealed class Person
{
    public long Id { get; set; }
    public string FirstNames { get; set; } = "";
    public string CallName { get; set; } = "";
    public string LastName { get; set; } = "";
    public string BirthName { get; set; } = "";
    public Gender Gender { get; set; }
    public PartialDate? BirthDate { get; set; }
    public string BirthPlace { get; set; } = "";
    public PartialDate? DeathDate { get; set; }
    public string DeathPlace { get; set; } = "";
    public bool DeceasedDateUnknown { get; set; }
    public string CauseOfDeath { get; set; } = "";
    public string Occupation { get; set; } = "";
    public string Comment { get; set; } = "";
    public long? FatherId { get; set; }
    public long? MotherId { get; set; }
    public long? PortraitFileId { get; set; }
    public string FolderName { get; set; } = "";

    public bool IsDeceased => DeathDate is not null || DeceasedDateUnknown;

    /// <summary>"(geb. Schmidt)"; leer, wenn kein vom Nachnamen abweichender Geburtsname erfasst ist.</summary>
    public string BirthNameNote =>
        string.IsNullOrWhiteSpace(BirthName) ||
        string.Equals(BirthName.Trim(), LastName.Trim(), StringComparison.CurrentCultureIgnoreCase)
            ? ""
            : $"(geb. {BirthName.Trim()})";

    /// <summary>Stelle des Rufnamens in den Vornamen; Länge 0, wenn er dort nicht vorkommt.</summary>
    public (int Start, int Length) CallNameInFirstNames
    {
        get
        {
            var callName = CallName.Trim();
            if (callName.Length == 0) return default;
            // Ein ganzer Namensteil hat Vorrang, z. B. "Anna" in "Annabell Anna".
            var whole = Regex.Match(FirstNames, $@"(?<!\p{{L}}){Regex.Escape(callName)}(?!\p{{L}})",
                RegexOptions.IgnoreCase);
            var start = whole.Success ? whole.Index : FirstNames.IndexOf(callName, StringComparison.OrdinalIgnoreCase);
            return start < 0 ? default : (start, callName.Length);
        }
    }

    /// <summary>"Noack (geb. Schmidt)".</summary>
    public string DisplayLastName => Join(' ', LastName, BirthNameNote);

    public string FullName => Join(' ', FirstNames, DisplayLastName);

    private static string Join(char separator, params string[] parts) =>
        string.Join(separator, parts.Where(s => !string.IsNullOrWhiteSpace(s)));

    /// <summary>Für Listen: "Nachname (geb. …), Vornamen (* Datum)".</summary>
    public string ListName
    {
        get
        {
            var name = string.Join(", ", new[] { DisplayLastName, FirstNames }.Where(s => !string.IsNullOrWhiteSpace(s)));
            return BirthDate is { } b ? $"{name} (* {b})" : name;
        }
    }

    public Person Clone() => (Person)MemberwiseClone();
}

public sealed class Marriage
{
    public long Id { get; set; }
    public long Person1Id { get; set; }
    public long Person2Id { get; set; }
    public PartialDate? Date { get; set; }
    public string Place { get; set; } = "";
    public PartialDate? EndDate { get; set; }
    public string EndReason { get; set; } = "";

    public bool IsEnded => EndDate is not null || !string.IsNullOrWhiteSpace(EndReason);

    public bool Involves(long personId) => Person1Id == personId || Person2Id == personId;

    public long PartnerOf(long personId) => Person1Id == personId ? Person2Id : Person1Id;
}

public sealed class Disease
{
    public long Id { get; set; }
    public long PersonId { get; set; }
    public string Name { get; set; } = "";
    public string Since { get; set; } = "";
    public string Note { get; set; } = "";
    public bool Hereditary { get; set; }
}

public sealed class StoredFile
{
    public long Id { get; set; }
    public long PersonId { get; set; }
    public FileKind Kind { get; set; }
    public string Title { get; set; } = "";
    public PartialDate? Date { get; set; }
    public string Description { get; set; } = "";
    public string OriginalLocation { get; set; } = "";
    public string FileName { get; set; } = "";
    public List<string> Tags { get; set; } = [];

    public string DisplayTitle => string.IsNullOrWhiteSpace(Title) ? FileName : Title;
    public string TagText => string.Join(", ", Tags);

    public static List<string> ParseTags(string? text) =>
        (text ?? "").Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .ToList();
}

/// <summary>Fachliche Fehlermeldung, die dem Benutzer unverändert angezeigt wird.</summary>
public sealed class ArchiveException(string message, Exception? inner = null) : Exception(message, inner);
