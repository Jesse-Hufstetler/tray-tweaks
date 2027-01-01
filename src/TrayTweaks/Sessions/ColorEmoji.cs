using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;

namespace TrayTweaks.Sessions;

/// <summary>
/// Colour pictures of emoji. WPF draws text in one colour only, so this reads the layered shapes
/// Windows' emoji font carries (its COLR version 0 and CPAL tables) and paints them in turn.
/// Single-character emoji only: joined ones, flags and skin tones stay ordinary text.
/// Call it from the UI thread.
/// </summary>
public static class ColorEmoji
{
    const double Size = 64; // only the drawing's own scale; the Image that shows it sets the size

    static readonly Dictionary<string, ImageSource?> Cache = [];
    static readonly Lazy<Font?> Emoji = new(Font.Load);

    /// <summary>Splits a leading colour emoji off a title. Without one, the title comes back whole.</summary>
    public static (ImageSource? Picture, string Text) Split(string title)
    {
        if (title.Length == 0)
            return (null, title);
        var first = StringInfo.GetNextTextElement(title);
        var picture = For(first);
        return picture is null ? (null, title) : (picture, title[first.Length..].TrimStart());
    }

    static ImageSource? For(string element)
    {
        if (!Cache.TryGetValue(element, out var picture))
            Cache[element] = picture = Draw(element);
        return picture;
    }

    static ImageSource? Draw(string element)
    {
        // The variation selector only asks for the emoji look, which is what is drawn here anyway.
        var runes = element.EnumerateRunes().Where(rune => rune.Value != 0xFE0F).ToList();
        // Below U+2000 are digits and signs such as (c), which are meant as text.
        if (runes.Count != 1 || runes[0].Value < 0x2000 || Emoji.Value is not { } font)
            return null;
        if (!font.Face.CharacterToGlyphMap.TryGetValue(runes[0].Value, out var glyph) || font.Layers(glyph) is not { } layers)
            return null;

        var drawing = new DrawingGroup();
        // Every picture gets the same box, so that they come out the same size and on one baseline.
        var box = new Rect(0, -font.Face.Baseline * Size, font.Face.AdvanceWidths[glyph] * Size, font.Face.Height * Size);
        drawing.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(box)));
        foreach (var (layer, brush) in layers)
            drawing.Children.Add(new GeometryDrawing(brush, null, font.Face.GetGlyphOutline(layer, Size, Size)));
        var image = new DrawingImage(drawing);
        image.Freeze();
        return image;
    }

    sealed class Font
    {
        public required GlyphTypeface Face { get; init; }
        required public byte[] Colr { get; init; }
        required public byte[] Cpal { get; init; }

        public static Font? Load()
        {
            try
            {
                var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "seguiemj.ttf");
                using var file = File.OpenRead(path);
                var header = Read(file, 0, 12);
                var directory = Read(file, 12, U16(header, 4) * 16);
                byte[]? Table(string name)
                {
                    for (var at = 0; at < directory.Length; at += 16)
                        if (Encoding.ASCII.GetString(directory, at, 4) == name)
                            return Read(file, U32(directory, at + 8), (int)U32(directory, at + 12));
                    return null;
                }
                return Table("COLR") is { } colr && Table("CPAL") is { } cpal
                    ? new Font { Face = new GlyphTypeface(new Uri(path)), Colr = colr, Cpal = cpal }
                    : null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                AppLog.Write($"Colour emoji are unavailable: {ex.GetType().Name} {ex.Message.Trim()}");
                return null;
            }
        }

        /// <summary>The glyph's shapes and colours, bottom first, or null when it has none.</summary>
        public List<(ushort Glyph, Brush Brush)>? Layers(ushort glyph)
        {
            var baseRecords = (int)U32(Colr, 4);
            var layerRecords = (int)U32(Colr, 8);
            // The records are sorted by glyph.
            int low = 0, high = U16(Colr, 2) - 1;
            while (low <= high)
            {
                var middle = (low + high) / 2;
                var at = baseRecords + middle * 6;
                var found = U16(Colr, at);
                if (found < glyph)
                    low = middle + 1;
                else if (found > glyph)
                    high = middle - 1;
                else
                    return Enumerable.Range(U16(Colr, at + 2), U16(Colr, at + 4))
                        .Select(index => layerRecords + index * 4)
                        .Select(layer => ((ushort)U16(Colr, layer), Colour(U16(Colr, layer + 2))))
                        .ToList();
            }
            return null;
        }

        Brush Colour(int entry)
        {
            if (entry == 0xFFFF) // "the text's colour"
                return Brushes.Gray;
            // The first palette; its colours are stored blue, green, red, alpha.
            var at = (int)U32(Cpal, 8) + (U16(Cpal, 12) + entry) * 4;
            var brush = new SolidColorBrush(Color.FromArgb(Cpal[at + 3], Cpal[at + 2], Cpal[at + 1], Cpal[at]));
            brush.Freeze();
            return brush;
        }

        static byte[] Read(FileStream file, long at, int length)
        {
            var bytes = new byte[length];
            file.Position = at;
            file.ReadExactly(bytes);
            return bytes;
        }

        static int U16(byte[] bytes, int at) => BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(at));
        static uint U32(byte[] bytes, int at) => BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(at));
    }
}
