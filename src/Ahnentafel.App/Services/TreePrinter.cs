using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Ahnentafel.App.Views;
using Ahnentafel.Core;
using Ahnentafel.Core.Tree;

namespace Ahnentafel.App.Services;

public static class TreePrinter
{
    private const double Margin = 38;
    private const double HeaderHeight = 22;

    public static void Print(TreeLayout layout, IReadOnlyDictionary<long, Person> persons,
        Func<Person, Portrait?> portraits, PrintMode mode, string title)
    {
        try
        {
            var dialog = new PrintDialog();
            dialog.PrintTicket.PageOrientation = mode == PrintMode.SinglePage && layout.Height > layout.Width
                ? PageOrientation.Portrait
                : PageOrientation.Landscape;
            if (dialog.ShowDialog() != true) return;

            var size = new Size(dialog.PrintableAreaWidth, dialog.PrintableAreaHeight);
            dialog.PrintDocument(new Paginator(layout, persons, portraits, mode, title, size), title);
        }
        catch (Exception e) when (e is PrintSystemException or InvalidOperationException)
        {
            Ui.Error("Drucken nicht möglich: " + e.Message);
        }
    }

    private sealed class Paginator : DocumentPaginator
    {
        private readonly TreeLayout _layout;
        private readonly IReadOnlyDictionary<long, Person> _persons;
        private readonly Func<Person, Portrait?> _portraits;
        private readonly string _title;
        private readonly List<(LayoutRect Area, double Scale, string Header)> _pages;

        public Paginator(TreeLayout layout, IReadOnlyDictionary<long, Person> persons,
            Func<Person, Portrait?> portraits, PrintMode mode, string title, Size pageSize)
        {
            _layout = layout;
            _persons = persons;
            _portraits = portraits;
            _title = title;
            PageSize = pageSize;

            var width = pageSize.Width - 2 * Margin;
            var height = pageSize.Height - 2 * Margin - HeaderHeight;
            _pages = mode == PrintMode.SinglePage
                ?
                [
                    (new LayoutRect(0, 0, layout.Width, layout.Height),
                        Math.Min(1, Math.Min(width / layout.Width, height / layout.Height)), _title),
                ]
                : TreePaginator.Paginate(layout, width, height)
                    .Select(p => (p.Area, 1.0, $"{_title} – Zeile {p.Row}, Spalte {p.Column}"))
                    .ToList();
        }

        public override bool IsPageCountValid => true;
        public override int PageCount => _pages.Count;
        public override Size PageSize { get; set; }
        public override IDocumentPaginatorSource? Source => null;

        public override DocumentPage GetPage(int pageNumber)
        {
            var (area, scale, header) = _pages[pageNumber];
            var visual = new DrawingVisual();
            using (var context = visual.RenderOpen())
            {
                var canvas = new WpfTreeCanvas(context, 1);
                canvas.DrawText(header, Margin, Margin, PageSize.Width - 2 * Margin, 13, bold: false);

                context.PushTransform(new TranslateTransform(Margin, Margin + HeaderHeight));
                context.PushTransform(new ScaleTransform(scale, scale));
                // Etwas Rand, damit die Rahmen der äußeren Kästchen vollständig erscheinen.
                context.PushClip(new RectangleGeometry(new Rect(-1.5, -1, area.Width + 3, area.Height + 1.5)));
                context.PushTransform(new TranslateTransform(-area.X, -area.Y));
                TreeRenderer.Draw(_layout, _persons, _portraits, canvas);
                context.Pop();
                context.Pop();
                context.Pop();
                context.Pop();
            }
            var bounds = new Rect(PageSize);
            return new DocumentPage(visual, PageSize, bounds, bounds);
        }
    }
}
