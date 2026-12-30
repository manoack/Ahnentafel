using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Ahnentafel.Core;
using Ahnentafel.Core.Tree;

namespace Ahnentafel.App.Services;

/// <summary>Verkleinerte, richtig gedrehte Vorschaubilder. Die Dateien bleiben dabei nicht gesperrt.</summary>
public static class Images
{
    private static readonly Dictionary<(string Path, long Stamp, int Width), BitmapSource?> Cache = [];

    public static BitmapSource? Thumbnail(string path, int width)
    {
        if (!File.Exists(path)) return null;
        var key = (path, File.GetLastWriteTimeUtc(path).Ticks, width);
        if (!Cache.TryGetValue(key, out var image))
            Cache[key] = image = Load(path, width);
        return image;
    }

    private static BitmapSource? Load(string path, int width)
    {
        try
        {
            using var stream = File.OpenRead(path);
            var frame = BitmapFrame.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
            var orientation = (frame.Metadata as BitmapMetadata) is { } metadata && metadata.Format == "jpg"
                ? metadata.GetQuery("System.Photo.Orientation") as ushort? ?? 1
                : (ushort)1;
            var sourceWidth = frame.PixelWidth;

            stream.Position = 0;
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            if (sourceWidth > width) bitmap.DecodePixelWidth = width;
            bitmap.StreamSource = stream;
            bitmap.EndInit();

            Transform? transform = orientation switch
            {
                2 => new ScaleTransform(-1, 1),
                3 => new RotateTransform(180),
                4 => new ScaleTransform(1, -1),
                5 => new TransformGroup { Children = { new RotateTransform(90), new ScaleTransform(-1, 1) } },
                6 => new RotateTransform(90),
                7 => new TransformGroup { Children = { new RotateTransform(270), new ScaleTransform(-1, 1) } },
                8 => new RotateTransform(270),
                _ => null,
            };
            BitmapSource result = transform is null ? bitmap : new TransformedBitmap(bitmap, transform);
            result.Freeze();
            return result;
        }
        catch (Exception e) when (e is IOException or NotSupportedException or ArgumentException
            or InvalidOperationException or UnauthorizedAccessException
            or System.Runtime.InteropServices.COMException or OverflowException)
        {
            // Kein lesbares Bildformat: ohne Vorschau anzeigen.
            return null;
        }
    }

    public static BitmapSource? PortraitThumbnail(AppState state, Person person, int width = 160)
    {
        var file = state.Files.FirstOrDefault(f => f.Id == person.PortraitFileId);
        return file is null ? null : Thumbnail(state.Archive.GetFilePath(person, file), width);
    }

    /// <summary>Porträt als JPEG für Stammbaum, Druck und PDF.</summary>
    public static Func<Person, Portrait?> PortraitProvider(AppState state)
    {
        var cache = new Dictionary<long, Portrait?>();
        return person =>
        {
            if (cache.TryGetValue(person.Id, out var portrait)) return portrait;
            if (PortraitThumbnail(state, person) is { } source)
            {
                var encoder = new JpegBitmapEncoder { QualityLevel = 90 };
                encoder.Frames.Add(BitmapFrame.Create(source));
                using var output = new MemoryStream();
                encoder.Save(output);
                portrait = new Portrait(output.ToArray(), source.PixelWidth, source.PixelHeight);
            }
            return cache[person.Id] = portrait;
        };
    }
}
