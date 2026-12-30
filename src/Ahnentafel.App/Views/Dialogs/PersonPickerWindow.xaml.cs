using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Ahnentafel.App.Services;
using Ahnentafel.App.ViewModels;
using Ahnentafel.Core;

namespace Ahnentafel.App.Views.Dialogs;

public partial class PersonPickerWindow : Window
{
    private readonly AppState _state;
    private readonly HashSet<long> _excluded;
    private readonly HashSet<long> _selected = [];
    private bool _filtering;

    private PersonPickerWindow(AppState state, string title, IEnumerable<long> exclude, bool multiple,
        bool allowCreate, Gender preferredGender)
    {
        InitializeComponent();
        _state = state;
        _excluded = [.. exclude];
        Title = title;
        Owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive);
        List.SelectionMode = multiple ? SelectionMode.Multiple : SelectionMode.Single;
        CreateBox.Visibility = allowCreate ? Visibility.Visible : Visibility.Collapsed;
        GenderBox.ItemsSource = Choices.Genders;
        GenderBox.SelectedValue = preferredGender;
        Filter();
        SearchBox.Focus();
    }

    public static long? PickOne(AppState state, string title, IEnumerable<long> exclude,
        Gender preferredGender = Gender.Unknown, bool allowCreate = true)
    {
        var window = new PersonPickerWindow(state, title, exclude, false, allowCreate, preferredGender);
        return window.ShowDialog() == true ? window._selected.First() : null;
    }

    public static List<long> PickMany(AppState state, string title, IEnumerable<long> exclude)
    {
        var window = new PersonPickerWindow(state, title, exclude, true, false, Gender.Unknown);
        return window.ShowDialog() == true ? [.. window._selected] : [];
    }

    private void Filter()
    {
        _filtering = true;
        var rows = _state.Persons.Values
            .Where(p => !_excluded.Contains(p.Id) && Reports.MatchesName(p, SearchBox.Text))
            .OrderBy(p => p.LastName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(p => p.FirstNames, StringComparer.CurrentCultureIgnoreCase)
            .Select(p => new PersonRow(p.Id, p.ListName))
            .ToList();
        List.ItemsSource = rows;

        // Eine Mehrfachauswahl bleibt beim Filtern erhalten.
        if (List.SelectionMode == SelectionMode.Multiple)
            foreach (var row in rows.Where(r => _selected.Contains(r.Id)))
                List.SelectedItems.Add(row);
        else
            _selected.Clear();
        _filtering = false;
    }

    private void OnSearch(object sender, TextChangedEventArgs e) => Filter();

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_filtering) return;
        foreach (PersonRow row in e.RemovedItems) _selected.Remove(row.Id);
        foreach (PersonRow row in e.AddedItems) _selected.Add(row.Id);
    }

    private void OnAccept(object sender, RoutedEventArgs e)
    {
        if (_selected.Count == 0)
            Ui.Info("Bitte eine Person auswählen.");
        else
            DialogResult = true;
    }

    private void OnDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (List.SelectionMode == SelectionMode.Single && _selected.Count == 1 &&
            ItemsControl.ContainerFromElement(List, (DependencyObject)e.OriginalSource) is ListBoxItem)
            DialogResult = true;
    }

    private void OnCreate(object sender, RoutedEventArgs e)
    {
        var person = new Person
        {
            FirstNames = FirstNamesBox.Text,
            LastName = LastNameBox.Text,
            Gender = (Gender)GenderBox.SelectedValue,
        };
        if (!_state.Run(() => _state.Archive.SavePerson(person)) || person.Id == 0) return;
        _selected.Clear();
        _selected.Add(person.Id);
        DialogResult = true;
    }
}
