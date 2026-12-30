using System.Windows;
using System.Windows.Media;
using Ahnentafel.Core;
using Ahnentafel.Core.Tree;

namespace Ahnentafel.App.Views;

/// <summary>Zeichnet den Stammbaum auf einen WPF-DrawingContext (Bildschirm und Druck).</summary>
public sealed class WpfTreeCanvas(DrawingContext context, double pixelsPerDip) : ITreeCanvas
{
    private static readonly Pen LinePen = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(120, 120, 120)), 1.2));
    private static readonly Brush BorderBrush = Frozen(new SolidColorBrush(Color.FromRgb(60, 60, 60)));
    private static readonly Brush SpouseBrush = Frozen(new SolidColorBrush(Color.FromRgb(242, 242, 242)));
    private static readonly Typeface Regular = new("Segoe UI");
    private static readonly Typeface Bold =
        new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    private static T Frozen<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }

    public void DrawBox(LayoutRect bounds, bool isRoot, bool isSpouse, bool isRepeated)
    {
        var pen = new Pen(BorderBrush, isRoot ? 2.2 : 1);
        if (isRepeated) pen.DashStyle = DashStyles.Dash;
        context.DrawRectangle(isSpouse ? SpouseBrush : Brushes.White, pen, ToRect(bounds));
    }

    public void DrawLine(double x1, double y1, double x2, double y2) =>
        context.DrawLine(LinePen, new Point(x1, y1), new Point(x2, y2));

    public void DrawText(string text, double x, double y, double maxWidth, double fontSize, bool bold)
    {
        var formatted = new FormattedText(text, System.Globalization.CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight, bold ? Bold : Regular, fontSize, Brushes.Black, pixelsPerDip)
        {
            MaxTextWidth = Math.Max(1, maxWidth),
            MaxLineCount = 1,
            Trimming = TextTrimming.CharacterEllipsis,
        };
        context.DrawText(formatted, new Point(x, y));
    }

    public void DrawImage(long personId, Portrait portrait, LayoutRect bounds)
    {
        using var stream = new System.IO.MemoryStream(portrait.Jpeg);
        var image = System.Windows.Media.Imaging.BitmapFrame.Create(stream,
            System.Windows.Media.Imaging.BitmapCreateOptions.None,
            System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
        context.DrawImage(image, ToRect(bounds));
    }

    private static Rect ToRect(LayoutRect r) => new(r.X, r.Y, r.Width, r.Height);
}

public sealed class TreeCanvas : FrameworkElement
{
    private const double Padding = 20;

    private TreeLayout _layout = new();
    private IReadOnlyDictionary<long, Person> _persons = new Dictionary<long, Person>();
    private Func<Person, Portrait?> _portraits = _ => null;

    public void Show(TreeLayout layout, IReadOnlyDictionary<long, Person> persons, Func<Person, Portrait?> portraits)
    {
        _layout = layout;
        _persons = persons;
        _portraits = portraits;
        InvalidateMeasure();
        InvalidateVisual();
    }

    public Size ContentSize => new(_layout.Width + 2 * Padding, _layout.Height + 2 * Padding);

    public long? PersonAt(Point point) =>
        _layout.Boxes.FirstOrDefault(b => b.Bounds.Contains(point.X - Padding, point.Y - Padding))?.PersonId;

    protected override Size MeasureOverride(Size availableSize) => ContentSize;

    protected override void OnRender(DrawingContext context)
    {
        // Hintergrund, damit auch die Zwischenräume Mausereignisse erhalten.
        context.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        context.PushTransform(new TranslateTransform(Padding, Padding));
        TreeRenderer.Draw(_layout, _persons, _portraits,
            new WpfTreeCanvas(context, VisualTreeHelper.GetDpi(this).PixelsPerDip));
        context.Pop();
    }
}
