using System.Globalization;
using Ahnentafel.App.Services;
using Ahnentafel.App.Views.Dialogs;
using Ahnentafel.Core;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Ahnentafel.App.ViewModels;

public sealed partial class TagChoice(string name, bool isSelected, Action changed) : ObservableObject
{
    public string Name { get; } = name;

    [ObservableProperty] private bool _isSelected = isSelected;

    partial void OnIsSelectedChanged(bool value) => changed();
}

public sealed record SearchRow(StoredFile File, long PersonId, string Person)
{
    public string Kind => File.Kind == FileKind.Picture ? "Bild" : "Dokument";
}

public sealed partial class SearchViewModel : ObservableObject
{
    private readonly AppState _state;

    [ObservableProperty] private string _searchText = "";
    [ObservableProperty] private bool _includePictures;
    [ObservableProperty] private List<TagChoice> _tags = [];
    [ObservableProperty] private List<SearchRow> _results = [];

    public SearchViewModel(AppState state)
    {
        _state = state;
        state.Changed += Refresh;
        Refresh();
    }

    partial void OnSearchTextChanged(string value) => Search();
    partial void OnIncludePicturesChanged(bool value) => Search();

    private void Refresh()
    {
        var selected = Tags.Where(t => t.IsSelected).Select(t => t.Name)
            .ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        Tags = _state.AllTags.Select(t => new TagChoice(t, selected.Contains(t), Search)).ToList();
        Search();
    }

    private void Search()
    {
        var selected = Tags.Where(t => t.IsSelected).Select(t => t.Name).ToList();
        Results = Reports.SearchFiles(_state.Files, selected, SearchText, IncludePictures)
            .Where(f => _state.Persons.ContainsKey(f.PersonId))
            .Select(f => (File: f, Person: _state.Persons[f.PersonId]))
            .OrderBy(x => x.File.DisplayTitle, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(x => x.Person.LastName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(x => x.Person.FirstNames, StringComparer.CurrentCultureIgnoreCase)
            .Select(x => new SearchRow(x.File, x.Person.Id, x.Person.ListName))
            .ToList();
    }

    [RelayCommand]
    private void Open(SearchRow? row)
    {
        if (row is not null)
            FileActions.Open(_state.Archive.GetFilePath(_state.Persons[row.PersonId], row.File));
    }

    [RelayCommand]
    private void ShowPerson(SearchRow? row)
    {
        if (row is not null) _state.OpenPerson(row.PersonId);
    }
}

public sealed record DiseaseGroupRow(string Name, int Count);

public sealed record DiseaseRow(long PersonId, string Relation, string Person, Disease Disease);

public sealed partial class DiseasesViewModel : ObservableObject
{
    private readonly AppState _state;
    private long _rootId;

    [ObservableProperty] private bool _onlyHereditary;
    [ObservableProperty] private List<DiseaseGroupRow> _groups = [];
    [ObservableProperty] private DiseaseGroupRow? _selectedGroup;
    [ObservableProperty] private List<DiseaseRow> _affected = [];
    [ObservableProperty] private string _rootName = "(bitte wählen)";
    [ObservableProperty] private List<DiseaseRow> _ancestors = [];

    public DiseasesViewModel(AppState state)
    {
        _state = state;
        state.Changed += Refresh;
        Refresh();
    }

    partial void OnOnlyHereditaryChanged(bool value) => Refresh();
    partial void OnSelectedGroupChanged(DiseaseGroupRow? value) => ShowAffected();

    private IEnumerable<Disease> Filtered => _state.Diseases.Where(d => !OnlyHereditary || d.Hereditary);

    private void Refresh()
    {
        var selected = SelectedGroup?.Name;
        Groups = Filtered
            .GroupBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(g => new DiseaseGroupRow(g.Key, g.Select(d => d.PersonId).Distinct().Count()))
            .OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        SelectedGroup = Groups.FirstOrDefault(
            g => string.Equals(g.Name, selected, StringComparison.CurrentCultureIgnoreCase));
        ShowAffected();
        ShowAncestors();
    }

    private void ShowAffected() =>
        Affected = Filtered
            .Where(d => string.Equals(d.Name, SelectedGroup?.Name, StringComparison.CurrentCultureIgnoreCase)
                        && _state.Persons.ContainsKey(d.PersonId))
            .OrderBy(d => _state.Persons[d.PersonId].LastName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(d => _state.Persons[d.PersonId].FirstNames, StringComparer.CurrentCultureIgnoreCase)
            .Select(d => new DiseaseRow(d.PersonId, "", _state.Persons[d.PersonId].ListName, d))
            .ToList();

    private void ShowAncestors()
    {
        RootName = _state.Persons.TryGetValue(_rootId, out var root) ? root.ListName : "(bitte wählen)";
        Ancestors = Reports.AncestorDiseases(_rootId, _state.Persons.Values, Filtered)
            .Select(a => new DiseaseRow(a.Person.Id, a.Relation, a.Person.ListName, a.Disease))
            .ToList();
    }

    [RelayCommand]
    private void ChooseRoot()
    {
        if (PersonPickerWindow.PickOne(_state, "Person wählen", [], allowCreate: false) is not { } id) return;
        _rootId = id;
        ShowAncestors();
    }

    public void Reset()
    {
        _rootId = 0;
        ShowAncestors();
    }

    [RelayCommand]
    private void ShowPerson(DiseaseRow? row)
    {
        if (row is not null) _state.OpenPerson(row.PersonId);
    }
}

public sealed partial class AnniversariesViewModel : ObservableObject
{
    private const string DaysKey = "anniversaries.days";
    private readonly AppState _state;

    [ObservableProperty] private string _days = "30";
    [ObservableProperty] private List<Anniversary> _items = [];

    public AnniversariesViewModel(AppState state)
    {
        _state = state;
        state.Changed += Refresh;
        _days = state.Archive.GetSetting(DaysKey) ?? "30";
        Refresh();
    }

    partial void OnDaysChanged(string value)
    {
        if (ParseDays(value) is not null) AppState.Try(() => _state.Archive.SetSetting(DaysKey, value.Trim()));
        Refresh();
    }

    private static int? ParseDays(string text) =>
        int.TryParse(text, NumberStyles.Integer, CultureInfo.CurrentCulture, out var days) && days is >= 0 and <= 366
            ? days
            : null;

    public void Refresh()
    {
        Items = ParseDays(Days) is { } days
            ? Reports.Anniversaries(_state.Persons.Values, _state.Marriages,
                DateOnly.FromDateTime(DateTime.Today), days)
            : [];
    }

    [RelayCommand]
    private void ShowPerson(Anniversary? item)
    {
        if (item is not null) _state.OpenPerson(item.PersonId);
    }
}
