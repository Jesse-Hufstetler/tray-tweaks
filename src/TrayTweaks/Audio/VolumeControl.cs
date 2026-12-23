using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace TrayTweaks.Audio;

/// <summary>
/// A volume row: mute button, slider and percentage. Like the Windows 10 tray volume, the wheel over
/// any part of the row changes the volume (2 points a notch), and nothing here ever plays a sound.
/// It follows the system volume while it is on screen, so changes made elsewhere show up.
/// </summary>
public sealed class VolumeControl : UserControl
{
    const int WheelStep = 2;

    readonly Button _mute = new();
    readonly Slider _slider = new();
    readonly TextBlock _percent = new();
    readonly DispatcherTimer _poll = new() { Interval = TimeSpan.FromMilliseconds(400) };
    bool _updating;

    public VolumeControl()
    {
        var iconFont = (FontFamily)Application.Current.FindResource("IconFont");

        _mute.FontFamily = iconFont;
        _mute.FontSize = 16; // the menu icons' size
        _mute.Width = 28;
        _mute.MinWidth = 0;
        _mute.MinHeight = 0;
        _mute.Padding = new Thickness(0, 2, 0, 2);
        _mute.Focusable = false;
        _mute.ToolTip = "Mute";
        _mute.Click += (_, _) =>
        {
            MasterVolume.SetMuted(MasterVolume.IsMuted() != true);
            Refresh();
        };

        _slider.Minimum = 0;
        _slider.Maximum = 100;
        _slider.SmallChange = WheelStep;
        _slider.LargeChange = 10;
        _slider.IsMoveToPointEnabled = true;
        _slider.Focusable = false;
        _slider.VerticalAlignment = VerticalAlignment.Center;
        _slider.Margin = new Thickness(6, 0, 6, 0);
        _slider.ValueChanged += (_, e) =>
        {
            if (_updating)
                return;
            var value = (int)Math.Round(e.NewValue);
            MasterVolume.Set(value);
            // Moving the slider is a wish to hear something: leave mute.
            if (MasterVolume.IsMuted() == true)
                MasterVolume.SetMuted(false);
            ShowPercent(value);
        };

        _percent.Width = 30;
        _percent.TextAlignment = TextAlignment.Right;
        _percent.VerticalAlignment = VerticalAlignment.Center;

        var grid = new Grid { Margin = new Thickness(4, 2, 12, 2) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(_slider, 1);
        Grid.SetColumn(_percent, 2);
        grid.Children.Add(_mute);
        grid.Children.Add(_slider);
        grid.Children.Add(_percent);
        Content = grid;
        Background = Brushes.Transparent; // so the wheel counts over the gaps too

        // Preview, so the slider and any ScrollViewer around this row never see the wheel.
        PreviewMouseWheel += (_, e) =>
        {
            e.Handled = true;
            if (e.Delta == 0)
                return;
            var steps = Math.Max(1, Math.Abs(e.Delta) / 120);
            if (MasterVolume.Change(Math.Sign(e.Delta) * WheelStep * steps) is not null)
            {
                // Wheel up while muted un-mutes, as in the Windows flyout.
                if (e.Delta > 0 && MasterVolume.IsMuted() == true)
                    MasterVolume.SetMuted(false);
                Refresh();
            }
        };

        _poll.Tick += (_, _) => Refresh();
        Loaded += (_, _) =>
        {
            Refresh();
            _poll.Start();
        };
        Unloaded += (_, _) => _poll.Stop();
    }

    /// <summary>
    /// Moves the row sideways so the mute glyph's centre lines up with <paramref name="icon"/>'s centre,
    /// as seen from <paramref name="common"/> (an ancestor of both). Used to sit under a menu's icon column.
    /// </summary>
    public void AlignGlyphWith(FrameworkElement icon, Visual common)
    {
        if (Content is not Grid grid || !_mute.IsVisible || !icon.IsVisible)
            return;
        var iconCentre = icon.TranslatePoint(new Point(icon.ActualWidth / 2, 0), (UIElement)common).X;
        var muteCentre = _mute.TranslatePoint(new Point(_mute.ActualWidth / 2, 0), (UIElement)common).X;
        var shift = iconCentre - muteCentre;
        if (Math.Abs(shift) > 0.5)
            grid.Margin = new Thickness(Math.Max(0, grid.Margin.Left + shift), grid.Margin.Top, grid.Margin.Right, grid.Margin.Bottom);
    }

    /// <summary>Reads the system volume and mute state into the row.</summary>
    public void Refresh()
    {
        var volume = MasterVolume.Get();
        var muted = MasterVolume.IsMuted() == true;
        IsEnabled = volume is not null;
        if (volume is null)
        {
            _percent.Text = "--";
            _mute.Content = "\uE74F";
            return;
        }
        // Don't fight a drag in progress.
        if (!_slider.IsMouseCaptureWithin)
        {
            _updating = true;
            _slider.Value = volume.Value;
            _updating = false;
        }
        ShowPercent(volume.Value);
        _mute.Content = muted || volume == 0 ? "\uE74F" : "\uE767";
        _mute.ToolTip = muted ? "Unmute" : "Mute";
    }

    void ShowPercent(int value) => _percent.Text = value.ToString();
}
