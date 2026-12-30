using System.Windows;
using Ahnentafel.App.Services;
using Ahnentafel.Core;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Ahnentafel.App.ViewModels;

public sealed partial class PersonsViewModel : ObservableObject
{
    private readonly AppState _state;
    private bool _syncing;

    [ObservableProperty] private string _searchText = "";
    [ObservableProperty] private List<PersonRow> _persons = [];
    [ObservableProperty] private PersonRow? _selected;
    [ObservableProperty] private bool _hasDetail;
    [ObservableProperty] private int _detailTab;
    [ObservableProperty] private string _countText = "";

    public PersonDetailViewModel Detail { get; }

    public PersonsViewModel(AppState state)
    {
        _state = state;
        Detail = new PersonDetailViewModel(state);
        state.Changed += OnDataChanged;
        RefreshList();
    }

    private void OnDataChanged()
    {
        if (Detail.IsExisting && !_state.Persons.ContainsKey(Detail.PersonId))
        {
            Detail.Load(new Person());
            HasDetail = false;
        }
        else
        {
            Detail.Refresh();
        }
        RefreshList();
    }

    partial void OnSearchTextChanged(string value) => RefreshList();

    private void RefreshList()
    {
        _syncing = true;
        Persons = _state.Persons.Values
            .Where(p => Reports.MatchesName(p, SearchText))
            .OrderBy(p => p.LastName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(p => p.FirstNames, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(p => p.BirthDate)
            .Select(p => new PersonRow(p.Id, p.ListName))
            .ToList();
        CountText = $"{Persons.Count} von {_state.Persons.Count} Personen";
        _syncing = false;
        SyncSelection();
    }

    private void SyncSelection()
    {
        _syncing = true;
        Selected = HasDetail ? Persons.FirstOrDefault(p => p.Id == Detail.PersonId) : null;
        _syncing = false;
    }

    partial void OnSelectedChanged(PersonRow? value)
    {
        if (_syncing || value is null || (HasDetail && value.Id == Detail.PersonId)) return;
        if (Detail.ConfirmDiscard())
            Show(value.Id);
        else
            // Die Liste übernimmt das Zurücksetzen erst nach der laufenden Auswahl.
            Application.Current.Dispatcher.BeginInvoke(SyncSelection);
    }

    private void Show(long id)
    {
        if (!_state.Persons.TryGetValue(id, out var person)) return;
        Detail.Load(person);
        HasDetail = true;
        SyncSelection();
    }

    public bool Open(long id)
    {
        if (HasDetail && Detail.PersonId == id) return true;
        if (!Detail.ConfirmDiscard()) return false;
        SearchText = "";
        Show(id);
        return true;
    }

    public void Close()
    {
        HasDetail = false;
        Detail.Load(new Person());
        SyncSelection();
    }

    [RelayCommand]
    private void New()
    {
        if (!Detail.ConfirmDiscard()) return;
        Detail.Load(new Person());
        HasDetail = true;
        DetailTab = 0;
        SyncSelection();
    }

    [RelayCommand]
    private void Delete()
    {
        if (!HasDetail || !_state.Persons.TryGetValue(Detail.PersonId, out var person)) return;
        if (!WindowsRemover.ConfirmRemoval($"{person.FullName} mit allen Bildern und Unterlagen",
                _state.Archive.DataPath))
            return;
        Detail.IsDirty = false;
        _state.Run(() => _state.Archive.DeletePerson(person.Id));
    }

    [RelayCommand]
    private void ShowInTree()
    {
        if (HasDetail && Detail.IsExisting) _state.ShowInTree(Detail.PersonId);
    }
}
