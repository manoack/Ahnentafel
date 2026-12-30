using System.Windows.Input;
using Ahnentafel.App.Services;
using Ahnentafel.Core;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;

namespace Ahnentafel.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    private const int PersonsTab = 0;
    private const int TreeTab = 1;
    private readonly AppState _state;

    [ObservableProperty] private int _selectedTab;

    public PersonsViewModel Persons { get; }
    public TreeViewModel Tree { get; }
    public SearchViewModel Search { get; }
    public DiseasesViewModel Diseases { get; }
    public AnniversariesViewModel Anniversaries { get; }
    public string DataPath => _state.Archive.DataPath;

    public MainViewModel(AppState state)
    {
        _state = state;
        Persons = new PersonsViewModel(state);
        Tree = new TreeViewModel(state);
        Search = new SearchViewModel(state);
        Diseases = new DiseasesViewModel(state);
        Anniversaries = new AnniversariesViewModel(state);

        state.OpenPerson = id =>
        {
            if (Persons.Open(id)) SelectedTab = PersonsTab;
        };
        state.ShowInTree = id =>
        {
            Tree.RootId = id;
            SelectedTab = TreeTab;
        };
    }

    partial void OnSelectedTabChanged(int value)
    {
        // Das aktuelle Datum kann sich bei lange geöffneter Anwendung geändert haben.
        Anniversaries.Refresh();
    }

    [RelayCommand]
    private void CreateBackup()
    {
        if (!Persons.Detail.ConfirmDiscard()) return;
        var dialog = new SaveFileDialog
        {
            Filter = "Ahnentafel-Sicherung|*.zip",
            FileName = $"Ahnentafel_{DateTime.Now:yyyy-MM-dd}.zip",
        };
        if (dialog.ShowDialog() != true) return;

        Mouse.OverrideCursor = Cursors.Wait;
        var success = AppState.Try(() => BackupService.CreateBackup(_state.Archive, dialog.FileName));
        Mouse.OverrideCursor = null;
        if (success) Ui.Info($"Sicherung gespeichert:\n{dialog.FileName}");
    }

    [RelayCommand]
    private void RestoreBackup()
    {
        if (!Persons.Detail.ConfirmDiscard()) return;
        var dialog = new OpenFileDialog { Filter = "Ahnentafel-Sicherung|*.zip" };
        if (dialog.ShowDialog() != true) return;
        if (!Ui.Confirm("Alle aktuellen Daten durch den Stand der Sicherung ersetzen?\n\n" +
                        "Der bisherige Datenordner bleibt unter neuem Namen erhalten."))
            return;

        string? previous = null;
        Mouse.OverrideCursor = Cursors.Wait;
        var success = AppState.Try(() =>
            previous = BackupService.Restore(_state.Archive.DataPath, dialog.FileName, DateTime.Now));
        Mouse.OverrideCursor = null;
        if (!success) return;

        Persons.Close();
        Diseases.Reset();
        AppState.Try(() =>
        {
            _state.Reload();
            Tree.LoadSettings();
            Tree.Build();
        });
        Ui.Info($"Die Sicherung wurde wiederhergestellt.\n\nDer bisherige Stand liegt unter:\n{previous}");
    }

    [RelayCommand]
    private void OpenDataFolder() => FileActions.Open(_state.Archive.DataPath);
}
