# Clearview

Clearview is a lightweight, productivity-focused desktop web browser for Windows 10/11. It is built with **.NET 8 + WPF** and uses **Microsoft WebView2 (Chromium-based Edge runtime)** for modern web compatibility.

The project is designed around a clear product goal: provide the essentials of a modern browser while avoiding distractions, persistent tracking baggage, and unnecessary feature clutter.

## Highlights

- **Modern, minimal UI** with a clearview-specific visual identity (dark by default, optional light theme)
- **Tabbed browsing** with independent WebView2 tabs
- **Address bar** that accepts both URLs and search queries
- **Privacy-first session model**:
  - No persistent browsing history saved by the app
  - No password saving
  - Session browsing data stored in an isolated per-run WebView2 user-data folder
  - Session profile cleaned on exit (best-effort)
  - Manual “Clear session data” action
- **Link Collector (signature feature)**:
  - Automatically records visited `http/https` pages (title + URL + timestamp)
  - De-duplicates links
  - Manual add/remove/clear
  - Export to **TXT** or **CSV**, or copy to clipboard
  - Session-only (not persisted unless exported)
- **Bookmarks** (persisted separately from browsing session data)
- **Custom New Tab page** with search, quick-access bookmarks, and recently collected links
- **Settings** for appearance, browsing, privacy, and restrictions
- **Restriction system** with centralized toggles (productivity/policy controls)
- **Keyboard shortcuts** for common actions

## Tech stack / selected engine

- **Language/UI framework:** C# / WPF (.NET 8, `net8.0-windows`)
- **Browser engine:** Microsoft Edge **WebView2** (`Microsoft.Web.WebView2`)
- **Rendering engine under the hood:** Chromium (via installed Edge WebView2 Runtime)

### Why WebView2
WebView2 was selected because it provides strong modern web compatibility (HTML5/CSS3/JS, modern TLS), good Windows integration, and a clean embedding model for a native WPF desktop app. It also supports isolated user-data folders, which fits Clearview’s temporary-session privacy model.

### Engine/runtime limitations (important)
- WebView2 requires the **Microsoft Edge WebView2 Runtime** to be installed (it is commonly present on Windows 10/11; the app checks and shows a clear error if missing).
- The app uses an embedded Chromium engine; it does **not** implement its own TLS stack. Certificate/security UI is based on WebView2 navigation results and scheme checks.
- “Restrictions” (disable downloads/devtools/context menu/config pages, etc.) are **application-level policy controls**, not an OS security boundary. A technically capable user can bypass client-side restrictions; for managed environments, pair with Windows/OS policies.

## Project structure

```text
Clearview/
  Clearview.sln
  README.md
  docs/
    ARCHITECTURE.md
  src/
    Clearview.App/
      Assets/
        clearview.ico
        newtab.html
      Core/                # shared UI infrastructure (commands, base VM, tab model)
      Models/              # settings/bookmark/link models
      Services/            # settings, bookmarks, link collector, privacy, theme
      Themes/              # Dark/Light themes + shared styles
      Views/               # Settings and Bookmarks windows
      App.xaml(.cs)        # app startup/composition
      MainWindow.xaml(.cs) # main browser window UI + logic
      MainWindow.Actions.cs
```

## Build & run (Windows 10/11)

### Prerequisites
1. **Windows 10 or Windows 11**
2. **.NET 8 SDK** (or newer SDK that can target .NET 8)
   - Verify: `dotnet --version`
3. **Microsoft Edge WebView2 Runtime** (Evergreen)
   - https://developer.microsoft.com/microsoft-edge/webview2/

### Build
From the `Clearview` folder:

```powershell
dotnet restore
dotnet build -c Release
```

### Run
```powershell
dotnet run --project .\src\Clearview.App\Clearview.App.csproj
```

Or launch the built executable:

```text
src\Clearview.App\bin\Release\net8.0-windows\Clearview.exe
```

### Publish (self-contained optional)
Framework-dependent (smaller, requires .NET runtime installed):

```powershell
dotnet publish .\src\Clearview.App\Clearview.App.csproj -c Release -r win-x64 --self-contained false
```

Self-contained (larger, no .NET runtime required on target):

```powershell
dotnet publish .\src\Clearview.App\Clearview.App.csproj -c Release -r win-x64 --self-contained true
```

## Usage notes

### Keyboard shortcuts
- `Ctrl + L` — Focus address bar
- `Ctrl + T` — New tab
- `Ctrl + W` — Close tab
- `Ctrl + R` / `F5` — Reload
- `Alt + Left` — Back
- `Alt + Right` — Forward
- `Ctrl + Shift + L` — Open/close Link Collector
- `F11` — Toggle fullscreen
- `Ctrl + +` — Zoom in
- `Ctrl + -` — Zoom out
- `Ctrl + 0` — Reset zoom
- `Ctrl + D` — Bookmark current page
- `Ctrl + Tab` / `Ctrl + Shift + Tab` — Next/previous tab

### Privacy model
- The app creates a **unique WebView2 user-data folder per run** under `%LOCALAPPDATA%\Clearview\Session\...`
- On exit, Clearview attempts to delete the session folder(s) to remove cookies/cache/site data.
- Bookmarks and settings are stored separately under `%LOCALAPPDATA%\Clearview\`:
  - `settings.json`
  - `bookmarks.json`
- The Link Collector is **in-memory only** and is cleared when the app closes unless you export it.

### Restrictions
Restrictions are configured in **Settings > Restrictions** and are applied centrally when tabs are created/configured. Some items are always on in this version to match the privacy model (no persistent history/password saving, extensions disabled).

## Known limitations / future work
- No extension system (by design in v1)
- No persistent history/download manager (by design in v1)
- Restrictions are not a hard security boundary (see note above)
- Packaging as MSIX/installer and auto-update are not included in this source-only delivery
- Future-ready areas: policy provider abstraction, allow/block lists, kiosk mode, managed config, cross-platform UI shell

## License / third-party notices
This project source is provided as-is for the Clearview deliverable. Third-party components:
- **Microsoft.Web.WebView2** (Microsoft) — see NuGet package license
- **.NET / WPF** (Microsoft / .NET Foundation) — MIT license
- Windows system fonts (Segoe UI / Segoe Fluent Icons) are subject to Microsoft font licensing

See also: `docs/ARCHITECTURE.md`.
