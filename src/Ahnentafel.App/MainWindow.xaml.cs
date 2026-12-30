using System.ComponentModel;
using System.Reflection;
using System.Windows;
using System.Windows.Input;
using Ahnentafel.App.Services;
using Ahnentafel.App.ViewModels;

namespace Ahnentafel.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _model;

    public MainWindow(AppState state)
    {
        InitializeComponent();
        var buildDate = typeof(MainWindow).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .First(a => a.Key == "BuildDate").Value;
        Title = $"Ahnentafel – Build {buildDate}";
        DataContext = _model = new MainViewModel(state);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key != Key.S || Keyboard.Modifiers != ModifierKeys.Control) return;

        var persons = _model.Persons;
        if (persons.HasDetail && (persons.Detail.IsDirty || !persons.Detail.IsExisting))
            persons.Detail.SaveCommand.Execute(null);
        e.Handled = true;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (!_model.Persons.Detail.ConfirmDiscard()) e.Cancel = true;
    }
}