using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace TrayTweaks.Dashboard;

/// <summary>Centred text with a black outline, which TextBlock cannot draw. The line under the mouse gets an orange band.</summary>
public sealed class OutlinedText : FrameworkElement
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(OutlinedText),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FontSizeProperty = TextElement.FontSizeProperty.AddOwner(typeof(OutlinedText));

    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        nameof(Fill), typeof(Brush), typeof(OutlinedText),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Highlights every line, for a row made of several elements that should light up together.</summary>
    public static readonly DependencyProperty HighlightAllProperty = DependencyProperty.Register(
        nameof(HighlightAll), typeof(bool), typeof(OutlinedText),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    static readonly Brush Highlight = Freeze(new SolidColorBrush(Color.FromArgb(0xE6, 0xFF, 0x8A, 0x1F)));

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

    public bool HighlightAll
    {
        get => (bool)GetValue(HighlightAllProperty);
        set => SetValue(HighlightAllProperty, value);
    }

    Geometry _letters = Geometry.Empty;
    int _hotLine = -1;

    double Outline => 1.2 + FontSize * 0.02;

    static Brush Freeze(Brush brush)
    {
        brush.Freeze();
        return brush;
    }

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

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var lines = Text.Split('\n').Length;
        var line = Math.Clamp((int)(e.GetPosition(this).Y / (RenderSize.Height / lines)), 0, lines - 1);
        if (line == _hotLine)
            return;
        _hotLine = line;
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        _hotLine = -1;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawing)
    {
        // Transparent but drawn, so the gaps between letters count as the text for the mouse.
        drawing.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));

        var lines = Text.Split('\n').Length;
        var height = RenderSize.Height / lines;
        if (HighlightAll)
            drawing.DrawRoundedRectangle(Highlight, null, Band(0, RenderSize.Height), 4, 4);
        else if (_hotLine >= 0 && _hotLine < lines)
            drawing.DrawRoundedRectangle(Highlight, null, Band(_hotLine * height, height), 4, 4);

        // Only outside the letters, so a see-through fill does not turn dark.
        var bounds = new Rect(RenderSize);
        bounds.Inflate(Outline * 2, Outline * 2);
        drawing.PushClip(Geometry.Combine(new RectangleGeometry(bounds), _letters, GeometryCombineMode.Exclude, null));
        // Half of a pen's width falls inside the shape.
        drawing.DrawGeometry(null, new Pen(Brushes.Black, Outline * 2) { LineJoin = PenLineJoin.Round }, _letters);
        drawing.Pop();
        drawing.DrawGeometry(Fill, null, _letters);
    }

    Rect Band(double top, double height) => new(-3, top, RenderSize.Width + 6, height);
}
