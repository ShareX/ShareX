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

using Avalonia;
using ShareX.Platform;
using ShareX.Platform.Imaging;
using Xunit;

namespace ShareX.Tools.Tests;

[Collection("Inspector native window")]
public sealed class ClassicRulerWindowTests
{
    [Theory]
    [InlineData(true, 2.0, 1440, 900, 1.0)]
    [InlineData(false, 2.0, 720, 450, 2.0)]
    public void OverlayLayoutUsesPositionScaling(bool positionsWindowsInPoints, double renderScaling,
        double expectedWidth, double expectedHeight, double expectedScaling)
    {
        PlatformServices.Initialize(new StubPlatform(new StubWindowService(positionsWindowsInPoints)));
        try
        {
            (double width, double height, double scaling) = ClassicRulerWindow.CalculateOverlayLayout(new PixelRect(0, 0, 1440, 900), renderScaling);
            Assert.Equal(expectedWidth, width);
            Assert.Equal(expectedHeight, height);
            Assert.Equal(expectedScaling, scaling);
        }
        finally
        {
            PlatformServices.Shutdown();
        }
    }

    [Fact]
    public async Task CaptureScreenAsyncRejectsUnsupportedCaptureService()
    {
        StubCaptureService capture = new(FeatureSupport.NotSupported("Capture unavailable."));
        PlatformNotSupportedException ex = await Assert.ThrowsAsync<PlatformNotSupportedException>(
            () => ClassicRulerWindow.CaptureScreenAsync(capture, new PixelRect(0, 0, 100, 100), CancellationToken.None));
        Assert.Equal("Capture unavailable.", ex.Message);
        Assert.Equal(0, capture.Calls);
    }

    [Fact]
    public async Task CaptureScreenAsyncPropagatesCancellationToken()
    {
        using CancellationTokenSource cts = new();
        cts.Cancel();
        StubCaptureService capture = new(FeatureSupport.Supported);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => ClassicRulerWindow.CaptureScreenAsync(capture, new PixelRect(0, 0, 100, 100), cts.Token));
        Assert.Equal(1, capture.Calls);
        Assert.Equal(cts.Token, capture.LastToken);
    }

    private sealed class StubCaptureService(FeatureSupport support) : IScreenCaptureService
    {
        public int Calls { get; private set; }
        public CancellationToken LastToken { get; private set; }
        public FeatureSupport Support => support;
        public ScreenCaptureFeatures Features => ScreenCaptureFeatures.None;
        public PermissionState GetPermissionState() => PermissionState.NotRequired;
        public bool RequestPermission() => true;
        public IReadOnlyList<ScreenInfo> GetScreens() => [];
        public CursorCapture? CaptureCursor() => null;

        public Task<ScreenCaptureResult> CaptureAsync(ScreenCaptureRequest request, CancellationToken cancellationToken = default)
        {
            Calls++;
            LastToken = cancellationToken;
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(new ScreenCaptureResult(new PixelBuffer(1, 1, [0, 0, 0, 255]), request.Region, "stub"));
        }
    }

    private sealed class StubWindowService(bool positionsWindowsInPoints) : IWindowService
    {
        public FeatureSupport Support => FeatureSupport.Supported;
        public FeatureSupport OverlaySupport => FeatureSupport.NotSupported("stub");
        public bool PositionsWindowsInPoints => positionsWindowsInPoints;
        public IReadOnlyList<PlatformWindow> GetWindows() => [];
        public PlatformWindow? GetActiveWindow() => null;
        public long GetActiveWindowHandle() => 0;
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

    private sealed class StubPlatform(IWindowService windows) : IPlatformServices
    {
        public IShellService Shell => throw new NotImplementedException();
        public IWindowManagementService WindowManagement => throw new NotImplementedException();
        public PlatformInfo Info => throw new NotImplementedException();
        public IPathService Paths => throw new NotImplementedException();
        public IStartupService Startup => throw new NotImplementedException();
        public IClipboardService Clipboard => throw new NotImplementedException();
        public IScreenCaptureService ScreenCapture => throw new NotImplementedException();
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
