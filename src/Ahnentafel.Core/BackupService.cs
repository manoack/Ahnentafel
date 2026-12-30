using System.IO.Compression;
using Microsoft.Data.Sqlite;

namespace Ahnentafel.Core;

public static class BackupService
{
    public static void CreateBackup(FamilyArchive archive, string zipPath)
    {
        zipPath = Path.GetFullPath(zipPath);
        if (zipPath.StartsWith(archive.DataPath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new ArchiveException("Die Sicherung darf nicht im Datenordner selbst liegen.");

        var databaseCopy = Path.Combine(Path.GetTempPath(), $"ahnentafel_{Guid.NewGuid():N}.db");
        var partial = zipPath + ".tmp";
        try
        {
            using (var source = FamilyArchive.OpenDatabase(archive.DatabasePath))
            using (var target = FamilyArchive.OpenDatabase(databaseCopy))
                source.BackupDatabase(target);

            File.Delete(partial);
            using (var zip = ZipFile.Open(partial, ZipArchiveMode.Create))
            {
                zip.CreateEntryFromFile(databaseCopy, FamilyArchive.DatabaseFileName);
                foreach (var file in Directory.EnumerateFiles(archive.PersonsPath, "*", SearchOption.AllDirectories))
                {
                    var entry = Path.GetRelativePath(archive.DataPath, file).Replace('\\', '/');
                    zip.CreateEntryFromFile(file, entry);
                }
            }
            File.Move(partial, zipPath, overwrite: true);
        }
        finally
        {
            File.Delete(databaseCopy);
            File.Delete(partial);
        }
    }

    /// <summary>
    /// Ersetzt den Datenordner durch den Inhalt der Sicherung. Der bisherige Ordner bleibt
    /// unter neuem Namen erhalten.
    /// </summary>
    /// <returns>Pfad, unter dem der bisherige Datenstand aufbewahrt wird.</returns>
    public static string Restore(string dataPath, string zipPath, DateTime now)
    {
        dataPath = Path.GetFullPath(dataPath);
        var staging = dataPath + "_wird_wiederhergestellt";
        if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);

        try
        {
            Extract(zipPath, staging);
            ValidateDatabase(Path.Combine(staging, FamilyArchive.DatabaseFileName));
            Directory.CreateDirectory(Path.Combine(staging, FamilyArchive.PersonsFolderName));

            var previous = $"{dataPath}_vor_Wiederherstellung_{now:yyyy-MM-dd_HHmmss}";
            try
            {
                Directory.Move(dataPath, previous);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                throw new ArchiveException(
                    "Der Datenordner ist gerade in Benutzung. Bitte alle geöffneten Dokumente und " +
                    "Explorer-Fenster schließen und erneut versuchen.", e);
            }

            try
            {
                Directory.Move(staging, dataPath);
            }
            catch
            {
                Directory.Move(previous, dataPath);
                throw;
            }
            return previous;
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        }
    }

    private static void Extract(string zipPath, string target)
    {
        try
        {
            using var zip = ZipFile.OpenRead(zipPath);
            if (zip.GetEntry(FamilyArchive.DatabaseFileName) is null)
                throw new ArchiveException("Die Datei ist keine Ahnentafel-Sicherung.");
            zip.ExtractToDirectory(target);
        }
        catch (InvalidDataException e)
        {
            throw new ArchiveException("Die Sicherungsdatei ist beschädigt.", e);
        }
    }

    private static void ValidateDatabase(string path)
    {
        try
        {
            using var connection = FamilyArchive.OpenDatabase(path, SqliteOpenMode.ReadWrite);
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA integrity_check";
            if (command.ExecuteScalar() as string != "ok")
                throw new ArchiveException("Die Datenbank in der Sicherung ist beschädigt.");

            command.CommandText = "PRAGMA user_version";
            var version = Convert.ToInt32(command.ExecuteScalar());
            if (version < 1 || version > FamilyArchive.SchemaVersion)
                throw new ArchiveException("Die Sicherung passt nicht zu dieser Programmversion.");
        }
        catch (SqliteException e)
        {
            throw new ArchiveException("Die Datenbank in der Sicherung ist beschädigt.", e);
        }
    }
}
