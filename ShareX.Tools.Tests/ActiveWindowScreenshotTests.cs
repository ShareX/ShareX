using ShareX.Platform;
using ShareX.Platform.Imaging;
using ShareX.ScreenCaptureLib;
using Xunit;

namespace ShareX.Tools.Tests;

[Collection("Inspector native window")]
public sealed class ActiveWindowScreenshotTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DirectCaptureDoesNotEnumerateWindowsAndKeepsRequestedOptions(bool transparent)
    {
        var capture = new DirectCapture();
        PlatformServices.Initialize(new CaptureOnlyPlatform(capture));
        try
        {
            var screenshot = new Screenshot { CaptureCursor = true, CaptureShadow = true };
            using var image = transparent ? await screenshot.CaptureActiveWindowTransparentAsync() : await screenshot.CaptureActiveWindowAsync();
            Assert.NotNull(image);
            Assert.Equal(2, image.Width);
            Assert.Equal(1, image.Height);
            Assert.NotNull(capture.Request);
            Assert.Equal(ScreenCaptureMode.ActiveWindow, capture.Request.Mode);
            Assert.Equal(0, capture.Request.WindowHandle);
            Assert.True(capture.Request.IncludeCursor);
            Assert.True(capture.Request.Window.IncludeShadow);
            Assert.Equal(transparent, capture.Request.Window.Transparent);
            Assert.Equal(transparent ? (byte)128 : (byte)255, image.GetPixel(0, 0).Alpha);
        }
        finally { PlatformServices.Shutdown(); }
    }

    private sealed class DirectCapture : IScreenCaptureService
    {
        public ScreenCaptureRequest? Request { get; private set; }
        public FeatureSupport Support => FeatureSupport.Supported;
        public ScreenCaptureFeatures Features => ScreenCaptureFeatures.ActiveWindow;
        public PermissionState GetPermissionState() => PermissionState.NotRequired;
        public bool RequestPermission() => true;
        public IReadOnlyList<ScreenInfo> GetScreens() => [];
        public CursorCapture? CaptureCursor() => null;
        public Task<ScreenCaptureResult> CaptureAsync(ScreenCaptureRequest request, CancellationToken cancellationToken = default)
        {
            Request = request;
            byte alpha = request.Window.Transparent ? (byte)128 : (byte)255;
            var pixels = new PixelBuffer(2, 1, new byte[] { 64, 64, 64, alpha, 64, 64, 64, alpha });
            return Task.FromResult(new ScreenCaptureResult(pixels, new PlatformRectangle(0, 0, 2, 1), "test active window"));
        }
    }
    private sealed class CaptureOnlyPlatform(IScreenCaptureService capture) : IPlatformServices
    {
        public IShellService Shell => throw new NotImplementedException();
        public IWindowManagementService WindowManagement => throw new NotImplementedException();
        public PlatformInfo Info => throw new NotImplementedException();
        public IPathService Paths => throw new NotImplementedException();
        public IStartupService Startup => throw new NotImplementedException();
        public IClipboardService Clipboard => throw new NotImplementedException();
        public IScreenCaptureService ScreenCapture => capture;
        public IScreenRecordingService ScreenRecording => throw new NotImplementedException();
        public IHotkeyService Hotkeys => throw new NotImplementedException();
        public IWindowService Windows => throw new NotImplementedException();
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
