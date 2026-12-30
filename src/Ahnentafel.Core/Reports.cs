namespace Ahnentafel.Core;

public sealed record Anniversary(DateOnly Date, int DaysUntil, string Occasion, string Names, int Years, long PersonId);

public sealed record AncestorDisease(string Relation, Person Person, Disease Disease);

public static class Reports
{
    /// <summary>Geburtstage lebender Personen und Hochzeitstage bestehender Ehen Lebender.</summary>
    public static List<Anniversary> Anniversaries(
        IReadOnlyCollection<Person> persons, IEnumerable<Marriage> marriages, DateOnly today, int days)
    {
        var byId = persons.ToDictionary(p => p.Id);
        var result = new List<Anniversary>();

        void Add(PartialDate? date, string occasion, string names, long personId)
        {
            if (date is not { Month: { } month, Day: { } day } d) return;
            var next = InYear(today.Year, month, day);
            if (next < today) next = InYear(today.Year + 1, month, day);
            var until = next.DayNumber - today.DayNumber;
            if (until <= days && next.Year > d.Year)
                result.Add(new Anniversary(next, until, occasion, names, next.Year - d.Year, personId));
        }

        foreach (var person in persons.Where(p => !p.IsDeceased))
            Add(person.BirthDate, "Geburtstag", person.FullName, person.Id);

        foreach (var marriage in marriages.Where(m => !m.IsEnded))
        {
            if (byId.TryGetValue(marriage.Person1Id, out var a) && byId.TryGetValue(marriage.Person2Id, out var b)
                && !a.IsDeceased && !b.IsDeceased)
                Add(marriage.Date, "Hochzeitstag", $"{a.FullName} und {b.FullName}", a.Id);
        }

        return result.OrderBy(a => a.DaysUntil).ThenBy(a => a.Names, StringComparer.CurrentCulture).ToList();
    }

    // Der 29. Februar wird in Nicht-Schaltjahren am 28. Februar geführt.
    private static DateOnly InYear(int year, int month, int day) =>
        new(year, month, Math.Min(day, DateTime.DaysInMonth(year, month)));

    /// <summary>Krankheiten aller Vorfahren, die nächsten Verwandten zuerst.</summary>
    public static List<AncestorDisease> AncestorDiseases(
        long personId, IReadOnlyCollection<Person> persons, IEnumerable<Disease> diseases)
    {
        var byId = persons.ToDictionary(p => p.Id);
        var byPerson = diseases.ToLookup(d => d.PersonId);
        var result = new List<AncestorDisease>();
        var visited = new HashSet<long>();
        // Pfad aus 'V' (Vater) und 'M' (Mutter), ausgehend von der gewählten Person.
        var queue = new Queue<(long Id, string Path)>([(personId, "")]);

        while (queue.TryDequeue(out var item))
        {
            if (!byId.TryGetValue(item.Id, out var person) || !visited.Add(item.Id)) continue;
            if (item.Path.Length > 0)
            {
                result.AddRange(byPerson[person.Id]
                    .OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
                    .Select(d => new AncestorDisease(RelationName(item.Path), person, d)));
            }
            if (person.FatherId is { } father) queue.Enqueue((father, item.Path + "V"));
            if (person.MotherId is { } mother) queue.Enqueue((mother, item.Path + "M"));
        }
        return result;
    }

    public static string RelationName(string path)
    {
        var male = path[^1] == 'V';
        if (path.Length == 1) return male ? "Vater" : "Mutter";

        var great = string.Concat(Enumerable.Repeat("ur", path.Length - 2));
        var word = great + (male ? "großvater" : "großmutter");
        var side = path[0] == 'V' ? "väterlicherseits" : "mütterlicherseits";
        return $"{char.ToUpper(word[0])}{word[1..]} {side}";
    }

    /// <summary>Alle gewählten Tags müssen vorhanden sein; der Text wird in der Bezeichnung gesucht.</summary>
    public static IEnumerable<StoredFile> SearchFiles(
        IEnumerable<StoredFile> files, IReadOnlyCollection<string> tags, string? text, bool includePictures)
    {
        var search = text?.Trim() ?? "";
        return files.Where(f =>
            (includePictures || f.Kind == FileKind.Document) &&
            tags.All(t => f.Tags.Contains(t, StringComparer.CurrentCultureIgnoreCase)) &&
            f.DisplayTitle.Contains(search, StringComparison.CurrentCultureIgnoreCase));
    }

    /// <summary>Jeder Begriff muss in einem der Namen vorkommen.</summary>
    public static bool MatchesName(Person person, string? search)
    {
        var haystack = $"{person.FirstNames} {person.CallName} {person.LastName} {person.BirthName}";
        return (search ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .All(term => haystack.Contains(term, StringComparison.CurrentCultureIgnoreCase));
    }
}
