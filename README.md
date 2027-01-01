# TrayTweaks

A small Windows system tray utility that holds my personal Windows tweaks and automations. Each tweak can be run or switched on and off from the tray menu or the Settings window, and the app can start when I sign in. Runs on Windows 10 and 11.

## Build and run

Needs the .NET 10 SDK. The app always runs as administrator (its manifest requires it), so run this from an elevated terminal; from a normal one it fails with "The requested operation requires elevation".

```powershell
dotnet run --project src\TrayTweaks
```

Click the tray icon to open Settings. Right-click it to run or toggle tweaks (under **Tweaks**), open the Claude sessions list, the desktop dashboard, the weather page or Settings, or exit. The top line of that menu says whether the installed or the dev version (built from source) is running.

## Weather in the tray

The tray icon is the current "feels like" temperature in °F, black on white. The background shades from white to yellow as the weather gets worse: with wind from 10 mph (none) to 25 mph (full), or with rain chance, full pessimism applied, from 23% to 64%, whichever is worse. Those ends follow the page's gradients; they are the `Tint` constants in `WeatherMonitor.cs`. Hover for the wind, rain chance, place and time of the forecast; `--` means there is no forecast yet. The tray menu's **Weather consensus** opens [the page](https://jesse-hufstetler.github.io/weather.html) in the default browser.

The number is the page's consensus ported to `src\TrayTweaks\Weather\WeatherConsensus.cs` (NWS, MET Norway and the Open-Meteo models; no OpenWeatherMap), so a change to the page's method needs the same change there. Forecasts are fetched every 15 minutes. The location comes from the IP address (ipwho.is); if that is wrong, set `"WeatherLocation"` in `settings.json` to `"lat, lon"` or a US zip code and restart the app.

## Desktop dashboard

The phone dashboard (jesse-hufstetler.github.io/dash3.html) as a glass window with no taskbar button: time, date, feels like / dew point, other time zones. It is off until you pick **Desktop dashboard** in the tray menu. From then on it opens with the app, until you close it with its X (or Alt + F4). Drag anywhere to move it, drag an edge to resize it, right-click for always on top and darkness. It shows the same weather as the tray icon.

It was the separate app DeskDash. On the first run its saved place, size, darkness and location are carried over into `%AppData%\TrayTweaks\dashboard.json`; `settings.json`'s `WeatherLocation`, when set, wins over that location.

## Claude sessions

**Claude sessions** in the tray menu lists the Claude desktop app's Code sessions in one flat list, the most recently opened first, with no folders or sections. Archived ones are hidden until you tick **Show archived**, and are then marked, on a faint yellow row. The switch is remembered. Rows fade gradually the longer it has been since you opened them, down to a floor reached at two weeks. Type to search, use the arrows and Enter or click a row, and the session opens in the Claude app; the window stays open until you close it (X or Esc). The list is read again when the window is activated and every two seconds while it is not minimized.

It reads the Claude app's own session files (`Sessions\ClaudeSessions.cs`) and writes nothing to them; archive sessions in the Claude app. The format is internal to that app, so an update to it can break the list. Chats outside the Code tab are not in those files.

## Tweaks

- **Combine stacked Explorer windows** (action, Windows 11 22H2 or later): merges File Explorer windows that sit on exactly the same spot, for example in the same FancyZones zone, into one window with tabs. Explorer has no API for moving a tab, so each tab is reopened in the surviving window at the same folder, with the same files selected, and the emptied window is closed; a tab's back history is not carried over. The window at the back of the stack survives and the others are added to it from back to front, so the frontmost window's tabs end up rightmost. A window is only closed once all of its tabs are confirmed open in the surviving window. It works silently; a notification appears only if a window had to be left alone.
- **Forward button closes tabs** (toggle): the mouse's Forward side button sends Ctrl+W in browsers, editors and File Explorer, Ctrl+F4 in SSMS, Visual Studio and WebStorm, and Alt+F4 in every other app. In TeamViewer, Synergy and a Parsec session the button is left alone; on Parsec's computer list, going by Parsec's log (`Input\ParsecState.cs`), it closes the window (`srcTrayTweaksInputRemoteControlApps.cs`). The per-app table is in `src\TrayTweaks\Tweaks\ForwardButtonCloseTweak.cs`. Works with any mouse that has a Forward button.
- **Back button combines Explorer windows** (toggle): the mouse's Back side button runs Combine stacked Explorer windows, whatever app is in front. In Excel it instead selects everything, autofits every row and column, and goes to the first cell. In a window with "Connect" in its title it fills in a login: Tab, the text saved on the Passwords tab, then Enter three times (with nothing saved, the button is left alone there). In Parsec, TeamViewer and Synergy the button is always left alone. Works with any mouse that has a Back button.
- **Password keys** (toggle): keys that type a password saved on the Passwords tab. So far that is F19, which my mouse sends for G-Shift + G8. The key is claimed with Windows' hotkey registration, not a keyboard hook, so the app never sees any other key. The table is in `src\TrayTweaks\Tweaks\PasswordKeysTweak.cs`.
- **Dump key** (toggle): Ctrl + Shift + D saves what is open in the front app as a new file named after the time, by opening its Save As dialog and typing the path. It works in Azure Data Studio (`.sql`), LINQPad, SSMS (`.sql`), Sublime Text (`.txt`), VS Code, VbsEdit, and Windows Paint or Classic Paint (`.png`). Each app's folder is set on the Dumps tab in Settings; an app with no folder is left alone, and missing folders are created. The key is claimed only while one of those apps is in front. If no Save As dialog appears, nothing is typed into it and a notification says so. The table is in `src\TrayTweaks\Tweaks\DumpKeyTweak.cs`.
- **Outlook 3-minute snooze** (work toggle, off by default): while Outlook's reminder window is open, Ctrl + Shift + S focuses it and types "3 mins" into the snooze box, then presses Enter. Outlook's own list has no 3-minute choice. The key is claimed only while a reminder window exists (a window of `OUTLOOK.exe` with "Reminder" in its title), so Save As in other apps is untouched the rest of the time.
- **Timestamp key** (toggle): Win + Right arrow types the date and time, like `2026_11_23__14_05_09`. It replaces Windows' own Win + Right (snap the window right); Win + Right with Ctrl, Alt or Shift is left alone. Windows keeps the Win + arrow keys for itself and won't let an app register them, so this one tweak uses a low-level keyboard hook (`src\TrayTweaks\Input\WinKeyHook.cs`). While it is on, every keystroke passes through that hook; it acts only on Right arrow with the Windows key held and keeps nothing.
- **Caps Lock as Shift** (toggle): Caps Lock works as a Shift key, held while the key is held, and no longer locks capitals. A Caps Lock that is already on when the tweak starts is turned off. It is a low-level keyboard hook (`src\TrayTweaks\Input\CapsLockHook.cs`) that looks only at Caps Lock, keeps nothing and swallows the key before Windows toggles it.
- **Keep Outlook running** (work toggle, off by default): checks every 30 seconds and starts classic Outlook when it isn't running. Outlook is started without administrator rights, through Explorer, even though TrayTweaks itself runs as administrator. Refuses to turn on where Outlook isn't installed.

The work tweaks are meant for the work PC. They are grouped in a Work box in Settings and under a Work heading in the tray menu, and start off on every computer.

## Games

The Forward and Back buttons, the Password keys and the Timestamp key leave everything alone while a game is in front, so a bump or a stray press can't close it or type into its chat. A game is detected three ways (`srcTrayTweaksInputGameDetector.cs`): Windows reports a full-screen app (exclusive or borderless; this also covers full-screen video in a browser), the exe is in a game library folder (Steam, Epic, GOG, Xbox, Riot, Ubisoft, EA), or its name is on a short list. The built-in list is `javaw` (Minecraft Java) and `Minecraft.Windows`; add more exe names, without `.exe`, as `"GameApps": ["name", ...]` in `settings.json` and restart the app. The Dump key and Outlook snooze only act in particular apps, so they need no such rule.

## Mouse reference

The Mouse tab in Settings shows what each button on my Logitech G604 sends, on its own and with G-Shift held. It is a snapshot kept in `src\TrayTweaks\Mouse\MouseMap.cs`; remapping the mouse does not update it.

## Adding a tweak

1. Add a class in `src\TrayTweaks\Tweaks` that inherits `ToggleTweak` (stays on or off; implement `Enable()` and `Disable()`) or `ActionTweak` (runs once per click; implement `Run()`), plus `Id` and `Name`. `Description` and `Glyph` (its icon) are optional. `KeepOutlookRunningTweak.cs` and `CombineExplorerWindowsTweak.cs` are the examples. A tweak that reacts to the Back or Forward mouse button can use `Mouse\MouseHook.cs`, and `Input\Keyboard.cs` sends key presses. Anything a tweak launches would run as administrator; use `Input\UnelevatedLauncher.cs` to start a program at the normal level instead.
2. Add it to `AllTweaks` in `TweakManager.cs`.

It then shows up in the tray menu and Settings. Toggle tweaks are on by default, new ones included; only the work tweaks start off. To make another one start off, override `OnByDefault`; to put one in the Work group, override `IsWork`. `settings.json` records only the tweaks you have switched on or off yourself.

## Settings

- Tweaks you have switched on or off: `%AppData%\TrayTweaks\settings.json`
- Dump folders, as set on the Dumps tab: `%AppData%\TrayTweaks\dumps.json`. They may use environment variables, and are never in the source.
- Log: `%LocalAppData%\TrayTweaks\log.txt`. The app notes each start there (who it runs as, whether each saved password can be read) and anything that would otherwise fail silently. It never contains a password.
- Passwords: text the app types for you is entered on the Passwords tab, where a saved value shows as dots until you click Show. It is kept in `%LocalAppData%\TrayTweaks\secrets.json`, each entry encrypted with Windows DPAPI for the current user. It is never in the source or in `settings.json`, and the file is useless on another PC or account. To add one, define a `SecretSlot` and list it in `SecretStore.Slots`.
- The Settings window can be resized from any edge or corner. It reopens where you last closed it, at the size you gave it if you have resized it; until then it opens fitted to its content, no taller than the screen. Once open its size only changes when you or a tool such as PowerToys FancyZones changes it; a taller tab scrolls. A saved spot that is mostly off every screen is ignored, and one that is partly off is moved back on. This is kept in `%LocalAppData%\TrayTweaks\window.json`.
- The Settings window's background is blurred glass on Windows 11 22H2 or later. On Windows 10 1809 or later it is a wide blur, tinted and faintly grainy, with an outline and square corners. The blur relies on an undocumented Windows call, so a Windows update could turn it back into a plain background.
- Start at sign-in: a Task Scheduler task named `TrayTweaks` (at sign-in of the current user, run with highest privileges). A Run-key entry doesn't work here, because Windows skips sign-in programs that need elevation. The task points at the exe that was running when the box was ticked; untick and tick again after moving the app.

## Install and updates

On each computer, once, in a PowerShell opened with "Run as administrator":

```powershell
irm https://raw.githubusercontent.com/Jesse-Hufstetler/tray-tweaks/main/installer/install.ps1 | iex
```

That installs the latest release into `C:\Program Files\TrayTweaks`, starts it and sets it to start at sign-in. No .NET SDK or Git is needed. Settings and saved passwords stay on each computer.

To work on the source on an installed computer, run `.\dev.ps1 -Setup` once from an administrator PowerShell in the repo. After that, from a normal one, `.\dev.ps1` builds the source and runs it in place of the installed copy, and `.\dev.ps1 -Done` goes back. Signing in again also brings back the installed copy. Both copies use the same settings, dump folders and passwords.

Every push to `main` that changes the app is built by GitHub Actions (`.github/workflows/release.yml`) into a release whose version is the UTC build time, `YYYY.MMDD.HHMM` (for example `2026.1207.1530`; older releases were `0.2.<run number>`). The version is shown in Settings > Tweaks (with whether the copy is installed or a source build), in the tray tooltip and in the log's start-up line, so identical text on every computer means they are in sync. Source builds get the build time of the local build. The installed copy checks a minute after starting and then hourly, and installs a newer release without asking, then says so in a notification. It waits while the Settings window is open. The tray menu's **Check for updates** does it at once. A download must match the release's checksum and start successfully before it replaces anything. Copies built from source never update themselves.

Because the app runs as administrator, whoever can push to this repository can run code as administrator on every computer that has it installed. Keep two-factor sign-in on for the GitHub account.

To remove it: untick start at sign-in in Settings, exit, and delete the folder.

`app.ico`, the exe's icon, is the favicon from jesse-hufstetler.github.io.
