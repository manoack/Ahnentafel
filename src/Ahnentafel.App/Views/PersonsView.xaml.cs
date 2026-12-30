using System.Windows;
using System.Windows.Controls;
using Ahnentafel.App.ViewModels;
using Ahnentafel.Core;

namespace Ahnentafel.App.Views;

public partial class PersonsView : UserControl
{
    public PersonsView()
    {
        InitializeComponent();
        PersonList.SelectionChanged += (_, _) =>
        {
            if (PersonList.SelectedItem is { } item) PersonList.ScrollIntoView(item);
        };
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        if (sender is not FrameworkElement { Tag: FileKind kind } ||
            e.Data.GetData(DataFormats.FileDrop) is not string[] paths ||
            DataContext is not PersonsViewModel model)
            return;
        // Nach Abschluss der Drag-Operation importieren, damit der Explorer nicht auf den Dialog wartet.
        Dispatcher.BeginInvoke(() => model.Detail.Import(kind, paths));
    }
}
