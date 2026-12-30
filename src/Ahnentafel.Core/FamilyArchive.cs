using Microsoft.Data.Sqlite;

namespace Ahnentafel.Core;

/// <summary>Entfernt eine Datei oder einen Ordner (in der App: Windows-Papierkorb).</summary>
public interface IRemover
{
    void Remove(string path);
}

/// <summary>Zugriff auf Datenbank und Personenordner unterhalb des Datenordners.</summary>
public sealed partial class FamilyArchive
{
    public const string DatabaseFileName = "ahnentafel.db";
    public const string PersonsFolderName = "Personen";
    public const int SchemaVersion = 1;

    private readonly IRemover _remover;

    public string DataPath { get; }
    public string DatabasePath => Path.Combine(DataPath, DatabaseFileName);
    public string PersonsPath => Path.Combine(DataPath, PersonsFolderName);

    public FamilyArchive(string dataPath, IRemover remover)
    {
        DataPath = Path.GetFullPath(dataPath);
        _remover = remover;
        Initialize();
    }

    private void Initialize()
    {
        Directory.CreateDirectory(PersonsPath);
        using var connection = Open();
        var version = Convert.ToInt32(Scalar(connection, "PRAGMA user_version"));
        if (version > SchemaVersion)
            throw new ArchiveException("Die Daten wurden mit einer neueren Programmversion erstellt.");
        if (version == SchemaVersion) return;

        using var transaction = connection.BeginTransaction();
        Execute(connection, """
            CREATE TABLE person (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                first_names TEXT NOT NULL, call_name TEXT NOT NULL, last_name TEXT NOT NULL,
                birth_name TEXT NOT NULL, gender INTEGER NOT NULL,
                birth_date TEXT, birth_place TEXT NOT NULL,
                death_date TEXT, death_place TEXT NOT NULL, deceased_unknown INTEGER NOT NULL,
                cause_of_death TEXT NOT NULL, occupation TEXT NOT NULL, comment TEXT NOT NULL,
                father_id INTEGER REFERENCES person(id) ON DELETE SET NULL,
                mother_id INTEGER REFERENCES person(id) ON DELETE SET NULL,
                portrait_file_id INTEGER REFERENCES file(id) ON DELETE SET NULL,
                folder TEXT NOT NULL DEFAULT '');
            CREATE TABLE marriage (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                person1_id INTEGER NOT NULL REFERENCES person(id) ON DELETE CASCADE,
                person2_id INTEGER NOT NULL REFERENCES person(id) ON DELETE CASCADE,
                date TEXT, place TEXT NOT NULL, end_date TEXT, end_reason TEXT NOT NULL,
                CHECK (person1_id <> person2_id));
            CREATE TABLE disease (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                person_id INTEGER NOT NULL REFERENCES person(id) ON DELETE CASCADE,
                name TEXT NOT NULL, since TEXT NOT NULL, note TEXT NOT NULL, hereditary INTEGER NOT NULL);
            CREATE TABLE file (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                person_id INTEGER NOT NULL REFERENCES person(id) ON DELETE CASCADE,
                kind INTEGER NOT NULL, title TEXT NOT NULL, date TEXT, description TEXT NOT NULL,
                original_location TEXT NOT NULL, file_name TEXT NOT NULL);
            CREATE TABLE file_tag (
                file_id INTEGER NOT NULL REFERENCES file(id) ON DELETE CASCADE,
                tag TEXT NOT NULL,
                PRIMARY KEY (file_id, tag));
            CREATE TABLE setting (key TEXT PRIMARY KEY, value TEXT NOT NULL);
            """);
        Execute(connection, $"PRAGMA user_version = {SchemaVersion}");
        transaction.Commit();
    }

    public string? GetSetting(string key)
    {
        using var connection = Open();
        return Scalar(connection, "SELECT value FROM setting WHERE key = $key", ("$key", key)) as string;
    }

    public void SetSetting(string key, string value)
    {
        using var connection = Open();
        Execute(connection,
            "INSERT INTO setting (key, value) VALUES ($key, $value) ON CONFLICT(key) DO UPDATE SET value = $value",
            ("$key", key), ("$value", value));
    }

    // Ohne Pooling bleibt die Datenbankdatei zwischen den Zugriffen nicht gesperrt (Wiederherstellung).
    internal static SqliteConnection OpenDatabase(string path, SqliteOpenMode mode = SqliteOpenMode.ReadWriteCreate)
    {
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = mode,
            ForeignKeys = true,
            Pooling = false,
        };
        var connection = new SqliteConnection(builder.ToString());
        connection.Open();
        return connection;
    }

    private SqliteConnection Open() => OpenDatabase(DatabasePath);

    private static SqliteCommand Command(SqliteConnection connection, string sql, (string, object?)[] parameters)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return command;
    }

    private static void Execute(SqliteConnection connection, string sql, params (string, object?)[] parameters)
    {
        using var command = Command(connection, sql, parameters);
        command.ExecuteNonQuery();
    }

    private static object? Scalar(SqliteConnection connection, string sql, params (string, object?)[] parameters)
    {
        using var command = Command(connection, sql, parameters);
        return command.ExecuteScalar();
    }

    private static long Insert(SqliteConnection connection, string sql, params (string, object?)[] parameters)
    {
        Execute(connection, sql, parameters);
        return (long)Scalar(connection, "SELECT last_insert_rowid()")!;
    }

    private List<T> Query<T>(string sql, Func<SqliteDataReader, T> map)
    {
        using var connection = Open();
        using var command = Command(connection, sql, []);
        using var reader = command.ExecuteReader();
        var result = new List<T>();
        while (reader.Read()) result.Add(map(reader));
        return result;
    }
}
