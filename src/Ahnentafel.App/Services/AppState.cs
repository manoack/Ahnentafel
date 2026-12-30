using System.IO;
using System.Windows;
using Ahnentafel.Core;
using Microsoft.Data.Sqlite;

namespace Ahnentafel.App.Services;

/// <summary>Gemeinsamer Datenstand aller Ansichten. Nach jeder Änderung wird neu geladen.</summary>
public sealed class AppState
{
    public FamilyArchive Archive { get; }
    public Dictionary<long, Person> Persons { get; private set; } = [];
    public List<Marriage> Marriages { get; private set; } = [];
    public List<Disease> Diseases { get; private set; } = [];
    public List<StoredFile> Files { get; private set; } = [];

    public event Action? Changed;

    /// <summary>Wird von der Hauptansicht gesetzt, um zu einer Person zu springen.</summary>
    public Action<long> OpenPerson { get; set; } = _ => { };
    public Action<long> ShowInTree { get; set; } = _ => { };

    public AppState(FamilyArchive archive)
    {
        Archive = archive;
        Load();
    }

    private void Load()
    {
        Persons = Archive.LoadPersons().ToDictionary(p => p.Id);
        Marriages = Archive.LoadMarriages();
        Diseases = Archive.LoadDiseases();
        Files = Archive.LoadFiles();
    }

    public void Reload()
    {
        Load();
        Changed?.Invoke();
    }

    /// <summary>Führt eine Änderung aus, meldet Fehler und lädt anschließend neu.</summary>
    public bool Run(Action action)
    {
        var success = Try(action);
        Try(Reload);
        return success;
    }

    public static bool Try(Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception e) when (e is ArchiveException or IOException or UnauthorizedAccessException or SqliteException)
        {
            Ui.Error(e.Message);
            return false;
        }
    }

    public string NameOf(long? personId) =>
        personId is { } id && Persons.TryGetValue(id, out var p) ? p.ListName : "";

    public IEnumerable<string> AllTags =>
        Files.SelectMany(f => f.Tags).Distinct(StringComparer.CurrentCultureIgnoreCase)
            .Order(StringComparer.CurrentCultureIgnoreCase);

    public IEnumerable<string> AllDiseaseNames =>
        Diseases.Select(d => d.Name).Distinct(StringComparer.CurrentCultureIgnoreCase)
            .Order(StringComparer.CurrentCultureIgnoreCase);
}

public static class Ui
{
    private const string Title = "Ahnentafel";

    private static Window? Owner => Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive);

    private static MessageBoxResult Show(string text, MessageBoxButton buttons, MessageBoxImage image,
        MessageBoxResult defaultResult) =>
        Owner is { } owner
            ? MessageBox.Show(owner, text, Title, buttons, image, defaultResult)
            : MessageBox.Show(text, Title, buttons, image, defaultResult);

    public static void Error(string text) =>
        Show(text, MessageBoxButton.OK, MessageBoxImage.Warning, MessageBoxResult.OK);

    public static void Info(string text) =>
        Show(text, MessageBoxButton.OK, MessageBoxImage.Information, MessageBoxResult.OK);

    public static bool Confirm(string text) =>
        Show(text, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    public static MessageBoxResult YesNoCancel(string text) =>
        Show(text, MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Cancel);
}
