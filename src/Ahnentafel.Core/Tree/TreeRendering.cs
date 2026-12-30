using PdfSharp.Drawing;

namespace Ahnentafel.Core.Tree;

/// <summary>JPEG-Daten eines bereits verkleinerten und richtig gedrehten Porträts.</summary>
public sealed record Portrait(byte[] Jpeg, int PixelWidth, int PixelHeight);

/// <summary>Zeichenfläche in Layout-Einheiten (1/96 Zoll).</summary>
public interface ITreeCanvas
{
    void DrawBox(LayoutRect bounds, bool isRoot, bool isSpouse, bool isRepeated);
    void DrawLine(double x1, double y1, double x2, double y2);
    /// <summary>Einzeilig; zu lange Texte werden mit "…" gekürzt. Der angegebene Abschnitt wird fett.</summary>
    void DrawText(string text, double x, double y, double maxWidth, double fontSize,
        int boldStart = 0, int boldLength = 0);
    void DrawImage(long personId, Portrait portrait, LayoutRect bounds);
}

public static class TreeRenderer
{
    private const double Padding = 7;
    private const double PortraitWidth = 46;
    private const double LineHeight = 15;
    private const double FontSize = 11.5;

    public static void Draw(
        TreeLayout layout, IReadOnlyDictionary<long, Person> persons,
        Func<Person, Portrait?> portraits, ITreeCanvas canvas)
    {
        foreach (var line in layout.Lines)
            canvas.DrawLine(line.X1, line.Y1, line.X2, line.Y2);

        foreach (var mark in layout.MarriageMarks)
            canvas.DrawText("∞", mark.X - 7, mark.Y - 9, 20, 14);

        foreach (var box in layout.Boxes)
            DrawPerson(box, persons[box.PersonId], portraits(persons[box.PersonId]), canvas);
    }

    private static void DrawPerson(TreeBox box, Person person, Portrait? portrait, ITreeCanvas canvas)
    {
        var b = box.Bounds;
        canvas.DrawBox(b, box.IsRoot, box.IsSpouse, box.IsRepeated);

        var textX = b.X + Padding;
        if (portrait is not null)
        {
            var maxHeight = b.Height - 2 * Padding;
            var scale = Math.Min(PortraitWidth / portrait.PixelWidth, maxHeight / portrait.PixelHeight);
            var width = portrait.PixelWidth * scale;
            var height = portrait.PixelHeight * scale;
            canvas.DrawImage(person.Id, portrait, new LayoutRect(
                textX + (PortraitWidth - width) / 2, b.Y + (b.Height - height) / 2, width, height));
            textX += PortraitWidth + Padding;
        }

        var textWidth = b.Right - Padding - textX;
        var lines = Lines(person);
        var y = b.Y + (b.Height - lines.Count * LineHeight) / 2;
        foreach (var (text, boldStart, boldLength) in lines)
        {
            canvas.DrawText(text, textX, y, textWidth, FontSize, boldStart, boldLength);
            y += LineHeight;
        }
    }

    private static List<(string Text, int BoldStart, int BoldLength)> Lines(Person person)
    {
        var lines = new List<(string, int, int)>();
        if (person.FirstNames.Length > 0)
        {
            var (start, length) = person.CallNameInFirstNames;
            lines.Add((person.FirstNames, start, length));
        }
        if (person.BirthNameNote.Length > 0) lines.Add((person.BirthNameNote, 0, 0));
        if (person.LastName.Length > 0) lines.Add((person.LastName, 0, 0));
        AddEvent("*", person.BirthDate, person.BirthPlace, occurred: person.BirthDate is not null);
        AddEvent("†", person.DeathDate, person.DeathPlace, occurred: person.IsDeceased);
        return lines;

        void AddEvent(string symbol, PartialDate? date, string place, bool occurred)
        {
            if (!occurred && string.IsNullOrWhiteSpace(place)) return;
            var parts = new[] { symbol, date?.ToString(), place.Trim() };
            lines.Add((string.Join(' ', parts.Where(p => !string.IsNullOrEmpty(p))), 0, 0));
        }
    }

    /// <summary>Breite, bei der die Texte aller Personen ungekürzt in ihr Kästchen passen.</summary>
    internal static double BoxWidthFor(IEnumerable<Person> persons)
    {
        using var measure = XGraphics.CreateMeasureContext(
            new XSize(1000, 1000), XGraphicsUnit.Point, XPageDirection.Downwards);
        var width = TreeLayout.MinBoxWidth;
        foreach (var person in persons)
        {
            var text = Lines(person)
                .Select(l => TreeFonts.Width(measure, l.Text, FontSize, l.BoldStart, l.BoldLength))
                .DefaultIfEmpty(0)
                .Max();
            var portrait = person.PortraitFileId is null ? 0 : PortraitWidth + Padding;
            // Etwas Reserve, weil der Bildschirm eine andere Schrift verwendet als das PDF.
            width = Math.Max(width, Math.Ceiling(text * 1.03 + portrait + 2 * Padding));
        }
        return Math.Min(width, TreeLayout.MaxBoxWidth);
    }
}

public sealed record TreePage(int Column, int Row, LayoutRect Area);

public static class TreePaginator
{
    /// <summary>
    /// Teilt den Baum in Seiten zum Zusammenkleben. Kästchen werden nicht zerschnitten,
    /// leere Seiten entfallen. Seitenmaße sind in Layout-Einheiten.
    /// </summary>
    public static List<TreePage> Paginate(TreeLayout layout, double pageWidth, double pageHeight)
    {
        var column = layout.BoxWidth + TreeLayout.LevelGap;
        // Platz links der ersten Spalte, z. B. für die Verbindung von Geschwistern ohne angezeigte Eltern.
        var origin = layout.Boxes.Count == 0 ? 0 : layout.Boxes.Min(b => b.Bounds.X);
        var levelsPerPage = Math.Max(1, (int)((pageWidth - origin) / column));
        var stepX = levelsPerPage * column;

        var rows = new List<(double Top, double Height)>();
        for (var top = 0.0; top < layout.Height;)
        {
            var end = top + pageHeight;
            while (end < layout.Height)
            {
                var cut = layout.Boxes
                    .Where(b => b.Bounds.Y < end && b.Bounds.Bottom > end)
                    .Select(b => b.Bounds.Y - 1)
                    .DefaultIfEmpty(end)
                    .Min();
                if (cut >= end) break;
                if (cut <= top)
                {
                    end = top + pageHeight;
                    break;
                }
                end = cut;
            }
            rows.Add((top, Math.Min(end, layout.Height) - top));
            top = end;
        }

        var pages = new List<TreePage>();
        for (var row = 0; row < rows.Count; row++)
        {
            for (var col = 0; origin + col * stepX < layout.Width; col++)
            {
                // Ab der zweiten Spalte überlappt die Seite den Zwischenraum mit den Verbindungslinien,
                // beginnt aber erst hinter dem Rahmen der vorherigen Spalte.
                var x = col == 0 ? 0 : origin + col * stepX - TreeLayout.LevelGap + 4;
                // Die erste Seite endet knapp vor den Kästchen der nächsten Spalte, damit deren Rand nicht erscheint.
                var area = new LayoutRect(x, rows[row].Top, col == 0 ? origin + stepX - 3 : stepX - 4, rows[row].Height);
                if (HasContent(layout, area))
                    pages.Add(new TreePage(col + 1, row + 1, area));
            }
        }
        return pages;
    }

    private static bool HasContent(TreeLayout layout, LayoutRect area) =>
        layout.Boxes.Any(b => b.Bounds.Intersects(area)) ||
        layout.Lines.Any(l => area.Intersects(new LayoutRect(
            Math.Min(l.X1, l.X2) - 0.5, Math.Min(l.Y1, l.Y2) - 0.5,
            Math.Abs(l.X2 - l.X1) + 1, Math.Abs(l.Y2 - l.Y1) + 1)));
}
