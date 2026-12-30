using System.Windows;
using System.Windows.Controls;
using Ahnentafel.App.Services;
using Ahnentafel.Core;

namespace Ahnentafel.App.Views.Dialogs;

public partial class FileEditWindow : Window
{
    private readonly StoredFile _file;

    private FileEditWindow(AppState state, StoredFile file, string fileName)
    {
        InitializeComponent();
        Owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive);
        _file = file;
        Title = fileName;
        if (file.Kind == FileKind.Document) TitleLabel.Text = "Bezeichnung *";
        TitleBox.Text = file.Title;
        TagsBox.Text = file.TagText;
        ExistingTags.ItemsSource = state.AllTags.ToList();
        DateBox.Text = file.Date?.ToString() ?? "";
        DescriptionBox.Text = file.Description;
        LocationBox.Text = file.OriginalLocation;
        Loaded += (_, _) =>
        {
            TitleBox.Focus();
            TitleBox.SelectAll();
        };
    }

    /// <summary>Trägt die Eingaben in <paramref name="file"/> ein, wenn bestätigt wird.</summary>
    public static bool Edit(AppState state, StoredFile file, string fileName) =>
        new FileEditWindow(state, file, fileName).ShowDialog() == true;

    private void OnTagChosen(object sender, SelectionChangedEventArgs e)
    {
        if (ExistingTags.SelectedItem is not string tag) return;
        var tags = StoredFile.ParseTags(TagsBox.Text + "," + tag);
        TagsBox.Text = string.Join(", ", tags);
        ExistingTags.SelectedItem = null;
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (_file.Kind == FileKind.Document && string.IsNullOrWhiteSpace(TitleBox.Text))
        {
            Ui.Info("Dokumente brauchen eine Bezeichnung.");
            return;
        }
        if (!PartialDate.TryParse(DateBox.Text, out var date))
        {
            Ui.Error("Datum bitte als JJJJ, MM.JJJJ oder TT.MM.JJJJ eingeben.");
            return;
        }

        _file.Title = TitleBox.Text.Trim();
        _file.Tags = StoredFile.ParseTags(TagsBox.Text);
        _file.Date = date;
        _file.Description = DescriptionBox.Text;
        _file.OriginalLocation = LocationBox.Text;
        DialogResult = true;
    }
}
