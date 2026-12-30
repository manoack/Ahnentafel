using PdfSharp;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace Ahnentafel.Core.Tree;

public enum PrintMode { SinglePage, MultiplePages }

public static class TreePdfExporter
{
    private const double PointsPerUnit = 72.0 / 96.0;
    private const double Margin = 28;
    private const double HeaderHeight = 18;

    public static void Export(
        string path, TreeLayout layout, IReadOnlyDictionary<long, Person> persons,
        Func<Person, Portrait?> portraits, PrintMode mode, string title)
    {
        if (layout.Boxes.Count == 0) throw new ArchiveException("Der Stammbaum ist leer.");

        using var document = new PdfDocument();
        document.Info.Title = title;
        using var images = new ImageCache();

        if (mode == PrintMode.SinglePage)
        {
            var landscape = layout.Width >= layout.Height;
            AddPage(layout.Width, layout.Height, landscape, new LayoutRect(0, 0, layout.Width, layout.Height),
                (availableWidth, availableHeight) => Math.Min(PointsPerUnit,
                    Math.Min(availableWidth / layout.Width, availableHeight / layout.Height)),
                title);
        }
        else
        {
            var (width, height) = PageSize(landscape: true);
            var pages = TreePaginator.Paginate(layout,
                (width - 2 * Margin) / PointsPerUnit, (height - 2 * Margin - HeaderHeight) / PointsPerUnit);
            foreach (var page in pages)
                AddPage(page.Area.Width, page.Area.Height, true, page.Area, (_, _) => PointsPerUnit,
                    $"{title} – Zeile {page.Row}, Spalte {page.Column}");
        }

        try
        {
            document.Save(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new ArchiveException("Die PDF-Datei konnte nicht gespeichert werden. Ist sie noch geöffnet?", e);
        }

        void AddPage(double contentWidth, double contentHeight, bool landscape, LayoutRect area,
            Func<double, double, double> scaleFor, string header)
        {
            var (width, height) = PageSize(landscape);
            var page = document.AddPage();
            page.Width = XUnit.FromPoint(width);
            page.Height = XUnit.FromPoint(height);

            using var graphics = XGraphics.FromPdfPage(page);
            graphics.DrawString(header, TreeFonts.Get(10), XBrushes.Black, new XPoint(Margin, Margin + 8));

            var scale = scaleFor(width - 2 * Margin, height - 2 * Margin - HeaderHeight);
            var state = graphics.Save();
            graphics.TranslateTransform(Margin, Margin + HeaderHeight);
            graphics.ScaleTransform(scale);
            // Etwas Rand, damit die Rahmen der äußeren Kästchen vollständig erscheinen.
            graphics.IntersectClip(new XRect(-1.5, -1, contentWidth + 3, contentHeight + 1.5));
            graphics.TranslateTransform(-area.X, -area.Y);
            TreeRenderer.Draw(layout, persons, portraits, new PdfCanvas(graphics, images));
            graphics.Restore(state);
        }
    }

    private static (double Width, double Height) PageSize(bool landscape)
    {
        var size = PageSizeConverter.ToSize(PdfSharp.PageSize.A4);
        return landscape ? (size.Height, size.Width) : (size.Width, size.Height);
    }

    private sealed class ImageCache : IDisposable
    {
        private readonly Dictionary<long, (MemoryStream Stream, XImage Image)> _images = [];

        public XImage Get(long key, Portrait portrait)
        {
            if (!_images.TryGetValue(key, out var entry))
            {
                var stream = new MemoryStream(portrait.Jpeg);
                _images[key] = entry = (stream, XImage.FromStream(stream));
            }
            return entry.Image;
        }

        public void Dispose()
        {
            foreach (var (stream, image) in _images.Values)
            {
                image.Dispose();
                stream.Dispose();
            }
        }
    }

    private sealed class PdfCanvas(XGraphics graphics, ImageCache images) : ITreeCanvas
    {
        private readonly XPen _line = new(XColor.FromArgb(120, 120, 120), 1.2);

        public void DrawBox(LayoutRect bounds, bool isRoot, bool isSpouse, bool isRepeated)
        {
            var pen = new XPen(XColor.FromArgb(60, 60, 60), isRoot ? 2.2 : 1);
            if (isRepeated) pen.DashStyle = XDashStyle.Dash;
            XBrush fill = isSpouse ? new XSolidBrush(XColor.FromArgb(242, 242, 242)) : XBrushes.White;
            graphics.DrawRectangle(pen, fill, bounds.X, bounds.Y, bounds.Width, bounds.Height);
        }

        public void DrawLine(double x1, double y1, double x2, double y2) =>
            graphics.DrawLine(_line, x1, y1, x2, y2);

        public void DrawText(string text, double x, double y, double maxWidth, double fontSize,
            int boldStart, int boldLength)
        {
            double Width(string value) => TreeFonts.Width(graphics, value, fontSize, boldStart, boldLength);

            if (Width(text) > maxWidth)
            {
                var length = text.Length;
                while (length > 0 && Width(text[..length] + "…") > maxWidth) length--;
                text = text[..length] + "…";
            }
            foreach (var (part, font) in TreeFonts.Parts(text, fontSize, boldStart, boldLength))
            {
                graphics.DrawString(part, font, XBrushes.Black, new XPoint(x, y + fontSize));
                x += graphics.MeasureString(part, font).Width;
            }
        }

        public void DrawImage(long personId, Portrait portrait, LayoutRect bounds) =>
            graphics.DrawImage(images.Get(personId, portrait), bounds.X, bounds.Y, bounds.Width, bounds.Height);
    }
}
