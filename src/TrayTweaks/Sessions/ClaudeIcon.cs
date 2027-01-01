using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Management.Deployment;

namespace TrayTweaks.Sessions;

/// <summary>
/// The Claude desktop app's own icon, read from where it is installed, so that Anthropic's logo is
/// not copied into this repo.
/// </summary>
public static class ClaudeIcon
{
    /// <summary>Null when the Claude app, or its icon, can't be found.</summary>
    public static ImageSource? Load()
    {
        try
        {
            // The packaged app keeps a plain PNG of its icon among the package's files. Ask Windows where
            // that is: the folder's name changes with every update of the app, and a packaged app's
            // claude:// link leaves no command line in the registry to take it from.
            var png = new PackageManager().FindPackagesForUser("")
                .Where(package => package.Id.Name == "Claude")
                .Select(package => Path.Combine(package.InstalledLocation.Path, "assets",
                    "Square44x44Logo.targetsize-32_altform-unplated.png"))
                .FirstOrDefault(File.Exists);
            if (png is not null)
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.UriSource = new Uri(png);
                image.EndInit();
                image.Freeze();
                return image;
            }
            AppLog.Write("The Claude app's icon was not found.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
            or NotSupportedException or COMException)
        {
            AppLog.Write($"The Claude icon could not be read: {ex.GetType().Name} {ex.Message.Trim()}");
        }
        return null;
    }
}
