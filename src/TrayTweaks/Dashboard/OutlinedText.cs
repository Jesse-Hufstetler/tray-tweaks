using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace TrayTweaks.Dashboard;

/// <summary>Centred text with a black outline, which TextBlock cannot draw.</summary>
public sealed class OutlinedText : FrameworkElement
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(OutlinedText),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FontSizeProperty = TextElement.FontSizeProperty.AddOwner(typeof(OutlinedText));

    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        nameof(Fill), typeof(Brush), typeof(OutlinedText),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public double FontSize
    {
        get => (double)GetValue(FontSizeProperty);
        set => SetValue(FontSizeProperty, value);
    }

    public Brush Fill
    {
        get => (Brush)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    Geometry _letters = Geometry.Empty;

    double Outline => 1.2 + FontSize * 0.02;

    protected override Size MeasureOverride(Size available)
    {
        var text = new FormattedText(Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(TextElement.GetFontFamily(this), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
            FontSize, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        var width = Math.Ceiling(text.WidthIncludingTrailingWhitespace);
        text.MaxTextWidth = Math.Max(1, width);
        text.TextAlignment = TextAlignment.Center;
        _letters = text.BuildGeometry(new Point(Outline, 0));
        return new Size(width + 2 * Outline, text.Height);
    }

    protected override void OnRender(DrawingContext drawing)
    {
        // Only outside the letters, so a see-through fill does not turn dark.
        var bounds = new Rect(RenderSize);
        bounds.Inflate(Outline * 2, Outline * 2);
        drawing.PushClip(Geometry.Combine(new RectangleGeometry(bounds), _letters, GeometryCombineMode.Exclude, null));
        // Half of a pen's width falls inside the shape.
        drawing.DrawGeometry(null, new Pen(Brushes.Black, Outline * 2) { LineJoin = PenLineJoin.Round }, _letters);
        drawing.Pop();
        drawing.DrawGeometry(Fill, null, _letters);
    }
}
