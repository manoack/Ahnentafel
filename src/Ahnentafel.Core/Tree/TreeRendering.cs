namespace Ahnentafel.Core.Tree;

/// <summary>JPEG-Daten eines bereits verkleinerten und richtig gedrehten Porträts.</summary>
public sealed record Portrait(byte[] Jpeg, int PixelWidth, int PixelHeight);

/// <summary>Zeichenfläche in Layout-Einheiten (1/96 Zoll).</summary>
public interface ITreeCanvas
{
    void DrawBox(LayoutRect bounds, bool isRoot, bool isSpouse, bool isRepeated);
    void DrawLine(double x1, double y1, double x2, double y2);
    /// <summary>Einzeilig; zu lange Texte werden mit "…" gekürzt.</summary>
    void DrawText(string text, double x, double y, double maxWidth, double fontSize, bool bold);
    void DrawImage(long personId, Portrait portrait, LayoutRect bounds);
}

public static class TreeRenderer
{
    private const double Padding = 7;
    private const double PortraitWidth = 46;
    private const double LineHeight = 15;

    public static void Draw(
        TreeLayout layout, IReadOnlyDictionary<long, Person> persons,
        Func<Person, Portrait?> portraits, ITreeCanvas canvas)
    {
        foreach (var line in layout.Lines)
            canvas.DrawLine(line.X1, line.Y1, line.X2, line.Y2);

        foreach (var mark in layout.MarriageMarks)
            canvas.DrawText("∞", mark.X - 7, mark.Y - 9, 20, 14, bold: false);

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
        var lines = new List<(string Text, bool Bold)>();
        if (person.FirstNames.Length > 0) lines.Add((person.FirstNames, true));
        if (person.LastName.Length > 0) lines.Add((person.LastName, true));
        // Eigene Zeile, damit der Geburtsname nicht durch Kürzen verloren geht.
        if (person.BirthNameNote.Length > 0) lines.Add((person.BirthNameNote, false));
        if (person.BirthDate is { } birth) lines.Add(($"* {birth}", false));
        if (person.IsDeceased) lines.Add(($"† {person.DeathDate}".TrimEnd(), false));

        var y = b.Y + (b.Height - lines.Count * LineHeight) / 2;
        foreach (var (text, bold) in lines)
        {
            canvas.DrawText(text, textX, y, textWidth, 11.5, bold);
            y += LineHeight;
        }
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
        const double column = TreeLayout.BoxWidth + TreeLayout.LevelGap;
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
