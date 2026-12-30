using PdfSharp.Drawing;
using PdfSharp.Fonts;

namespace Ahnentafel.Core.Tree;

/// <summary>Schrift für die PDF-Ausgabe und zum Messen der Kästchenbreite.</summary>
internal static class TreeFonts
{
    static TreeFonts() => GlobalFontSettings.UseWindowsFontsUnderWindows = true;

    public static XFont Get(double size, bool bold = false) =>
        new("Arial", size, bold ? XFontStyleEx.Bold : XFontStyleEx.Regular);

    /// <summary>Zerlegt eine Zeile in ihre normalen und fetten Abschnitte.</summary>
    public static IEnumerable<(string Text, XFont Font)> Parts(string text, double size, int boldStart, int boldLength)
    {
        var start = Math.Min(boldStart, text.Length);
        var end = Math.Min(boldStart + boldLength, text.Length);
        if (start > 0) yield return (text[..start], Get(size));
        if (end > start) yield return (text[start..end], Get(size, bold: true));
        if (text.Length > end) yield return (text[end..], Get(size));
    }

    public static double Width(XGraphics graphics, string text, double size, int boldStart, int boldLength) =>
        Parts(text, size, boldStart, boldLength).Sum(p => graphics.MeasureString(p.Text, p.Font).Width);
}
