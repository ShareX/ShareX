#region License Information (GPL v3)

/*
    ShareX - A program that allows you to take screenshots and share any file type
    Copyright (c) 2007-2026 ShareX Team

    This program is free software; you can redistribute it and/or
    modify it under the terms of the GNU General Public License
    as published by the Free Software Foundation; either version 2
    of the License, or (at your option) any later version.

    This program is distributed in the hope that it will be useful,
    but WITHOUT ANY WARRANTY; without even the implied warranty of
    MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
    GNU General Public License for more details.

    You should have received a copy of the GNU General Public License
    along with this program; if not, write to the Free Software
    Foundation, Inc., 51 Franklin Street, Fifth Floor, Boston, MA  02110-1301, USA.

    Optionally you can also view the license at <http://www.gnu.org/licenses/>.
*/

#endregion License Information (GPL v3)

using ShareX.HelpersLib;
using ShareX.Platform;
using Xunit;

namespace ShareX.Tools.Tests;

[Collection("Inspector native window")]
public sealed class CaptureHelpersTests
{
    [Fact]
    public void FindWindowByTitleMatchesExactTitleCaseInsensitivelyBeforeSubstring()
    {
        PlatformWindow[] windows =
        [
            new(1, "My App - Settings", "app", 1, new PlatformRectangle(0, 0, 100, 100), false),
            new(2, "app", "app", 2, new PlatformRectangle(0, 0, 100, 100), false)
        ];
        PlatformInfo info = new(OperatingSystemKind.Windows, DisplayServer.Unknown, DesktopEnvironment.Unknown, "Unknown", false);
        PlatformServices.Initialize(new StubPlatform(info, new StubWindowService(windows, 0, null), new StubWindowManagementService(null), new StubScreenCaptureService([])));
        try
        {
            Assert.Equal(new IntPtr(2), CaptureHelpers.FindWindowByTitle("APP"));
            Assert.Equal(new IntPtr(1), CaptureHelpers.FindWindowByTitle("settings"));
        }
        finally
        {
            PlatformServices.Shutdown();
        }
    }

    [Theory]
    [InlineData("GameWindowClass", true)]
    [InlineData("Progman", false)]
    [InlineData("WorkerW", false)]
    public void IsActiveWindowFullscreenHandlesUntitledWindowsAndExcludesDesktop(string className, bool expected)
    {
        PlatformRectangle screenBounds = new(0, 0, 1920, 1080);
        WindowDetails details = new(42, string.Empty, className, "game", "game.exe", 42, screenBounds, screenBounds, [], [], false, null);
        PlatformInfo info = new(OperatingSystemKind.Windows, DisplayServer.Unknown, DesktopEnvironment.Unknown, "Unknown", false);
        ScreenInfo[] screens = [new("main", "main", screenBounds, screenBounds, true, 1)];
        PlatformServices.Initialize(new StubPlatform(info, new StubWindowService([], 42, null), new StubWindowManagementService(details), new StubScreenCaptureService(screens)));
        try
        {
            Assert.Equal(expected, CaptureHelpers.IsActiveWindowFullscreen());
        }
        finally
        {
            PlatformServices.Shutdown();
        }
    }

    [Fact]
    public void IsActiveWindowFullscreenUsesActiveWindowOutsideWindows()
    {
        PlatformRectangle screenBounds = new(0, 0, 1920, 1080);
        PlatformWindow activeWindow = new(7, "Video", "mpv", 7, screenBounds, false);
        PlatformInfo info = new(OperatingSystemKind.Linux, DisplayServer.X11, DesktopEnvironment.Unknown, "Unknown", false);
        ScreenInfo[] screens = [new("main", "main", screenBounds, screenBounds, true, 1)];
        PlatformServices.Initialize(new StubPlatform(info, new StubWindowService([], 7, activeWindow), new StubWindowManagementService(null), new StubScreenCaptureService(screens)));
        try
        {
            Assert.True(CaptureHelpers.IsActiveWindowFullscreen());
        }
        finally
        {
            PlatformServices.Shutdown();
        }
    }

    private sealed class StubScreenCaptureService(IReadOnlyList<ScreenInfo> screens) : IScreenCaptureService
    {
        public FeatureSupport Support => FeatureSupport.Supported;
        public ScreenCaptureFeatures Features => ScreenCaptureFeatures.None;
        public PermissionState GetPermissionState() => PermissionState.NotRequired;
        public bool RequestPermission() => true;
        public IReadOnlyList<ScreenInfo> GetScreens() => screens;
        public CursorCapture? CaptureCursor() => null;
        public Task<ScreenCaptureResult> CaptureAsync(ScreenCaptureRequest request, CancellationToken cancellationToken = default) => throw new NotImplementedException();
    }

    private sealed class StubWindowManagementService(WindowDetails? details) : IWindowManagementService
    {
        public FeatureSupport Support => FeatureSupport.Supported;
        public FeatureSupport BorderlessSupport => FeatureSupport.NotSupported("stub");
        public long GetWindowAt(PlatformPoint point, bool topLevel) => 0;
        public WindowDetails? GetDetails(long windowHandle) => details;
        public byte[]? GetIcon(long windowHandle) => null;
        public bool SetTopMost(long windowHandle, bool topMost) => false;
        public bool SetOpacity(long windowHandle, byte opacity) => false;
        public bool ToggleBorderless(long windowHandle, bool useWorkingArea) => false;
    }

    private sealed class StubWindowService(IReadOnlyList<PlatformWindow> windows, long activeHandle, PlatformWindow? activeWindow) : IWindowService
    {
        public FeatureSupport Support => FeatureSupport.Supported;
        public FeatureSupport OverlaySupport => FeatureSupport.NotSupported("stub");
        public IReadOnlyList<PlatformWindow> GetWindows() => windows;
        public PlatformWindow? GetActiveWindow() => activeWindow;
        public long GetActiveWindowHandle() => activeHandle;
        public PlatformRectangle? GetWindowBounds(long windowHandle) => null;
        public PlatformRectangle? GetClientBounds(long windowHandle) => null;
        public PlatformPoint? GetCursorPosition() => null;
        public double GetOwnWindowPixelScale(PlatformPoint point) => 1;
        public void ReleaseMouseCapture() { }
        public bool ConfineCursor(long windowHandle) => false;
        public void ReleaseCursorConfinement() { }
        public IReadOnlyList<SnapTarget> GetSnapTargets(bool includeControls, long ignoredHandle, CancellationToken cancellationToken = default) => [];
        public bool SetCursorPosition(PlatformPoint position) => false;
        public bool ActivateWindow(long windowHandle) => false;
        public bool RestoreWindow(long windowHandle) => false;
        public bool SetOverlayStyle(long windowHandle, bool clickThrough) => false;
        public bool SetWindowShape(long windowHandle, IReadOnlyList<PlatformRectangle> visibleAreas) => false;
        public IScreenOverlay CreateOverlay(PlatformRectangle screenBounds) => throw new NotImplementedException();
    }

    private sealed class StubPlatform(PlatformInfo info, IWindowService windows, IWindowManagementService windowManagement, IScreenCaptureService capture) : IPlatformServices
    {
        public IShellService Shell => throw new NotImplementedException();
        public IWindowManagementService WindowManagement => windowManagement;
        public PlatformInfo Info => info;
        public IPathService Paths => throw new NotImplementedException();
        public IStartupService Startup => throw new NotImplementedException();
        public IClipboardService Clipboard => throw new NotImplementedException();
        public IScreenCaptureService ScreenCapture => capture;
        public IScreenRecordingService ScreenRecording => throw new NotImplementedException();
        public IHotkeyService Hotkeys => throw new NotImplementedException();
        public IWindowService Windows => windows;
        public IInputService Input => throw new NotImplementedException();
        public INotificationService Notifications => throw new NotImplementedException();
        public IShellIntegrationService ShellIntegration => throw new NotImplementedException();
        public ICredentialService Credentials => throw new NotImplementedException();
        public ISecretProtectionService Secrets => throw new NotImplementedException();
        public IThumbnailService Thumbnails => throw new NotImplementedException();
        public ISystemPreferencesService Preferences => throw new NotImplementedException();
        public ISystemInfoService SystemInfo => throw new NotImplementedException();
        public ICodeSignatureService CodeSignature => throw new NotImplementedException();
        public IOcrService Ocr => throw new NotImplementedException();
        public ITaskbarService Taskbar => throw new NotImplementedException();
        public ISystemGraphicsService Graphics => throw new NotImplementedException();
        public IPrintService Printing => throw new NotImplementedException();
        public ISoundService Sounds => throw new NotImplementedException();
        public IDesktopWallpaperService Wallpaper => throw new NotImplementedException();
        public IApplicationSessionService Session => throw new NotImplementedException();
        public ITrayService Tray => throw new NotImplementedException();
        public IApplicationLaunchService ApplicationLaunch => throw new NotImplementedException();
        public void Dispose() { }
    }
}
