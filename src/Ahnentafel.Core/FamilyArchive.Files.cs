namespace Ahnentafel.Core;

public sealed partial class FamilyArchive
{
    private const int MaxNamePartLength = 40;

    public string PersonDirectory(string folderName) => Path.Combine(PersonsPath, folderName);

    public string KindDirectory(Person person, FileKind kind) =>
        Path.Combine(PersonDirectory(person.FolderName), KindFolderName(kind));

    public string GetFilePath(Person person, StoredFile file) =>
        Path.Combine(KindDirectory(person, file.Kind), file.FileName);

    private static string KindFolderName(FileKind kind) => kind == FileKind.Picture ? "Bilder" : "Dokumente";

    private void CreatePersonDirectories(string folder)
    {
        Directory.CreateDirectory(Path.Combine(PersonDirectory(folder), KindFolderName(FileKind.Picture)));
        Directory.CreateDirectory(Path.Combine(PersonDirectory(folder), KindFolderName(FileKind.Document)));
    }

    internal static string BuildFolderName(Person person, long id)
    {
        var firstName = person.FirstNames.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        var parts = new[] { Sanitize(person.LastName), Sanitize(firstName) }.Where(p => p.Length > 0);
        return string.Join('_', parts.Append(id.ToString("0000")));
    }

    private static string Sanitize(string? name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var clean = new string((name ?? "").Where(c => !invalid.Contains(c)).ToArray()).Trim(' ', '.');
        return clean.Length > MaxNamePartLength ? clean[..MaxNamePartLength].Trim(' ', '.') : clean;
    }

    private void RenameDirectory(string oldFolder, string newFolder)
    {
        var source = PersonDirectory(oldFolder);
        var target = PersonDirectory(newFolder);
        if (oldFolder.Length == 0 || !Directory.Exists(source)) return;

        if (string.Equals(oldFolder, newFolder, StringComparison.OrdinalIgnoreCase))
        {
            // Nur die Groß-/Kleinschreibung ändert sich: Umweg über einen Zwischennamen.
            var temporary = source + "~";
            Directory.Move(source, temporary);
            Directory.Move(temporary, target);
        }
        else
        {
            Directory.Move(source, target);
        }
    }

    public List<StoredFile> LoadFiles()
    {
        var files = Query(
            "SELECT id, person_id, kind, title, date, description, original_location, file_name FROM file",
            r => new StoredFile
            {
                Id = r.GetInt64(0),
                PersonId = r.GetInt64(1),
                Kind = (FileKind)r.GetInt32(2),
                Title = r.GetString(3),
                Date = ReadDate(r, 4),
                Description = r.GetString(5),
                OriginalLocation = r.GetString(6),
                FileName = r.GetString(7),
            });

        var tags = Query("SELECT file_id, tag FROM file_tag", r => (FileId: r.GetInt64(0), Tag: r.GetString(1)))
            .ToLookup(t => t.FileId, t => t.Tag);
        foreach (var file in files)
            file.Tags = tags[file.Id].Order(StringComparer.CurrentCultureIgnoreCase).ToList();
        return files;
    }

    /// <summary>Kopiert eine Datei in den Personenordner. Das Original bleibt unverändert.</summary>
    public StoredFile AddFile(string sourcePath, StoredFile data)
    {
        ValidateFile(data);
        if (!File.Exists(sourcePath))
            throw new ArchiveException($"Die Datei \"{sourcePath}\" wurde nicht gefunden.");

        var person = GetPerson(data.PersonId);
        var directory = KindDirectory(person, data.Kind);
        Directory.CreateDirectory(directory);
        var fileName = UniqueFileName(directory, Path.GetFileName(sourcePath));
        var target = Path.Combine(directory, fileName);
        File.Copy(sourcePath, target);
        // Schreibschutz des Originals würde späteres Löschen und Sichern behindern.
        File.SetAttributes(target, FileAttributes.Normal);

        try
        {
            using var connection = Open();
            using var transaction = connection.BeginTransaction();
            var id = Insert(connection,
                """
                INSERT INTO file (person_id, kind, title, date, description, original_location, file_name)
                VALUES ($person, $kind, $title, $date, $description, $location, $file)
                """,
                ("$person", data.PersonId), ("$kind", (int)data.Kind), ("$title", data.Title.Trim()),
                ("$date", data.Date?.ToStorage()), ("$description", data.Description.Trim()),
                ("$location", data.OriginalLocation.Trim()), ("$file", fileName));
            foreach (var tag in data.Tags)
                Execute(connection, "INSERT OR IGNORE INTO file_tag (file_id, tag) VALUES ($id, $tag)",
                    ("$id", id), ("$tag", tag));
            transaction.Commit();

            data.Id = id;
            data.FileName = fileName;
            return data;
        }
        catch
        {
            File.Delete(target);
            throw;
        }
    }

    public void UpdateFile(StoredFile file)
    {
        ValidateFile(file);
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        Execute(connection,
            """
            UPDATE file SET title = $title, date = $date, description = $description,
                original_location = $location
            WHERE id = $id
            """,
            ("$title", file.Title.Trim()), ("$date", file.Date?.ToStorage()),
            ("$description", file.Description.Trim()), ("$location", file.OriginalLocation.Trim()),
            ("$id", file.Id));
        Execute(connection, "DELETE FROM file_tag WHERE file_id = $id", ("$id", file.Id));
        foreach (var tag in file.Tags)
            Execute(connection, "INSERT OR IGNORE INTO file_tag (file_id, tag) VALUES ($id, $tag)",
                ("$id", file.Id), ("$tag", tag));
        transaction.Commit();
    }

    /// <summary>Legt für eine weitere Person eine unabhängige Kopie samt Angaben an.</summary>
    public StoredFile CopyFileToPerson(StoredFile file, long targetPersonId)
    {
        var source = GetFilePath(GetPerson(file.PersonId), file);
        return AddFile(source, new StoredFile
        {
            PersonId = targetPersonId,
            Kind = file.Kind,
            Title = file.Title,
            Date = file.Date,
            Description = file.Description,
            OriginalLocation = file.OriginalLocation,
            Tags = [.. file.Tags],
        });
    }

    public void DeleteFile(StoredFile file)
    {
        var path = GetFilePath(GetPerson(file.PersonId), file);
        if (File.Exists(path)) _remover.Remove(path);

        using var connection = Open();
        Execute(connection, "DELETE FROM file WHERE id = $id", ("$id", file.Id));
    }

    public void SetPortrait(long personId, long? fileId)
    {
        using var connection = Open();
        if (fileId is not null)
        {
            var matches = Scalar(connection,
                "SELECT COUNT(*) FROM file WHERE id = $file AND person_id = $person AND kind = $kind",
                ("$file", fileId), ("$person", personId), ("$kind", (int)FileKind.Picture));
            if ((long)matches! == 0)
                throw new ArchiveException("Als Porträt kann nur ein Bild dieser Person gewählt werden.");
        }
        Execute(connection, "UPDATE person SET portrait_file_id = $file WHERE id = $person",
            ("$file", fileId), ("$person", personId));
    }

    private static void ValidateFile(StoredFile file)
    {
        if (file.Kind == FileKind.Document && string.IsNullOrWhiteSpace(file.Title))
            throw new ArchiveException("Dokumente brauchen eine Bezeichnung.");
    }

    private static string UniqueFileName(string directory, string fileName)
    {
        var name = Path.GetFileNameWithoutExtension(fileName);
        var extension = Path.GetExtension(fileName);
        // Sehr lange Namen würden die Windows-Pfadlänge sprengen.
        if (name.Length > 80) name = name[..80].Trim();

        var candidate = name + extension;
        for (var i = 2; File.Exists(Path.Combine(directory, candidate)); i++)
            candidate = $"{name} ({i}){extension}";
        return candidate;
    }
}
