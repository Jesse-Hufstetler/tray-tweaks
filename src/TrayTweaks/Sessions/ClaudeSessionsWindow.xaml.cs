using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using TrayTweaks.Input;

namespace TrayTweaks.Sessions;

/// <summary>
/// One flat list of the Claude app's Code sessions. Picking one opens it there; the window stays,
/// and keeps up with what happens in that app.
/// </summary>
public partial class ClaudeSessionsWindow : Window
{
    // A row fades evenly with the time since it was opened, down to Faintest at FullyFaded and no
    // further, so that old ones can still be read.
    static readonly TimeSpan FullyFaded = TimeSpan.FromDays(14);
    const double Faintest = 0.55;

    sealed record Row(ClaudeSession Session, string Age, double Fade)
    {
        public ImageSource? Emoji => ColorEmoji.Split(Session.Title).Picture;
        public string Title => ColorEmoji.Split(Session.Title).Text;
        public bool IsArchived => Session.Archived;
        public string Tip => $"Opened {Session.Opened.ToLocalTime():g}";
    }

    readonly Func<List<ClaudeSession>> _load;
    readonly DispatcherTimer _refresh = new() { Interval = TimeSpan.FromSeconds(2) };
    List<ClaudeSession> _sessions = [];
    // Whether Show archived is ticked, kept beside the window's place.
    readonly string _viewFile;

    sealed record View(bool ShowArchived);

    public ClaudeSessionsWindow() : this(ClaudeSessions.Load,
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TrayTweaks", "sessions-window.json"))
    {
    }

    internal ClaudeSessionsWindow(Func<List<ClaudeSession>> load, string placementFile)
    {
        _load = load;
        _viewFile = Path.Combine(Path.GetDirectoryName(placementFile)!, "sessions-view.json");
        InitializeComponent();
        ShowArchived.IsChecked = LoadView().ShowArchived;
        WindowBackdrop.UseGlass(this, Root);
        WindowResize.Attach(this, Root);
        WindowMemory.Attach(this, placementFile);

        Reload();
        // Read again at once when the window is come back to, and every couple of seconds while it is
        // on screen, since it may be sitting beside the Claude app.
        Activated += (_, _) => Reload();
        _refresh.Tick += (_, _) =>
        {
            if (WindowState != WindowState.Minimized)
                Reload();
        };
        _refresh.Start();
        Closed += (_, _) => _refresh.Stop();
        Loaded += (_, _) => Search.Focus();
    }

    void Reload()
    {
        _sessions = _load();
        Filter(keepPlace: true);
    }

    /// <param name="keepPlace">Keep the selected session and how far the list is scrolled; a new search starts at the top.</param>
    void Filter(bool keepPlace = false)
    {
        var words = Search.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var now = DateTimeOffset.Now;
        var rows = _sessions
            .Where(session => ShowArchived.IsChecked == true || !session.Archived)
            .Where(session => words.All(word => session.Title.Contains(word, StringComparison.CurrentCultureIgnoreCase)))
            .Select(session => new Row(session, Age(now - session.Opened), Fade(now - session.Opened)))
            .ToList();

        Empty.Text = rows.Count > 0 ? "" : Search.Text.Length > 0 ? "Nothing matches." : _sessions.Count > 0 ? "Every session is archived." : "No Claude sessions found on this computer.";
        // Left alone when nothing changed, so a click that also activates the window lands on its row.
        if (List.ItemsSource is List<Row> shown && shown.SequenceEqual(rows))
            return;
        var selected = keepPlace ? (List.SelectedItem as Row)?.Session.Id : null;
        var scroll = keepPlace ? Scroller?.VerticalOffset ?? 0 : 0;
        List.ItemsSource = rows;
        var index = rows.FindIndex(row => row.Session.Id == selected);
        List.SelectedIndex = index >= 0 ? index : rows.Count > 0 ? 0 : -1;
        List.UpdateLayout();
        Scroller?.ScrollToVerticalOffset(scroll);
    }

    // Rounded, so that coming back to the window a moment later leaves the list alone.
    static double Fade(TimeSpan since) =>
        Math.Round(1 - (1 - Faintest) * Math.Clamp(since / FullyFaded, 0, 1), 2);

    // The list's own scroll viewer, there once the window has been laid out.
    ScrollViewer? Scroller => List.Template?.FindName("Scroll", List) as ScrollViewer;

    internal static string Age(TimeSpan since) => since.TotalMinutes switch
    {
        < 1 => "now",
        < 60 => $"{(int)since.TotalMinutes} min",
        < 24 * 60 => $"{(int)since.TotalHours} h",
        < 14 * 24 * 60 => $"{(int)since.TotalDays} d",
        _ => $"{(int)since.TotalDays / 7} wk",
    };

    void Search_TextChanged(object sender, TextChangedEventArgs e) => Filter();

    void ShowArchived_Click(object sender, RoutedEventArgs e)
    {
        SaveView(new(ShowArchived.IsChecked == true));
        Filter();
    }

    View LoadView()
    {
        try
        {
            return File.Exists(_viewFile) && JsonSerializer.Deserialize<View>(File.ReadAllText(_viewFile)) is { } view
                ? view : new(false);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            AppLog.Write($"The sessions window's choices could not be loaded: {ex.GetType().Name} {ex.Message.Trim()}");
            return new(false);
        }
    }

    void SaveView(View view)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_viewFile)!);
            File.WriteAllText(_viewFile, JsonSerializer.Serialize(view));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Write($"The sessions window's choices could not be saved: {ex.GetType().Name} {ex.Message.Trim()}");
        }
    }

    void Close_Click(object sender, RoutedEventArgs e) => Close();

    void Row_Click(object sender, MouseButtonEventArgs e) => Open((Row)((ListBoxItem)sender).DataContext);

    // The arrows and Enter work while typing in the search box.
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key == Key.Escape)
            Close();
        else if (e.Key == Key.Enter && List.SelectedItem is Row row)
            Open(row);
        else if (e.Key is Key.Up or Key.Down && List.Items.Count > 0)
        {
            List.SelectedIndex = Math.Clamp(List.SelectedIndex + (e.Key == Key.Down ? 1 : -1), 0, List.Items.Count - 1);
            List.ScrollIntoView(List.SelectedItem);
        }
        else
            return;
        e.Handled = true;
    }

    void Open(Row row)
    {
        // The Claude app must not inherit this app's administrator rights.
        if (UnelevatedLauncher.Start(row.Session.Link.OriginalString))
            return;
        AppLog.Write("A Claude session could not be opened: Explorer was not available.");
        MessageBox.Show(this, "Windows Explorer was not available to open the link.", "Claude sessions",
            MessageBoxButton.OK, MessageBoxImage.Warning);
    }
}
