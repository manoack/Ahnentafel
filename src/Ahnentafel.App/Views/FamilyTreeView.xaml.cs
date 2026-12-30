using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Ahnentafel.App.ViewModels;

namespace Ahnentafel.App.Views;

public partial class FamilyTreeView : UserControl
{
    private TreeViewModel? _model;
    private Point _dragStart;
    private Point _scrollStart;
    private bool _pressed;
    private bool _dragging;

    public FamilyTreeView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach(DataContext as TreeViewModel);
    }

    private void Attach(TreeViewModel? model)
    {
        if (_model is not null) _model.PropertyChanged -= OnModelChanged;
        _model = model;
        if (model is null) return;
        model.PropertyChanged += OnModelChanged;
        Redraw();
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TreeViewModel.Layout)) Redraw();
    }

    private void Redraw()
    {
        if (_model is not null) Canvas.Show(_model.Layout, _model.Persons, _model.Portraits);
    }

    private void OnFit(object sender, RoutedEventArgs e)
    {
        if (_model is null || _model.Layout.Boxes.Count == 0) return;
        var size = Canvas.ContentSize;
        var zoom = Math.Min(Scroller.ActualWidth / size.Width, Scroller.ActualHeight / size.Height);
        _model.Zoom = Math.Clamp(zoom * 0.98, 0.1, 1);
    }

    private void OnWheel(object sender, MouseWheelEventArgs e)
    {
        if (_model is null || (Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
        (e.Delta > 0 ? _model.ZoomInCommand : _model.ZoomOutCommand).Execute(null);
        e.Handled = true;
    }

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(Scroller);
        _scrollStart = new Point(Scroller.HorizontalOffset, Scroller.VerticalOffset);
        _pressed = true;
        _dragging = false;
        Canvas.CaptureMouse();
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (!_pressed)
        {
            Canvas.Cursor = Canvas.PersonAt(e.GetPosition(Canvas)) is null ? Cursors.SizeAll : Cursors.Hand;
            return;
        }

        var delta = e.GetPosition(Scroller) - _dragStart;
        if (!_dragging && delta.Length < 5) return;
        _dragging = true;
        Scroller.ScrollToHorizontalOffset(_scrollStart.X - delta.X);
        Scroller.ScrollToVerticalOffset(_scrollStart.Y - delta.Y);
    }

    private void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        var clicked = _pressed && !_dragging;
        var position = e.GetPosition(Canvas);
        Canvas.ReleaseMouseCapture();
        _pressed = false;
        if (clicked && Canvas.PersonAt(position) is { } id) _model?.OpenPerson(id);
    }

    private void OnCaptureLost(object sender, MouseEventArgs e) => _pressed = false;
}
