using Microsoft.Data.Sqlite;

namespace Ahnentafel.Core;

public sealed partial class FamilyArchive
{
    public List<Person> LoadPersons() => Query(
        """
        SELECT id, first_names, call_name, last_name, birth_name, gender, birth_date, birth_place,
               death_date, death_place, deceased_unknown, cause_of_death, occupation, comment,
               father_id, mother_id, portrait_file_id, folder
        FROM person
        """,
        r => new Person
        {
            Id = r.GetInt64(0),
            FirstNames = r.GetString(1),
            CallName = r.GetString(2),
            LastName = r.GetString(3),
            BirthName = r.GetString(4),
            Gender = (Gender)r.GetInt32(5),
            BirthDate = ReadDate(r, 6),
            BirthPlace = r.GetString(7),
            DeathDate = ReadDate(r, 8),
            DeathPlace = r.GetString(9),
            DeceasedDateUnknown = r.GetBoolean(10),
            CauseOfDeath = r.GetString(11),
            Occupation = r.GetString(12),
            Comment = r.GetString(13),
            FatherId = r.IsDBNull(14) ? null : r.GetInt64(14),
            MotherId = r.IsDBNull(15) ? null : r.GetInt64(15),
            PortraitFileId = r.IsDBNull(16) ? null : r.GetInt64(16),
            FolderName = r.GetString(17),
        });

    public Person GetPerson(long id) =>
        LoadPersons().FirstOrDefault(p => p.Id == id) ?? throw new ArchiveException("Die Person existiert nicht mehr.");

    /// <summary>
    /// Legt eine Person an oder speichert ihre Stammdaten. Eltern und Porträt werden nur über
    /// <see cref="SetParents"/> und <see cref="SetPortrait"/> geändert.
    /// </summary>
    /// <returns>Warnung, falls der Personenordner nicht umbenannt werden konnte, sonst null.</returns>
    public string? SavePerson(Person person)
    {
        if (string.IsNullOrWhiteSpace(person.FirstNames) && string.IsNullOrWhiteSpace(person.LastName))
            throw new ArchiveException("Bitte mindestens Vorname oder Nachname angeben.");

        (string, object?)[] values =
        [
            ("$first", person.FirstNames.Trim()), ("$call", person.CallName.Trim()),
            ("$last", person.LastName.Trim()), ("$birthName", person.BirthName.Trim()),
            ("$gender", (int)person.Gender),
            ("$birthDate", person.BirthDate?.ToStorage()), ("$birthPlace", person.BirthPlace.Trim()),
            ("$deathDate", person.DeathDate?.ToStorage()), ("$deathPlace", person.DeathPlace.Trim()),
            ("$deceased", person.DeceasedDateUnknown), ("$cause", person.CauseOfDeath.Trim()),
            ("$occupation", person.Occupation.Trim()), ("$comment", person.Comment),
        ];

        using var connection = Open();
        using var transaction = connection.BeginTransaction();

        if (person.Id == 0)
        {
            var id = Insert(connection,
                """
                INSERT INTO person (first_names, call_name, last_name, birth_name, gender, birth_date,
                    birth_place, death_date, death_place, deceased_unknown, cause_of_death, occupation, comment)
                VALUES ($first, $call, $last, $birthName, $gender, $birthDate, $birthPlace, $deathDate,
                    $deathPlace, $deceased, $cause, $occupation, $comment)
                """, values);
            var folder = BuildFolderName(person, id);
            Execute(connection, "UPDATE person SET folder = $folder WHERE id = $id", ("$folder", folder), ("$id", id));
            CreatePersonDirectories(folder);
            transaction.Commit();
            person.Id = id;
            person.FolderName = folder;
            return null;
        }

        var oldFolder = Scalar(connection, "SELECT folder FROM person WHERE id = $id", ("$id", person.Id)) as string
            ?? throw new ArchiveException("Die Person existiert nicht mehr.");
        var newFolder = BuildFolderName(person, person.Id);
        string? warning = null;

        if (newFolder != oldFolder)
        {
            try
            {
                RenameDirectory(oldFolder, newFolder);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                warning = $"Der Ordner \"{oldFolder}\" konnte nicht umbenannt werden " +
                          "(ist eine Datei daraus noch geöffnet?). Er behält vorerst seinen Namen.";
                newFolder = oldFolder;
            }
        }

        try
        {
            Execute(connection,
                """
                UPDATE person SET first_names = $first, call_name = $call, last_name = $last,
                    birth_name = $birthName, gender = $gender, birth_date = $birthDate,
                    birth_place = $birthPlace, death_date = $deathDate, death_place = $deathPlace,
                    deceased_unknown = $deceased, cause_of_death = $cause, occupation = $occupation,
                    comment = $comment, folder = $folder
                WHERE id = $id
                """, [.. values, ("$folder", newFolder), ("$id", person.Id)]);
            transaction.Commit();
        }
        catch (SqliteException)
        {
            if (newFolder != oldFolder) RenameDirectory(newFolder, oldFolder);
            throw;
        }

        person.FolderName = newFolder;
        CreatePersonDirectories(newFolder);
        return warning;
    }

    public void DeletePerson(long id)
    {
        var person = GetPerson(id);
        var directory = PersonDirectory(person.FolderName);
        if (person.FolderName.Length > 0 && Directory.Exists(directory))
            _remover.Remove(directory);

        using var connection = Open();
        Execute(connection, "DELETE FROM person WHERE id = $id", ("$id", id));
    }

    public void SetParents(long personId, long? fatherId, long? motherId)
    {
        if (fatherId == personId || motherId == personId)
            throw new ArchiveException("Eine Person kann nicht ihr eigener Elternteil sein.");
        if (fatherId is not null && fatherId == motherId)
            throw new ArchiveException("Vater und Mutter müssen verschiedene Personen sein.");

        var persons = LoadPersons().ToDictionary(p => p.Id);
        foreach (var parent in new[] { fatherId, motherId })
        {
            if (parent is { } parentId && IsAncestor(persons, personId, parentId))
                throw new ArchiveException(
                    $"{persons[parentId].FullName} ist ein Nachkomme und kann nicht Elternteil sein.");
        }

        using var connection = Open();
        Execute(connection, "UPDATE person SET father_id = $father, mother_id = $mother WHERE id = $id",
            ("$father", fatherId), ("$mother", motherId), ("$id", personId));
    }

    private static bool IsAncestor(Dictionary<long, Person> persons, long ancestorId, long personId)
    {
        var open = new Stack<long>([personId]);
        var visited = new HashSet<long>();
        while (open.TryPop(out var id))
        {
            if (!visited.Add(id) || !persons.TryGetValue(id, out var person)) continue;
            foreach (var parent in new[] { person.FatherId, person.MotherId })
            {
                if (parent == ancestorId) return true;
                if (parent is { } p) open.Push(p);
            }
        }
        return false;
    }

    public List<Marriage> LoadMarriages() => Query(
        "SELECT id, person1_id, person2_id, date, place, end_date, end_reason FROM marriage",
        r => new Marriage
        {
            Id = r.GetInt64(0),
            Person1Id = r.GetInt64(1),
            Person2Id = r.GetInt64(2),
            Date = ReadDate(r, 3),
            Place = r.GetString(4),
            EndDate = ReadDate(r, 5),
            EndReason = r.GetString(6),
        });

    public void SaveMarriage(Marriage marriage)
    {
        if (marriage.Person1Id == marriage.Person2Id)
            throw new ArchiveException("Bitte eine andere Person als Ehepartner wählen.");

        (string, object?)[] values =
        [
            ("$p1", marriage.Person1Id), ("$p2", marriage.Person2Id),
            ("$date", marriage.Date?.ToStorage()), ("$place", marriage.Place.Trim()),
            ("$endDate", marriage.EndDate?.ToStorage()), ("$endReason", marriage.EndReason.Trim()),
        ];

        using var connection = Open();
        if (marriage.Id == 0)
        {
            marriage.Id = Insert(connection,
                """
                INSERT INTO marriage (person1_id, person2_id, date, place, end_date, end_reason)
                VALUES ($p1, $p2, $date, $place, $endDate, $endReason)
                """, values);
        }
        else
        {
            Execute(connection,
                """
                UPDATE marriage SET person1_id = $p1, person2_id = $p2, date = $date, place = $place,
                    end_date = $endDate, end_reason = $endReason
                WHERE id = $id
                """, [.. values, ("$id", marriage.Id)]);
        }
    }

    public void DeleteMarriage(long id)
    {
        using var connection = Open();
        Execute(connection, "DELETE FROM marriage WHERE id = $id", ("$id", id));
    }

    public List<Disease> LoadDiseases() => Query(
        "SELECT id, person_id, name, since, note, hereditary FROM disease",
        r => new Disease
        {
            Id = r.GetInt64(0),
            PersonId = r.GetInt64(1),
            Name = r.GetString(2),
            Since = r.GetString(3),
            Note = r.GetString(4),
            Hereditary = r.GetBoolean(5),
        });

    public void SaveDisease(Disease disease)
    {
        if (string.IsNullOrWhiteSpace(disease.Name))
            throw new ArchiveException("Bitte eine Bezeichnung für die Krankheit angeben.");

        (string, object?)[] values =
        [
            ("$person", disease.PersonId), ("$name", disease.Name.Trim()), ("$since", disease.Since.Trim()),
            ("$note", disease.Note.Trim()), ("$hereditary", disease.Hereditary),
        ];

        using var connection = Open();
        if (disease.Id == 0)
        {
            disease.Id = Insert(connection,
                """
                INSERT INTO disease (person_id, name, since, note, hereditary)
                VALUES ($person, $name, $since, $note, $hereditary)
                """, values);
        }
        else
        {
            Execute(connection,
                """
                UPDATE disease SET person_id = $person, name = $name, since = $since, note = $note,
                    hereditary = $hereditary
                WHERE id = $id
                """, [.. values, ("$id", disease.Id)]);
        }
    }

    public void DeleteDisease(long id)
    {
        using var connection = Open();
        Execute(connection, "DELETE FROM disease WHERE id = $id", ("$id", id));
    }

    private static PartialDate? ReadDate(SqliteDataReader reader, int column) =>
        reader.IsDBNull(column) ? null : PartialDate.FromStorage(reader.GetString(column));
}
