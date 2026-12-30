using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Ahnentafel.App.Views;

/// <summary>Führt bei Doppelklick auf eine Listenzeile ein Kommando mit dem Zeileninhalt aus.</summary>
public static class RowDoubleClick
{
    public static readonly DependencyProperty CommandProperty = DependencyProperty.RegisterAttached(
        "Command", typeof(ICommand), typeof(RowDoubleClick), new PropertyMetadata(null, OnCommandChanged));

    public static ICommand? GetCommand(DependencyObject element) => (ICommand?)element.GetValue(CommandProperty);

    public static void SetCommand(DependencyObject element, ICommand? value) =>
        element.SetValue(CommandProperty, value);

    private static void OnCommandChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not ItemsControl control) return;
        control.MouseDoubleClick -= OnDoubleClick;
        control.MouseDoubleClick += OnDoubleClick;
    }

    private static void OnDoubleClick(object sender, MouseButtonEventArgs e)
    {
        var control = (ItemsControl)sender;
        if (ItemsControl.ContainerFromElement(control, (DependencyObject)e.OriginalSource)
                is FrameworkElement { DataContext: var item } &&
            GetCommand(control) is { } command && command.CanExecute(item))
        {
            command.Execute(item);
            e.Handled = true;
        }
    }
}
