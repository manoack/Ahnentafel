using System.Windows;
using Ahnentafel.App.Services;
using Ahnentafel.Core;

namespace Ahnentafel.App.Views.Dialogs;

public partial class DiseaseWindow : Window
{
    private readonly AppState _state;
    private readonly Disease _disease;

    private DiseaseWindow(AppState state, Disease disease)
    {
        InitializeComponent();
        Owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive);
        _state = state;
        _disease = disease;
        NameBox.ItemsSource = state.AllDiseaseNames.ToList();
        NameBox.Text = disease.Name;
        SinceBox.Text = disease.Since;
        NoteBox.Text = disease.Note;
        HereditaryBox.IsChecked = disease.Hereditary;
        Loaded += (_, _) => NameBox.Focus();
    }

    public static void Edit(AppState state, Disease disease) => new DiseaseWindow(state, disease).ShowDialog();

    private void OnSave(object sender, RoutedEventArgs e)
    {
        var disease = new Disease
        {
            Id = _disease.Id,
            PersonId = _disease.PersonId,
            Name = NameBox.Text,
            Since = SinceBox.Text,
            Note = NoteBox.Text,
            Hereditary = HereditaryBox.IsChecked == true,
        };
        if (_state.Run(() => _state.Archive.SaveDisease(disease))) DialogResult = true;
    }
}
