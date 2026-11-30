using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace TrayTweaks.Weather;

/// <summary>Draws the tray icon: the temperature in black on a rounded square, white to yellow.</summary>
public static class WeatherIcon
{
    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr handle);

    static readonly Color Yellow = Color.FromArgb(255, 221, 0);

    /// <summary>White at 0, through paler yellows, to full yellow at 1.</summary>
    public static Color Background(double tint)
    {
        tint = Math.Clamp(tint, 0, 1);
        int Mix(int to) => (int)Math.Round(255 + (to - 255) * tint);
        return Color.FromArgb(Mix(Yellow.R), Mix(Yellow.G), Mix(Yellow.B));
    }

    public static Bitmap Draw(string text, Color background, int size)
    {
        var bitmap = new Bitmap(size, size);
        using var graphics = Graphics.FromImage(bitmap);
        // A rounded square; the corners outside it stay transparent.
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        using (var fill = new SolidBrush(background))
        {
            var corner = size * 0.7f; // width of the corner's circle, so the radius is 35% of the icon
            graphics.FillRoundedRectangle(fill, new RectangleF(0, 0, size, size), new SizeF(corner, corner));
        }

        // The largest bold text that fits, measured by its inked outline so that no room is lost to line spacing.
        using var family = new FontFamily("Segoe UI");
        using var path = new GraphicsPath();
        path.AddString(text, family, (int)FontStyle.Bold, 100, PointF.Empty, StringFormat.GenericTypographic);
        var ink = path.GetBounds();
        // Room at the sides and above and below, so the digits' corners stay on the rounded background.
        var margin = size / 16f;
        var scaleY = (size - 2 * margin) * 0.88f / ink.Height;
        // Wide text ("104", "-12") is squeezed sideways before it is made any shorter.
        var scaleX = Math.Min(scaleY, (size - 2 * margin) / ink.Width);
        scaleY = Math.Min(scaleY, scaleX * 1.6f);

        using var transform = new Matrix();
        transform.Translate((size - ink.Width * scaleX) / 2, (size - ink.Height * scaleY) / 2);
        transform.Scale(scaleX, scaleY);
        transform.Translate(-ink.X, -ink.Y);
        path.Transform(transform);

        graphics.FillPath(Brushes.Black, path);
        return bitmap;
    }

    /// <summary>An icon that owns its handle, so disposing it frees everything.</summary>
    public static Icon Create(string text, Color background, int size)
    {
        using var bitmap = Draw(text, background, size);
        var handle = bitmap.GetHicon();
        try
        {
            using var borrowed = Icon.FromHandle(handle);
            return (Icon)borrowed.Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }
}
