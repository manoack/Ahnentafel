using System.IO;
using Ahnentafel.App.Services;
using Ahnentafel.App.Views.Dialogs;
using Ahnentafel.Core;
using Ahnentafel.Core.Tree;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;

namespace Ahnentafel.App.ViewModels;

public sealed partial class TreeViewModel : ObservableObject
{
    private readonly AppState _state;
    private bool _loading = true;

    [ObservableProperty] private long _rootId;
    [ObservableProperty] private string _rootName = "(bitte wählen)";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowAncestorLevels), nameof(ShowDescendantLevels))]
    private TreeDirection _direction;
    [ObservableProperty] private int _ancestorLevels = 4;
    [ObservableProperty] private int _descendantLevels = 4;
    [ObservableProperty] private PrintMode _printMode;
    [ObservableProperty] private double _zoom = 1;
    [ObservableProperty] private TreeLayout _layout = new();

    public IReadOnlyDictionary<long, Person> Persons => _state.Persons;
    public Func<Person, Portrait?> Portraits { get; private set; }
    public IEnumerable<int> LevelChoices { get; } = Enumerable.Range(1, TreeLayout.MaxLevels);
    public bool ShowAncestorLevels => Direction != TreeDirection.Descendants;
    public bool ShowDescendantLevels => Direction != TreeDirection.Ancestors;

    public TreeViewModel(AppState state)
    {
        _state = state;
        Portraits = Images.PortraitProvider(state);
        state.Changed += Build;
        LoadSettings();
        _loading = false;
        Build();
    }

    public void LoadSettings()
    {
        var wasLoading = _loading;
        _loading = true;
        RootId = long.TryParse(_state.Archive.GetSetting("tree.root"), out var root) ? root : 0;
        // "tree.levels" stammt aus früheren Versionen mit nur einer Ebenenzahl.
        var previous = ReadNumber("tree.levels", 4);
        AncestorLevels = ReadNumber("tree.ancestorLevels", previous);
        DescendantLevels = ReadNumber("tree.descendantLevels", previous);
        Direction = Enum.TryParse<TreeDirection>(_state.Archive.GetSetting("tree.direction"), out var d) ? d : default;
        _loading = wasLoading;
    }

    private int ReadNumber(string key, int fallback) =>
        int.TryParse(_state.Archive.GetSetting(key), out var value) ? value : fallback;

    partial void OnRootIdChanged(long value) => SettingChanged("tree.root", value.ToString());
    partial void OnAncestorLevelsChanged(int value) => SettingChanged("tree.ancestorLevels", value.ToString());
    partial void OnDescendantLevelsChanged(int value) => SettingChanged("tree.descendantLevels", value.ToString());
    partial void OnDirectionChanged(TreeDirection value) => SettingChanged("tree.direction", value.ToString());

    private void SettingChanged(string key, string value)
    {
        if (_loading) return;
        AppState.Try(() => _state.Archive.SetSetting(key, value));
        Build();
    }

    public void Build()
    {
        Portraits = Images.PortraitProvider(_state);
        RootName = _state.Persons.TryGetValue(RootId, out var root) ? root.ListName : "(bitte wählen)";
        Layout = Direction == TreeDirection.Both
            ? TreeBuilder.BuildBoth(RootId, AncestorLevels, DescendantLevels, _state.Persons.Values, _state.Marriages)
            : TreeBuilder.Build(RootId, Direction,
                Direction == TreeDirection.Ancestors ? AncestorLevels : DescendantLevels,
                _state.Persons.Values, _state.Marriages);
    }

    private string Title
    {
        get
        {
            if (!_state.Persons.TryGetValue(RootId, out var root)) return "Stammbaum";
            var kind = Direction switch
            {
                TreeDirection.Descendants => "Nachfahren",
                TreeDirection.Ancestors => "Vorfahren",
                _ => "Vorfahren und Nachfahren",
            };
            return $"{kind} von {root.FullName}";
        }
    }

    private bool CheckNotEmpty()
    {
        if (Layout.Boxes.Count > 0) return true;
        Ui.Info("Bitte zuerst eine Ausgangsperson wählen.");
        return false;
    }

    [RelayCommand]
    private void ChooseRoot()
    {
        if (PersonPickerWindow.PickOne(_state, "Ausgangsperson wählen", [], allowCreate: false) is { } id)
            RootId = id;
    }

    [RelayCommand]
    private void ZoomIn() => Zoom = Math.Min(3, Zoom * 1.2);

    [RelayCommand]
    private void ZoomOut() => Zoom = Math.Max(0.1, Zoom / 1.2);

    [RelayCommand]
    private void ZoomReset() => Zoom = 1;

    [RelayCommand]
    private void Print()
    {
        if (CheckNotEmpty()) TreePrinter.Print(Layout, Persons, Portraits, PrintMode, Title);
    }

    [RelayCommand]
    private void ExportPdf()
    {
        if (!CheckNotEmpty()) return;
        // Namen dürfen Zeichen enthalten, die in Dateinamen verboten sind (z. B. "geb. ?").
        var fileName = string.Concat(Title.Split(Path.GetInvalidFileNameChars())) + ".pdf";
        var dialog = new SaveFileDialog { Filter = "PDF|*.pdf", FileName = fileName };
        if (dialog.ShowDialog() != true) return;
        if (AppState.Try(() => TreePdfExporter.Export(dialog.FileName, Layout, Persons, Portraits, PrintMode, Title))
            && Ui.Confirm("PDF gespeichert. Jetzt öffnen?"))
            FileActions.Open(dialog.FileName);
    }

    public void OpenPerson(long id) => _state.OpenPerson(id);
}
