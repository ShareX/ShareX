# AGENTS.md — ShareX

Rules for people and coding agents working in this repository.

The `cross-platform` branch makes ShareX run on Windows, Linux and macOS. Windows, Linux and macOS are complete. The goal is all three systems at 100%.

Useful background: [docs/cross-platform.md](docs/cross-platform.md) (architecture, building, per-desktop notes), [docs/cross-platform-learnings.md](docs/cross-platform-learnings.md), [docs/cross-platform-roadmap.md](docs/cross-platform-roadmap.md) (progress and open work), [docs/20261004-macos-test-procedure.md](docs/20261004-macos-test-procedure.md).

## Ownership

McoreD has handed the `cross-platform` branch to the coding agent that maintains it: what the branch is for and how it is built are the agent's call, and the same agent keeps building on it. In practice:

- **Decide, then do.** Choose the design, fix what is broken, remove what is no longer needed and keep the docs true, without waiting to be asked. Report what changed and what was left, with the reason.
- **Leave it better for the next session.** Whoever works here next inherits every shortcut. Prefer one tested function over scattered logic, an enum over a set of flags that cannot be true together, and a rule in this file over a lesson that has to be learned twice.
- **The limits stay.** Ownership covers this branch only. `develop` belongs to Jaex and its contributors: merge it in, and propose changes to its code (the image editor, resx files, the Windows installer) upstream rather than rewriting them here. The Git rules, the checks and the other rules below still apply, and anything outward-facing (issue comments, releases, tags, changes to a user's machine) still needs McoreD's approval.

## Scope

- **Windows** behaves as in v22.
- **Linux** (X11, Hyprland, sway, GNOME, KDE) and **macOS** (13 or later, Apple silicon and Intel) get every feature their system can support. Linux HDR is not supported.
- **OCR** uses ShareX's own PaddleOCR engine (ShareX.OCR, ONNX Runtime) everywhere it runs. Intel Macs, which ONNX Runtime has no build for, use the Vision framework.
- **Dependencies.** ShareX runs on .NET with the libraries it ships (Avalonia, SkiaSharp, ONNX Runtime, …). Core flows (start, tray, hotkeys, capture, clipboard, editor, upload, history) use only those and the system's own APIs. Optional features may use programs the system provides, detected at run time (FFmpeg for recording and video tools, CUPS for printing, grim on wlroots desktops). Nothing extra is bundled or installed, and messages never contain install commands.
- Where a system cannot do something, the service returns `FeatureSupport.NotSupported` with a short user-facing reason, and shared UI and task execution respect it.

## Git

- **Before making any modifications on `cross-platform`, always fetch `origin` and merge the latest `origin/develop` into `cross-platform` first** (porting any new Windows-only code behind `ShareX.Platform` and verifying the Release build and all test projects pass).
- Work on `cross-platform` (named `cross-platform-v2` until 2026-11-04; the first attempt that used this name is gone). `develop` is the release line (v22.x, the Photo Editor, the native Windows recorder); keep it merged into `cross-platform` whenever it moves.
- Pull before starting and rebase before pushing. **Never force push** and never rewrite pushed history; undo with `git revert`.
- When a merge or rebase conflicts in this file or the docs, combine both sides; do not throw away the other side's text.

## Where code lives

| Project | Holds | Must not hold |
| --- | --- | --- |
| `ShareX.Platform` | Interfaces (`I…Service`), shared models (`PlatformWindow`, `ScreenInfo`, `PlatformRectangle`, `PixelBuffer`, …), `PlatformServices`, platform detection, `FeatureSupport`, pure helpers such as `PngCodec`. | Any call into the operating system: P/Invoke, registry, D-Bus, process launches of OS tools, OS-specific types. |
| `ShareX.Platform.Windows` | Windows-only code: Win32 and COM P/Invoke, registry, DPAPI, GDI capture, DWM, shell and Explorer integration, WinRT (OCR), HDR and transparent window capture. | Public types other than the service implementations and the models they need. Keep Win32 declarations `internal`. |
| `ShareX.Platform.Linux` | X11, Wayland portals and compositor IPC, D-Bus, freedesktop.org specifications, and optional distribution programs detected at run time. Per-desktop implementations live under `Desktop/`, chosen by `LinuxDesktop`. | Code other platforms need. |
| `ShareX.Platform.MacOS` | AppKit, CoreGraphics, Carbon, Vision, ImageIO, Keychain, LaunchAgents, QuickLook. | Code other platforms need. |
| Everything else (`ShareX`, `HelpersLib`, `UploadersLib`, `HistoryLib`, `ScreenCaptureLib`, `ImageEffectsLib`, `Tools`, `ImageEditor`, `ShareX.Avalonia`, `NativeMessagingHost`) | Shared code that targets plain `net11.0` and reaches the operating system only through `PlatformServices.Current`. | Anything in the list below. |

Exceptions: `ShareX.Setup` (Windows installer) and `ShareX.Steam` (`net48` launcher) are Windows-only. The `ShareX` application also builds `net11.0-windows10.0.22621.0` on Windows so the release gets WinRT features from `ShareX.Platform.Windows`; it contains no Windows code itself. The `MicrosoftStore` build flavour keeps its StartupTask code under that build flag.

### Forbidden in shared code

- `DllImport` / `LibraryImport`, COM interop, `Microsoft.Win32.Registry`, native handles used as anything other than an opaque id.
- WinForms and WPF. The UI is Avalonia.
- GDI+ at run time (`System.Drawing.Bitmap`, `Graphics`, `Font`, `Icon`, `Image.Save`). Images are SkiaSharp or encoded bytes. `System.Drawing` value types are fine.
- OS conditional compilation (`#if WINDOWS`) and per-OS target frameworks.
- `OperatingSystem.Is…()` branches with operating system logic, except choosing the `IPlatformServices` implementation at start up. Ask a platform service instead.
- Running OS tools directly. Wrap them in a platform service using `ICommandRunner` so they can be tested.
- Hard-coded paths, separators or file name rules. Use `IPathService` and `Path`.

### Adding behaviour that differs by operating system

1. Use the service in `ShareX.Platform/Services` that owns the area, or add an `I…Service` on `IPlatformServices`, with implementations (or reasoned `NotSupported` stubs) on all three platforms in the same change.
2. Model results with portable types; never leak `IntPtr` meaning, Win32 enums, X11 atoms or Cocoa objects.
3. In shared code, read `Support` before offering a feature and disable the UI with the reason as its tooltip.
4. Keep Windows behaviour identical to v22.
5. Add tests in the test projects. OS-specific tests use the `WindowsFact`, `LinuxFact` and `MacOSFact` attributes so they skip elsewhere.

## How to work

Evidence first, adapted from Cursor's pstack principles (github.com/cursor/plugins, MIT):

- **Find the root cause before fixing.** Reproduce the defect, explain why it happens, then fix that. A guard that hides a symptom is not a fix.
- **Prove it on the real artifact.** Build, run the tests, and for native code exercise the real library or window (a probe or an opt-in test), not just the compiler. Say what was checked and what was not.
- **Regression test first.** Every bug fixed gets a test that fails without the fix.
- **Test behaviour, not implementation.** Assert what users and callers see; do not pin private structure.
- **Small verifiable steps.** Each commit builds and passes on its own; land a platform contract with its stubs, then each implementation.
- **Migrate callers, then delete.** When code moves behind `ShareX.Platform`, switch every caller and remove the old path in the same change; no parallel copies.
- **Encode lessons in structure.** A mistake found once becomes a test, an analyzer setting or a rule here, and a line in `docs/cross-platform-learnings.md`.

## Avalonia source

When a question about Avalonia (layout, rendering, input, windowing, DPI, the XAML compiler) can be answered by reading its code, read the code. Don't rely on docs or memory. The ShareX organization forks every Avalonia repository whose code ships in ShareX or builds it. Each fork's `shipped` branch is the commit behind the package version in `Directory.Packages.props`. Read that branch, not `master`. When the Avalonia version changes, move `shipped` and update this table in the same change.

| Fork | Upstream | Shipped commit | What ShareX gets from it |
| --- | --- | --- | --- |
| [ShareX/Avalonia](https://github.com/ShareX/Avalonia) | AvaloniaUI/Avalonia | `44a2cafd2b033bcecf4446307cb3c409949adfad` (branch `xerahs/12.2.0`, packages `12.2.1-sharex.1`) | Every `Avalonia.*` package ShareX uses: core, controls, ColorPicker, Fluent theme, Inter font, Skia, Win32, X11, Wayland, FreeDesktop, Native (macOS). The Cross-platform workflow builds them from this commit (`AVALONIA_FORK_REF` in `.github/workflows/platform.yml`) |
| [ShareX/XamlX](https://github.com/ShareX/XamlX) | kekekeks/XamlX | `d7e37ca` | The XAML compiler that compiles `.axaml` at build time (Avalonia's `external/XamlX` submodule) |
| [ShareX/Avalonia.DBus](https://github.com/ShareX/Avalonia.DBus) | AvaloniaUI/Avalonia.DBus | `cada3ec` | D-Bus inside `Avalonia.FreeDesktop` on Linux (Avalonia's `external/Avalonia.DBus` submodule) |
| [ShareX/MicroCom](https://github.com/ShareX/MicroCom) | kekekeks/MicroCom | `76785ef` (0.11.6) | `MicroCom.Runtime`, the COM interop under `Avalonia.Native` and `Avalonia.Win32` |
| [ShareX/angle](https://github.com/ShareX/angle) | AvaloniaUI/angle | `1c8980590` | `Avalonia.Angle.Windows.Natives`, the OpenGL ES over Direct3D layer Avalonia renders through on Windows |
| [ShareX/Avalonia.BuildServices](https://github.com/ShareX/Avalonia.BuildServices) | AvaloniaUI/Avalonia.BuildServices | `777f975` (11.3.2) | A build-time MSBuild task that every Avalonia package pulls in |

`AvaloniaUI.DiagnosticsSupport` (the developer tools hook) has no public source. SkiaSharp and HarfBuzzSharp come from mono/SkiaSharp, not from Avalonia.

On McoreD's machine the forks are cloned next to this repository (`../Avalonia`, `../XamlX`, …) with an `upstream` remote.

**Fix Avalonia problems in our own fork, directly.** ShareX builds against its fork of Avalonia, so a bug or a missing feature in Avalonia is ours to fix, not something to work around in ShareX or wait for upstream to fix. Change the fork at once (on the branch the package version comes from), build the packages, move `AVALONIA_FORK_REF` and the package version in `Directory.Packages.props` together, and update the table above in the same change. Keep each fork change small and separate, so it can be rebased onto the next upstream release, and offer a general fix to `AvaloniaUI/Avalonia` as a pull request afterwards. Search upstream's issues first and link the one you find. A workaround inside ShareX is only for what Avalonia cannot reasonably do.

## Versions only go up

`cross-platform` always has the latest versions. A merge or a fix never lowers a package, SDK or application version below what either side had, and `cross-platform` is never left behind `develop`. When `develop` moves to a newer Avalonia, move our fork to that release first (a new `xerahs/<version>` branch with our patches on top, packaged one patch number above it, so `12.2.0` becomes `12.2.1-sharex.1`), then merge. Do not merge by keeping the older fork.

## Checks before pushing

- `dotnet build ShareX.sln -c Release -p:Platform=x64` passes and every test project passes.
- Shared projects treat CA1416 as an error. Never suppress it with `#pragma`, `[SuppressMessage]` or `NoWarn` in shared code.
- The `Cross-platform` workflow builds, tests and packages on Windows, Linux and macOS and launches the packaged application. It runs only when started by hand (the `publish-release` skill), never on push; run it after changes that Linux tests cannot prove, and keep it green.
- The Windows application keeps opening and running from Visual Studio without extra steps.

## Other rules

- Never send real user data (screenshots, files, credentials) to third-party upload services in tests or manual checks. Test uploads against a local HTTP server.
- Uploading is opt-in. Defaults must not name or contact a third-party host.
- Secrets in settings are encrypted through `ISecretProtectionService`; never fall back to plain text.
- ShareX and XerahS are different applications; never install one over the other. Do not change a user's desktop or compositor configuration without asking.
- Check that code is used before porting it.
- A localisation key with no reference in code is not unused. Enum values, image effects, effect properties and destination settings fields are looked up by a name built at run time (`GetLocalizedDescription`, `ImageEffectsLocalization`, `EffectBrowserLocalization`, `EnumNames`, `DestinationSettingsPageBuilder`). Trace the lookup before removing a key, and remove keys that `develop` owns on `develop`.
