using ShareX.Platform.Linux;
using Xunit;

namespace ShareX.Platform.Tests;

public class KWinActiveWindowTests
{
    [Fact]
    public void KdeCapturesActiveWindowWithoutWindowEnumeration()
    {
        PlatformInfo kde = new(OperatingSystemKind.Linux, DisplayServer.Wayland, DesktopEnvironment.Kde, "KDE", false);
        Assert.True(LinuxScreenCaptureService.SupportsDirectActiveWindow(kde, hasCaptureBackend: true));
        Assert.False(LinuxScreenCaptureService.SupportsDirectActiveWindow(kde, hasCaptureBackend: false));
        Assert.False(LinuxScreenCaptureService.SupportsDirectActiveWindow(kde, hasCaptureBackend: true, kwinAvailable: false));

        var service = new LinuxScreenCaptureService(kde, new RecordingRunner());
        Assert.False(service.GetFeatureSupport(ScreenCaptureFeatures.Window).IsSupported);
        if (service.Support.IsSupported)
        {
            Assert.True(service.GetFeatureSupport(ScreenCaptureFeatures.ActiveWindow).IsSupported);
        }
    }

    [Theory]
    [InlineData(DesktopEnvironment.Kde, true)]
    [InlineData(DesktopEnvironment.Gnome, false)]
    public void DoesNotAdvertiseKWinOutsideUnsandboxedKde(DesktopEnvironment desktop, bool sandboxed)
    {
        PlatformInfo info = new(OperatingSystemKind.Linux, DisplayServer.Wayland, desktop, "test", sandboxed);
        var service = new LinuxScreenCaptureService(info, new RecordingRunner());
        Assert.False(service.GetFeatureSupport(ScreenCaptureFeatures.ActiveWindow).IsSupported);
    }
}
