# Cross-platform architecture

ShareX moves operating system specific code behind a platform abstraction layer so the same application runs on Windows, macOS and Linux. Requirements are tracked in [#8867](https://github.com/ShareX/ShareX/issues/8867). The work was done on the `cross-platform` branch and is merged into `develop`; progress is in [cross-platform-roadmap.md](cross-platform-roadmap.md), and why things are done this way is in [cross-platform-learnings.md](cross-platform-learnings.md).

This document describes the **target** architecture. At the branch point (`develop` `fd61635f2`) WinForms and GDI+ are already gone, the platform projects are not on this branch yet (task M1), and the libraries still target `net11.0-windows`. The migration debt list in [AGENTS.md](../AGENTS.md) tracks the gap.

## Projects

| Project | Target | Purpose |
| --- | --- | --- |
| `ShareX.Platform` | `net11.0` | Interfaces, `PlatformServices`, `PlatformDetector`, `PlatformInfo`, `LinuxDistribution`, `LinuxPackages`, portable models and helpers. No operating system calls. |
| `ShareX.Platform.Windows` | `net11.0` and `net11.0-windows10.0.22621.0` | Win32, COM and WinRT implementations. Behaviour is identical to the code they replace. The Windows SDK target adds WinRT features (the native screen recorder). |
| `ShareX.Platform.MacOS` | `net11.0` | AppKit, CoreGraphics, Carbon, Keychain and LaunchAgent implementations. |
| `ShareX.Platform.Linux` | `net11.0` | X11, Wayland (portals, wlroots tools, Hyprland and sway IPC), freedesktop.org (XDG, D-Bus, Secret Service, thumbnails). |
| `ShareX.Platform.Tests` | `net11.0` | xUnit tests for parsers and argument building; run on all three operating systems. |
| `ShareX.HelpersLib`, `ShareX.UploadersLib`, `ShareX.HistoryLib`, `ShareX.ImageEffectsLib`, `ShareX.ScreenCaptureLib`, `ShareX.Tools`, `ShareX.ImageEditor`, `ShareX.Avalonia`, `ShareX.NativeMessagingHost` | `net11.0` | Portable code. Anything that needs the operating system goes through `PlatformServices.Current`. |
| `ShareX` | `net11.0` and `net11.0-windows10.0.22621.0` | The application. Chooses the platform services at start up; contains no operating system code itself. |
| `ShareX.Setup`, `ShareX.Steam` | Windows only | Installer and Steam launcher. |

## Services

`IPlatformServices` exposes one service per area. Every service reports a `FeatureSupport` value; when a feature is unavailable the reason is user facing and, on Linux, names the package and the install command for the running distribution.

| Service | Windows | macOS | Linux X11 | Linux Wayland |
| --- | --- | --- | --- | --- |
| `IPathService` | Known folders | `~/Library` | XDG base directories | XDG base directories |
| `IStartupService` | Run registry key | LaunchAgent plist | XDG autostart `.desktop` | XDG autostart `.desktop` |
| `IClipboardService` | Win32 clipboard | NSPasteboard | xclip or xsel | wl-clipboard (also used for copying, since Wayland apps cannot read the XWayland clipboard) |
| `IScreenCaptureService` | GDI, HDR tone mapping, window and transparent window capture | `screencapture` (Screen Recording permission); cursor from NSCursor | Xlib | grim on wlroots, otherwise the xdg-desktop-portal Screenshot interface |
| `IScreenRecordingService` | FFmpeg gdigrab, ddagrab, DirectShow | FFmpeg avfoundation | FFmpeg x11grab | wf-recorder into FFmpeg on Hyprland and sway; ScreenCast portal with GStreamer's PipeWire plugin on GNOME, KDE and others |
| `IHotkeyService` | RegisterHotKey | Carbon hot keys | XGrabKey | Hyprland: portal GlobalShortcuts with keys bound by ShareX; sway: IPC binds; GNOME, KDE: portal GlobalShortcuts (needs the `sharex.desktop` entry) |
| `IWindowService` | Win32 windows and child controls, cursor, overlays | CGWindowList | EWMH, XShape | Hyprland and sway IPC only |
| `IWindowManagementService` | Inspect, top most, opacity, borderless | Inspect (CGWindowList, NSRunningApplication); changing other windows not allowed by macOS | EWMH | Hyprland and sway IPC only |
| `IInputService` | SendInput, WM_VSCROLL, low-level mouse hook | Quartz events (Accessibility permission) | XTEST | Hyprland key shortcuts only |
| `IOcrService` | Not used: ShareX.OCR (PaddleOCR) | Vision, used only on Intel Macs | Not used: ShareX.OCR | Not used: ShareX.OCR |
| `INotificationService` | ShareX notification window | Notification Center (`osascript`) | org.freedesktop.Notifications or notify-send | Same as X11 |
| `IShellService` | ShellExecute and Explorer select | `open` and `open -R`; MIME types from uniform type identifiers | xdg-open and FileManager1 D-Bus | Same as X11 |
| `IShellIntegrationService` | Explorer context menu keys under HKCU | Finder Quick Actions in `~/Library/Services`; Launch Services default application for file types | File manager `.desktop` actions | Same as X11 |
| `ICredentialService` | Credential Manager | Keychain | Secret Service (secret-tool) | Same as X11 |
| `ISecretProtectionService` | DPAPI | AES-GCM with an owner-only key file | AES-GCM with an owner-only key file | Same as X11 |
| `IThumbnailService` | Explorer shell thumbnails | QuickLook (`qlmanage`) | freedesktop.org thumbnail cache | Same as X11 |
| `IPrintService` | System.Drawing.Printing and the print dialog | CUPS `lp` | CUPS `lp` (no printer dialog) | Same as X11 |
| `ISoundService` | PlaySound | afplay | pw-play, paplay or aplay | Same as X11 |
| `ITaskbarService` | ITaskbarList3 progress | Dock badge | Unity launcher API (KDE, Dash to Dock, Plank) | Same as X11 |
| `ISystemGraphicsService` | Not yet (W4: DirectWrite emoji, Win32 cursors) | NSCursor images; emoji drawn by ShareX | Cursor theme via libXcursor | Same as X11 |
| `ISystemInfoService`, `ISystemPreferencesService` | OS name, elevation, wheel lines, small icon size, task bar theme | `sw_vers`, defaults | os-release, defaults | Same as X11 |

## Linux desktops

Linux differs between compositors as much as between operating systems, so `ShareX.Platform.Linux` is desktop aware as well. `Desktop/LinuxDesktop` classifies the session (X11, Hyprland, sway, GNOME, KDE, other Wayland) and decides which implementation a service uses there; services that differ between compositors ask it instead of checking the desktop themselves. Desktop-specific pieces live under `Desktop/`, for example `HyprlandShortcutKeyBinder` and `SwayHotkeyService`. Per desktop:

| Area | X11 | Hyprland | sway | GNOME, KDE (Wayland) |
| --- | --- | --- | --- | --- |
| Windows, pointer, monitor layout | `X11WindowBackend` (EWMH, Xlib, RandR) | `HyprlandWindowBackend` (hyprctl; `HyprlandDispatcher` speaks Lua or classic dispatchers) | `SwayWindowBackend` (swaymsg) | not exposed (`UnsupportedWindowBackend`) |
| Screen capture | `X11CaptureBackend` | `GrimCaptureBackend` | `GrimCaptureBackend` | `PortalCaptureBackend` |
| Screen recording | `X11GrabRecordingBackend` | `WfRecorderRecordingBackend` | `WfRecorderRecordingBackend` | `PortalRecordingBackend`: ScreenCast portal, GStreamer `pipewiresrc`, frames cropped and passed to FFmpeg as YUV4MPEG |
| Hotkeys | `X11HotkeyService` | portal + `HyprlandShortcutKeyBinder` | `SwayHotkeyService` | portal |

The services (`LinuxWindowService`, `LinuxScreenCaptureService`, `LinuxScreenRecordingService`, `IHotkeyService`) are façades over these.

## Start up

`Program` calls `PlatformServices.Initialize` once with `WindowsPlatformServices`, `MacPlatformServices` or `LinuxPlatformServices`, chosen by operating system. That is the only operating system check in shared code. After that everything uses `PlatformServices.Current`, and `PlatformServices.Shutdown` disposes it on exit.

## Linux distribution awareness

`PlatformDetector` reads `/etc/os-release` into `LinuxDistribution` (family, immutable variants, package manager) and detects the display server and desktop environment. `LinuxPackages.Missing` names the distribution's package for a missing optional program in a feature's support reason; ShareX never shows install commands or installs anything (AGENTS.md, "Linux dependencies").

## Scrolling capture per desktop

Scrolling capture needs a screenshot of the selected window and a way to scroll it. Each scroll method checks its input support right before every step (R33), so a desktop that stops allowing input ends the capture with a reason instead of sending input blindly.

| Desktop | Mouse wheel | Down arrow / Page Down | Scroll message |
| --- | --- | --- | --- |
| Windows | yes | yes | yes |
| X11 (Xfce, Cinnamon, MATE, …) | yes (XTEST) | yes (XTEST) | no: only Windows lets one application drive another's scroll bars |
| Hyprland | no | yes (compositor key shortcuts) | no |
| sway, GNOME, KDE (Wayland) | no | no | no |

On sway, GNOME and KDE scrolling capture is reported unsupported with the Wayland reason. The RemoteDesktop portal could provide input there later; it asks the user for permission each session.

## Linux package

`Scripts/install-linux.sh` builds and installs ShareX for the current user under `~/.local` (no root). `Scripts/install-linux.sh --package DIR` makes a self-contained `ShareX-<version>-linux-x64.tar.gz` (or `-arm64`); users extract it and run `./install.sh`, which needs neither the .NET SDK nor root, and `./install.sh --uninstall` removes it while keeping settings and screenshots. Flatpak is deferred: its sandbox blocks the compositor IPC, X11 window access and grim that capture relies on. The `Linux` workflow builds, tests, packages and runs the installed application headless on every push.

On Fedora (including Fedora 44 with RPM 6.0), install the `.rpm` with `sudo dnf install ./ShareX-*.rpm`, or import `RPM-GPG-KEY-ShareX.asc` (`sudo rpmkeys --import RPM-GPG-KEY-ShareX.asc`) before `sudo rpm -i` when the package is signed; unsigned local/CI `.rpm` packages require `sudo rpm -i --nosignature` under RPM 6.0. `Scripts/package-linux.sh` and the Cross-platform workflow sign `.rpm` packages with SHA-256 OpenPGP via `nfpm` and publish `RPM-GPG-KEY-ShareX.asc` when the repository has these secrets:

| Variable / Secret | Value |
| --- | --- |
| `LINUX_GPG_KEY` (script: `LINUX_GPG_KEY_FILE`) | OpenPGP private key (armored or base64 in workflow; file path in script) |
| `LINUX_GPG_PASSPHRASE` | Private key passphrase, if encrypted (forwarded to `NFPM_RPM_PASSPHRASE`) |
| `LINUX_GPG_KEY_ID` | Optional hex key id |

## macOS release

`Scripts/package-macos.sh arm64|x64 [DIR]` builds `ShareX-<version>-macos-<arch>.zip` and, on a Mac, `ShareX-<version>-macos-<arch>.dmg` (ShareX.app beside a link to Applications). Without signing settings the bundle is signed ad hoc, which runs locally but which Gatekeeper rejects after a download. For a release the script signs every Mach-O file with a Developer ID and the hardened runtime, using `Scripts/macos/ShareX.entitlements` (JIT and unsigned executable memory for .NET, library validation off for its native libraries, microphone, Apple Events), then notarizes and staples the app and the disk image:

| Variable | Value |
| --- | --- |
| `MACOS_SIGN_IDENTITY` | `Developer ID Application: <name> (<team id>)`, in the keychain |
| `MACOS_NOTARY_PROFILE` | a `xcrun notarytool store-credentials` profile, or instead: |
| `MACOS_NOTARY_KEY`, `MACOS_NOTARY_KEY_ID`, `MACOS_NOTARY_ISSUER` | an App Store Connect API key (.p8 path), its key id and issuer id |

The Cross-platform workflow packages and starts the app for arm64 (`macos-latest`) and x64 (`macos-15-intel`) when started by hand and uploads both files. `build.yml` runs the same packaging (`packages.yml`) for every dev build and adds the Linux and macOS files to the release in ShareX/DevBuilds. It signs and notarizes when the repository has the secrets `MACOS_CERTIFICATE` (the Developer ID Application certificate and key exported as .p12, base64), `MACOS_CERTIFICATE_PASSWORD`, `MACOS_SIGN_IDENTITY`, `MACOS_NOTARY_KEY` (the .p8, base64), `MACOS_NOTARY_KEY_ID` and `MACOS_NOTARY_ISSUER`, and then checks the result with `spctl`. Release the `.dmg` files: the update checker on macOS looks for `macos-arm64.dmg` or `macos-x64.dmg` in the release and opens its download link.

## Building

.NET 11 SDK on every operating system.

ShareX uses its own build of Avalonia (the `ShareX/Avalonia` fork: Wayland support and the fixes ShareX needs). `Directory.Packages.props` names the package version and `NuGet.config` restores it from `../Avalonia/artifacts/nuget`, next to this checkout, before nuget.org. The package version has no NuGet feed behind it. To build locally, clone `ShareX/Avalonia` next to ShareX at the commit that `AVALONIA_FORK_REF` in `.github/workflows/avalonia-packages.yml` names, then run `./build.sh --target CreateNugetPackages --configuration Release --pack-desktop-only --skip-tests --force-nuget-version <version>` there (macOS also needs `--target CompileNative` first, on a Mac, for `libAvalonia.Native.OSX.dylib`). `avalonia-packages.yml` does exactly that in its `avalonia-native` and `avalonia-packages` jobs and caches the result by commit; the build, pull request and Cross-platform workflows call it and hand the packages to their other jobs. When the fork moves, change the package version in `Directory.Packages.props` and `AVALONIA_FORK_REF` together.

```sh
dotnet build ShareX.sln -c Release -p:Platform=x64
dotnet test ShareX.Platform.Tests
```

Pass `-p:Platform=x64` (or `ARM64`); a plain `dotnet build ShareX.sln` uses `Any CPU`, which the projects do not configure. Building on Linux and macOS needs `Directory.Build.props` (capital B) with `EnableWindowsTargeting` set off Windows; that is task M0.

## Installing on Linux

```sh
Scripts/install-linux.sh              # build a self-contained copy and install it to ~/.local
Scripts/install-linux.sh --uninstall  # remove it; settings and screenshots stay
```

On Linux, settings, history and logs are in `$XDG_CONFIG_HOME/ShareX` (`~/.config/ShareX`), and screenshots go to `ShareX` in the pictures folder. If `ShareX` in the documents folder already has settings from an earlier build, and the config directory has none, ShareX keeps using it, screenshots included; nothing is moved. It notes that choice in `~/.config/ShareX/earlier-folder`, so a start while the documents folder is unavailable does not switch folders. To switch, close ShareX, move `Screenshots` to `ShareX` in the pictures folder, move everything else to `~/.config/ShareX`, delete `earlier-folder`, and check the paths in the settings and history. macOS uses `~/Documents/ShareX`.

The script installs `~/.local/lib/sharex/app`, the `sharex` command and the `sharex.desktop` entry with "Capture region", "Capture full screen" and "Capture active window" actions. The desktop entry is required: xdg-desktop-portal identifies ShareX by it (application id `sharex`) before it grants global hotkeys.

Recommended packages: FFmpeg (recording), wl-clipboard (Wayland) or xclip (X11), grim and wf-recorder (Hyprland, sway), libnotify, libsecret, CUPS (printing). ShareX names the missing package and the install command for the distribution where a feature needs one.

### Hyprland

Hyprland's GlobalShortcuts portal registers ShareX's hotkeys but does not assign keys to them, so ShareX binds each hotkey's keys itself at run time (`hyprctl eval` with `hl.bind` on Lua configurations, `hyprctl keyword bind` on classic ones). Key combinations the configuration already uses, such as Omarchy's Print Screen, are left alone and reported as in use, like a hotkey another application holds on Windows; choose another key in ShareX's hotkey settings. The binds are not written to the configuration, are removed when ShareX exits and are added again after `hyprctl reload`. `hyprctl binds` lists them with "ShareX:" descriptions.

With `xwayland:force_zero_scaling`, ShareX's windows use device pixels; the platform layer converts between them and Hyprland's layout coordinates.

For region capture (and transparent region selection) on Wayland sessions that expose `zwlr_layer_shell_v1` (such as Hyprland and sway), ShareX consumes `ShareX/Avalonia` (`12.2.1-sharex.1`, `SkiaSharp` `4.155.0`, wired via `../Avalonia/artifacts/nuget` in `NuGet.config`), enables native `Avalonia.Wayland` via `.UseWaylandWithFallback()` (`SHAREX_DISABLE_WAYLAND=1` opts out to X11/XWayland), and configures single-monitor `RegionCaptureWindow` and `RegionCaptureTransparentWindow` instances natively on `WaylandLayer.Overlay` (`zwlr_layer_shell_v1`) via `WaylandLayerOverlayHelper`. Multi-monitor spanning overlays continue to use `PlatformOverlayWindowHost` + `WaylandLayerOverlayWindow` (`SHAREX_DISABLE_WAYLAND_LAYER_OVERLAY=1` falls back cleanly), keeping drags unified across monitor seams and above `top`-layer bars (`Waybar`, `Quickshell`). On Windows, `RegionCaptureDpi.PositionAtAnchor` also sets `Win32Properties.SetIgnoreDpiChangeResize(window, true)` alongside `KeepScaleFixed`.
