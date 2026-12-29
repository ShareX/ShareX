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

#nullable enable

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ShareX.AvaloniaUI.Input;
using ShareX.AvaloniaUI.Integration;
using ShareX.AvaloniaUI.Windows;
using ShareX.ImageEditor.Core.Annotations;
using ShareX.ImageEditor.Integration;
using ShareX.ImageEditor.Presentation.Controls;
using ShareX.ImageEditor.Presentation.ViewModels;
using ShareX.Platform;
using ShareX.ScreenCaptureLib;
using ShareX.ScreenCaptureLib.Presentation.RegionCapture;
using SkiaSharp;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using System.Text.Json;
using Xunit;
using DrawingRectangle = System.Drawing.Rectangle;

namespace ShareX.ImageEditor.Tests;

public sealed class OverlayWindowTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task LiveX11_LargeRecordingFrameKeepsItsSelectedRegion()
    {
        // This opens only a synthetic frame, never a recorder or screenshot. Opt in on a scaled X11/XWayland desktop.
        if (!OperatingSystem.IsLinux() || !HasUiSession() ||
            Environment.GetEnvironmentVariable("SHAREX_RECORDING_FRAME_TEST") != "1" ||
            Environment.GetEnvironmentVariable("SHAREX_DISABLE_WAYLAND") != "1")
        {
            return;
        }

        await RunOverlayFixtureProcessAsync("recording-large");
    }

    [Theory]
    [InlineData(1u, 0xff1bu, Key.Escape, PhysicalKey.Escape)]
    [InlineData(28u, 0xff0du, Key.Return, PhysicalKey.Enter)]
    [InlineData(30u, 0x0061u, Key.A, PhysicalKey.A)]
    [InlineData(2u, 0x0031u, Key.D1, PhysicalKey.Digit1)]
    [InlineData(59u, 0xffbeu, Key.F1, PhysicalKey.F1)]
    [InlineData(88u, 0xffc9u, Key.F12, PhysicalKey.F12)]
    [InlineData(103u, 0xff52u, Key.Up, PhysicalKey.ArrowUp)]
    [InlineData(15u, 0u, Key.Tab, PhysicalKey.Tab)]
    [InlineData(111u, 0u, Key.Delete, PhysicalKey.Delete)]
    public void OverlayKeyMap_ResolvesEvdevAndKeysyms(
        uint evdevKeycode, uint keysym, Key expectedKey, PhysicalKey expectedPhysical)
    {
        (Key actualKey, PhysicalKey actualPhysical) = OverlayKeyMap.Resolve(evdevKeycode, keysym);
        Assert.Equal(expectedKey, actualKey);
        Assert.Equal(expectedPhysical, actualPhysical);
    }

    [Theory]
    [InlineData("cursor-loader")]
    [InlineData("region-drag")]
    [InlineData("region-edges-175")]
    [InlineData("region-toolbar-click")]
    [InlineData("region-escape")]
    [InlineData("region-keyboard-100")]
    [InlineData("region-keyboard-125")]
    [InlineData("transparent-drag")]
    public async Task AvaloniaOverlayScenarios_RunCleanlyInIsolatedUiProcess(string mode)
    {
        if (!HasUiSession())
        {
            return;
        }

        // The fake platform overlay stands for the Wayland layer-shell overlay, which only exists on Linux. This scenario asserts exact
        // pixels mapped through the machine's real monitors, and on a Windows runner the selection came out at 1178,151 instead of
        // 100,5. Windows and macOS use ordinary windows for region capture, so they are covered by the other scenarios.
        if (mode == "region-drag" && !OperatingSystem.IsLinux())
        {
            return;
        }

        await RunOverlayFixtureProcessAsync(mode);
    }

    /// <summary>
    /// Live Hyprland end-to-end test: constructs a real <see cref="RegionCaptureWindow"/> backed by
    /// <c>WaylandLayerOverlayWindow</c>, verifies it maps on layer 3 ("overlay") via <c>hyprctl layers -j</c>,
    /// measures first-frame render time, and closes cleanly. Runs only when SHAREX_WAYLAND_OVERLAY_TEST=1.
    /// </summary>
    [Fact]
    public async Task LiveHyprland_RegionCaptureWindowMapsOnOverlayLayer()
    {
        if (!OperatingSystem.IsLinux() ||
            Environment.GetEnvironmentVariable("SHAREX_WAYLAND_OVERLAY_TEST") != "1" ||
            string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")))
        {
            return;
        }

        await RunOverlayFixtureProcessAsync("live-hyprland");
    }

    [Fact]
    public async Task LiveHyprland_RegionCaptureWindowUsesNativeAvaloniaLayerShell()
    {
        if (!OperatingSystem.IsLinux() ||
            Environment.GetEnvironmentVariable("SHAREX_WAYLAND_OVERLAY_TEST") != "1" ||
            string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")))
        {
            return;
        }

        await RunOverlayFixtureProcessAsync("live-hyprland-native");
    }

    private static async Task RunOverlayFixtureProcessAsync(string mode)
    {
        ProcessStartInfo info = new("dotnet")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        info.ArgumentList.Add(typeof(NativeProcessFixture).Assembly.Location);
        info.ArgumentList.Add("--overlay-window");
        info.ArgumentList.Add(mode);

        using Process process = Assert.IsType<Process>(Process.Start(info));
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();
        try
        {
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20));
            string diagnostics = await output.WaitAsync(TimeSpan.FromSeconds(2)) +
                await error.WaitAsync(TimeSpan.FromSeconds(2));
            Assert.True(process.ExitCode == 0, diagnostics);
            Assert.Contains("overlay fixture passed: " + mode, diagnostics);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
            }
        }
    }

    internal static int RunFixture(string[] args)
    {
        try
        {
            string mode = args.Single();
            if (mode == "recording-large" && OperatingSystem.IsLinux())
            {
                PlatformServices.Initialize(new ShareX.Platform.Linux.LinuxPlatformServices());
            }
            AvaloniaBootstrapper.EnsureInitialized();
            DesktopServices.Run(async () =>
            {
                try
                {
                    switch (mode)
                    {
                        case "recording-large":
                            await VerifyLargeRecordingFrameAsync();
                            break;
                        case "cursor-loader":
                            VerifyCursorAssetLoader();
                            break;
                        case "region-drag":
                            await VerifyRegionCaptureDragAcrossTopBarAsync();
                            break;
                        case "region-edges-175":
                            await VerifyRegionCaptureEdgesAsync();
                            break;
                        case "region-toolbar-click":
                            await VerifyRegionCaptureToolbarClickAsync();
                            break;
                        case "region-keyboard-100":
                            await VerifyRegionCaptureKeyboardAsync(1.0);
                            break;
                        case "region-keyboard-125":
                            await VerifyRegionCaptureKeyboardAsync(1.25);
                            break;
                        case "region-escape":
                            await VerifyRegionCaptureEscapeCancelsAsync();
                            break;
                        case "transparent-drag":
                            await VerifyTransparentOverlayDragAndClearAsync();
                            break;
                        case "live-hyprland":
                            await VerifyLiveHyprlandRegionCaptureOverlayAsync();
                            break;
                        case "live-hyprland-native":
                            await VerifyLiveHyprlandNativeAvaloniaLayerShellAsync();
                            break;
                        default:
                            throw new ArgumentOutOfRangeException(nameof(args), mode, "Unknown overlay fixture mode.");
                    }

                    return true;
                }
                finally
                {
                    AvaloniaBootstrapper.Shutdown();
                }
            });

            Console.WriteLine("overlay fixture passed: " + mode);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    private static async Task VerifyLargeRecordingFrameAsync()
    {
        Window screenProbe = new();
        var screen = screenProbe.Screens.Primary ?? throw new InvalidOperationException("No primary screen.");
        Assert.True(screen.Scaling > 1, "Run this regression on a fractionally scaled desktop.");
        PixelRect area = screen.WorkingArea;
        DrawingRectangle selected = new(area.X + area.Width / 12, area.Y + area.Height / 7,
            area.Width * 82 / 100, area.Height * 76 / 100);

        using ScreenRecordWindow window = new(selected) { ActivateWindow = false, ShowRecordingButtonLabels = false };
        try
        {
            window.Show();
            await Task.Delay(500);
            Assert.Equal(selected, window.RecordingRegion);
            RecordingRegionBorder border = window.FindControl<RecordingRegionBorder>("RegionBorder")!;
            Assert.Equal(new PixelPoint(selected.X - 1, selected.Y - 1), border.PointToScreen(default));
            Assert.InRange(Math.Abs(border.Bounds.Width * window.RenderScaling - selected.Width - 2), 0, 1);
            Assert.InRange(Math.Abs(border.Bounds.Height * window.RenderScaling - selected.Height - 2), 0, 1);

            window.ChangeState(ScreenRecordState.AfterStart);
            window.ChangeState(ScreenRecordState.AfterRecordingStart);
            await Task.Delay(500);
            Assert.Equal(selected, window.RecordingRegion);
            Assert.Equal(new PixelPoint(selected.X - 1, selected.Y - 1), border.PointToScreen(default));
        }
        finally
        {
            window.Close();
            screenProbe.Close();
        }
    }

    private static void VerifyCursorAssetLoader()
    {
        OverlayCursor cross = CursorAssetLoader.ToOverlayCursor(new Cursor(StandardCursorType.Cross));
        Assert.False(cross.IsBitmap);
        Assert.Equal(OverlayCursorShape.Crosshair, cross.Shape);

        OverlayCursor hand = CursorAssetLoader.ToOverlayCursor(new Cursor(StandardCursorType.Hand));
        Assert.Equal(OverlayCursorShape.Pointer, hand.Shape);

        OverlayCursor sizeAll = CursorAssetLoader.ToOverlayCursor(new Cursor(StandardCursorType.SizeAll));
        Assert.Equal(OverlayCursorShape.Move, sizeAll.Shape);

        OverlayCursor none = CursorAssetLoader.ToOverlayCursor(new Cursor(StandardCursorType.None));
        Assert.Equal(OverlayCursorShape.None, none.Shape);

        OverlayCursor nullCursor = CursorAssetLoader.ToOverlayCursor(null);
        Assert.Equal(OverlayCursorShape.Default, nullCursor.Shape);

        Cursor customCrosshair = CursorAssetLoader.GetCrosshairCursor(1.25);
        OverlayCursor mapped = CursorAssetLoader.ToOverlayCursor(customCrosshair);
        if (PlatformServices.IsInitialized && PlatformServices.Current.Windows.PrefersSystemCursors)
        {
            Assert.False(mapped.IsBitmap);
            Assert.Equal(OverlayCursorShape.Crosshair, mapped.Shape);
        }
        else
        {
            Assert.True(mapped.IsBitmap);
            Assert.True(mapped.Width >= 32 && mapped.Height >= 32);
            Assert.NotNull(mapped.BgraPixels);
        }
    }

    private static async Task VerifyRegionCaptureDragAcrossTopBarAsync()
    {
        FakePlatformOverlayWindow fakeOverlay = new(
            new PlatformRectangle(0, 0, 3200, 1080),
            renderScaling: 1.0,
            transparent: false,
            [
                new OverlayOutputInfo("DP-1", new PlatformRectangle(0, 0, 1920, 1080), 1.0, true),
                new OverlayOutputInfo("HDMI-A-1", new PlatformRectangle(1920, 0, 1280, 1080), 1.0, false)
            ]);

        SKBitmap screenshot = new(3200, 1080, SKColorType.Bgra8888, SKAlphaType.Premul);
        screenshot.Erase(new SKColor(20, 90, 180, 255));
        using (SKCanvas canvas = new(screenshot))
        using (SKPaint paint = new() { Color = new SKColor(240, 200, 40, 255) })
        {
            canvas.DrawRect(new SKRect(100, 5, 2500, 600), paint);
        }

        AvaloniaRegionCaptureRequest request = new()
        {
            Screenshot = screenshot,
            ScreenshotIsOpaque = true,
            ScreenBounds = new DrawingRectangle(0, 0, 3200, 1080),
            EnableAnnotations = false,
            RegionCaptureOptions = new RegionCaptureOptions
            {
                QuickCapture = true,
                DetectWindows = false,
                ShowInfo = false,
                ShowMagnifier = false,
                BackgroundDimStrength = 20
            },
            ImageEditorOptions = new ImageEditorOptions()
        };

        RegionCaptureWindow window = new(request, allowPlatformOverlay: true, customOverlay: fakeOverlay);
        Task<AvaloniaRegionCaptureResult?> captureTask = window.CaptureAsync();

        Assert.True(fakeOverlay.Shown);
        Assert.True(fakeOverlay.PresentCount >= 1);
        Assert.NotNull(fakeOverlay.LastFrame);
        Assert.True(HasNonZeroRgbPixel(fakeOverlay.LastFrame!), "Initial rendered overlay frame should contain visible screenshot pixels.");

        // Start drag directly over the top-bar band (y = 5 on monitor 1) and cross to monitor 2 (x = 2500).
        fakeOverlay.EmitPointer(new OverlayPointerEvent(OverlayPointerEventKind.Move, 100, 5, 10, OverlayInputModifiers.None));
        fakeOverlay.EmitPointer(new OverlayPointerEvent(OverlayPointerEventKind.LeftDown, 100, 5, 11, OverlayInputModifiers.LeftMouseButton));
        fakeOverlay.EmitPointer(new OverlayPointerEvent(OverlayPointerEventKind.Move, 1200, 300, 12, OverlayInputModifiers.LeftMouseButton));
        fakeOverlay.EmitPointer(new OverlayPointerEvent(OverlayPointerEventKind.Move, 2500, 600, 13, OverlayInputModifiers.LeftMouseButton));
        await PumpUiAsync(DispatcherPriority.Render);
        fakeOverlay.EmitPointer(new OverlayPointerEvent(OverlayPointerEventKind.LeftUp, 2500, 600, 14, OverlayInputModifiers.None));

        AvaloniaRegionCaptureResult? result = await captureTask.WaitAsync(Timeout);
        Assert.NotNull(result);
        using (result.Image)
        {
            // RegionSelectionOverlay.CreatePixelRectangle includes both endpoints: (2500 - 100 + 1) x (600 - 5 + 1).
            Assert.Equal(new DrawingRectangle(100, 5, 2401, 596), result.ScreenRectangle);
            Assert.Equal(2401, result.Image.Width);
            Assert.Equal(596, result.Image.Height);
        }

        Assert.True(fakeOverlay.Disposed);
    }

    private static async Task VerifyRegionCaptureEdgesAsync()
    {
        const int width = 2560, height = 1440;
        const double scaling = 1.75;
        PlatformRectangle bounds = new(0, 0, width, height);
        FakePlatformOverlayWindow overlay = new(bounds, scaling, false,
            [new OverlayOutputInfo("fixture", bounds, scaling, true)]);
        SKBitmap screenshot = new(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        screenshot.Erase(SKColors.Gray);
        screenshot.Erase(SKColors.Red, new SKRectI(0, 0, width, 1));
        screenshot.Erase(SKColors.Blue, new SKRectI(0, height - 1, width, height));

        RegionCaptureWindow window = new(new AvaloniaRegionCaptureRequest
        {
            Screenshot = screenshot,
            ScreenshotIsOpaque = true,
            ScreenBounds = new DrawingRectangle(0, 0, width, height),
            EnableAnnotations = false,
            RegionCaptureOptions = new RegionCaptureOptions
            {
                DetectWindows = false, ShowInfo = false, ShowMagnifier = false, BackgroundDimStrength = 0
            },
            ImageEditorOptions = new ImageEditorOptions()
        }, allowPlatformOverlay: true, customOverlay: overlay);

        // The fake overlay sets the render target DPI. Simulate the corresponding window DPI change
        // so Avalonia also lays out at 175%, independent of the desktop running the test.
        PropertyInfo scalingChanged = typeof(Avalonia.Platform.ITopLevelImpl).GetProperty("ScalingChanged")!;
        Action<double> changeScale = Assert.IsType<Action<double>>(scalingChanged.GetValue(window.PlatformImpl));
        changeScale(scaling);
        Assert.Equal(scaling, window.RenderScaling);
        Task<AvaloniaRegionCaptureResult?> capture = window.CaptureAsync();
        await PumpUiAsync(DispatcherPriority.Loaded);

        // Check the frozen preview independently of the crop, which reads the original screenshot.
        byte[] frame = Assert.IsType<byte[]>(overlay.LastFrame);
        Assert.Equal(255, frame[64 * 4 + 2]); // Red at the top, BGRA.
        Assert.Equal(255, frame[((height - 1) * width + 64) * 4]); // Blue at the bottom.

        overlay.EmitPointer(new OverlayPointerEvent(OverlayPointerEventKind.LeftDown, 0, 0, 10, OverlayInputModifiers.LeftMouseButton));
        overlay.EmitPointer(new OverlayPointerEvent(OverlayPointerEventKind.Move, width - 1, height - 1, 11, OverlayInputModifiers.LeftMouseButton));
        await PumpUiAsync(DispatcherPriority.Render);
        overlay.EmitPointer(new OverlayPointerEvent(OverlayPointerEventKind.LeftUp, width - 1, height - 1, 12, OverlayInputModifiers.None));

        AvaloniaRegionCaptureResult result = Assert.IsType<AvaloniaRegionCaptureResult>(await capture.WaitAsync(Timeout));
        using (result.Image)
        {
            Assert.Equal(new DrawingRectangle(0, 0, width, height), result.ScreenRectangle);
            Assert.Equal((width, height), (result.Image.Width, result.Image.Height));
            Assert.Equal(SKColors.Red, result.Image.GetPixel(0, 0));
            Assert.Equal(SKColors.Blue, result.Image.GetPixel(width - 1, height - 1));
        }
    }

    private static async Task VerifyRegionCaptureToolbarClickAsync()
    {
        FakePlatformOverlayWindow fakeOverlay = new(
            new PlatformRectangle(0, 0, 3200, 1080),
            renderScaling: 1.0,
            transparent: false,
            [
                new OverlayOutputInfo("DP-1", new PlatformRectangle(0, 0, 1920, 1080), 1.0, true),
                new OverlayOutputInfo("HDMI-A-1", new PlatformRectangle(1920, 0, 1280, 1080), 1.0, false)
            ]);

        SKBitmap screenshot = new(3200, 1080, SKColorType.Bgra8888, SKAlphaType.Premul);
        screenshot.Erase(new SKColor(20, 90, 180, 255));

        AvaloniaRegionCaptureRequest request = new()
        {
            Screenshot = screenshot,
            ScreenshotIsOpaque = true,
            ScreenBounds = new DrawingRectangle(0, 0, 3200, 1080),
            EnableAnnotations = true,
            RegionCaptureOptions = new RegionCaptureOptions
            {
                QuickCapture = true,
                DetectWindows = false,
                ShowInfo = false,
                ShowMagnifier = false
            },
            ImageEditorOptions = new ImageEditorOptions()
        };

        RegionCaptureWindow window = new(request, allowPlatformOverlay: true, customOverlay: fakeOverlay);
        Task<AvaloniaRegionCaptureResult?> captureTask = window.CaptureAsync();
        await PumpUiAsync(DispatcherPriority.Background);

        uint time = 10;
        void Emit(OverlayPointerEventKind kind, double x, double y, OverlayInputModifiers modifiers) =>
            fakeOverlay.EmitPointer(new OverlayPointerEvent(kind, x, y, time += 1000, modifiers));

        // The first pointer move places the toolbar on the pointer's monitor, so find the button after it.
        Emit(OverlayPointerEventKind.Move, 600, 700, OverlayInputModifiers.None);
        await PumpUiAsync(DispatcherPriority.Background);

        Button arrow = window.GetVisualDescendants().OfType<Button>()
            .Single(button => button.Tag is ToolbarCustomizationItemViewModel { Id: "Arrow" });
        int clicks = 0;
        // The toolbar's own handler marks the click as handled.
        arrow.AddHandler(Button.ClickEvent, (_, _) => clicks++, handledEventsToo: true);
        Point center = arrow.TranslatePoint(new Point(arrow.Bounds.Width / 2, arrow.Bounds.Height / 2), window)!.Value;

        // A drag that starts on a button and leaves it must neither click it nor select a region.
        Emit(OverlayPointerEventKind.Move, center.X, center.Y, OverlayInputModifiers.None);
        Emit(OverlayPointerEventKind.LeftDown, center.X, center.Y, OverlayInputModifiers.LeftMouseButton);
        Emit(OverlayPointerEventKind.Move, 600, 700, OverlayInputModifiers.LeftMouseButton);
        Emit(OverlayPointerEventKind.LeftUp, 600, 700, OverlayInputModifiers.None);
        await PumpUiAsync(DispatcherPriority.Background);
        Assert.Equal(0, clicks);
        Assert.False(captureTask.IsCompleted, "Dragging off a toolbar button selected a region.");

        Emit(OverlayPointerEventKind.Move, center.X, center.Y, OverlayInputModifiers.None);
        Emit(OverlayPointerEventKind.LeftDown, center.X, center.Y, OverlayInputModifiers.LeftMouseButton);
        Emit(OverlayPointerEventKind.LeftUp, center.X, center.Y, OverlayInputModifiers.None);
        await PumpUiAsync(DispatcherPriority.Background);
        Assert.Equal(1, clicks);

        // With the arrow tool selected, a drag on the screen draws an arrow and leaves the capture open.
        Emit(OverlayPointerEventKind.Move, 300, 500, OverlayInputModifiers.None);
        Emit(OverlayPointerEventKind.LeftDown, 300, 500, OverlayInputModifiers.LeftMouseButton);
        Emit(OverlayPointerEventKind.Move, 700, 800, OverlayInputModifiers.LeftMouseButton);
        Emit(OverlayPointerEventKind.LeftUp, 700, 800, OverlayInputModifiers.None);
        await PumpUiAsync(DispatcherPriority.Background);
        Assert.False(captureTask.IsCompleted, "Dragging with the arrow tool selected a region.");

        Point CenterOf(Control control) =>
            control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;

        async Task ClickAsync(Control control, bool right = false)
        {
            Point at = CenterOf(control);
            Emit(OverlayPointerEventKind.Move, at.X, at.Y, OverlayInputModifiers.None);
            Emit(right ? OverlayPointerEventKind.RightDown : OverlayPointerEventKind.LeftDown, at.X, at.Y,
                right ? OverlayInputModifiers.RightMouseButton : OverlayInputModifiers.LeftMouseButton);
            Emit(right ? OverlayPointerEventKind.RightUp : OverlayPointerEventKind.LeftUp, at.X, at.Y, OverlayInputModifiers.None);
            await PumpUiAsync(DispatcherPriority.Background);
        }

        AnnotationToolbar toolbar = window.GetVisualDescendants().OfType<AnnotationToolbar>().Single();

        // Toggle button.
        Button shadow = toolbar.FindControl<Button>("ShadowToggleButton")!;
        bool shadowActive = shadow.Classes.Contains("active");
        await ClickAsync(shadow);
        Assert.NotEqual(shadowActive, shadow.Classes.Contains("active"));

        // Dropdown that opens a popup, then a choice inside the popup.
        ArrowStylePickerDropdown picker = toolbar.FindControl<ArrowStylePickerDropdown>("ArrowStylePicker")!;
        Popup pickerPopup = picker.FindControl<Popup>("ArrowStylePopup")!;
        await ClickAsync(picker.GetVisualDescendants().OfType<Button>().First());
        Assert.True(pickerPopup.IsOpen, "The dropdown did not open.");
        ArrowStyle previous = picker.SelectedArrowStyle;
        Button choice = ((Visual)pickerPopup.Child!).GetVisualDescendants().OfType<Button>()
            .First(button => button.CommandParameter is ArrowStyle style && style != previous);
        Assert.True(pickerPopup.IsUsingOverlayLayer, "The dropdown opened as a separate window.");
        await ClickAsync(choice);
        Assert.Equal((ArrowStyle)choice.CommandParameter!, picker.SelectedArrowStyle);
        Assert.False(pickerPopup.IsOpen, "The dropdown did not close after a choice.");

        // Right-click popup with a slider, closed by a click outside it.
        Popup shadowPopup = toolbar.FindControl<Popup>("ShadowOptionsPopup")!;
        await ClickAsync(shadow, right: true);
        Assert.True(shadowPopup.IsOpen, "The shadow options did not open.");
        Slider slider = ((Visual)shadowPopup.Child!).GetVisualDescendants().OfType<Slider>().First();
        Thumb thumb = slider.GetVisualDescendants().OfType<Thumb>().Single();
        double value = slider.Value;
        Point grip = CenterOf(thumb);
        Emit(OverlayPointerEventKind.Move, grip.X, grip.Y, OverlayInputModifiers.None);
        Emit(OverlayPointerEventKind.LeftDown, grip.X, grip.Y, OverlayInputModifiers.LeftMouseButton);
        Emit(OverlayPointerEventKind.Move, grip.X + 40, grip.Y, OverlayInputModifiers.LeftMouseButton);
        Emit(OverlayPointerEventKind.LeftUp, grip.X + 40, grip.Y, OverlayInputModifiers.None);
        await PumpUiAsync(DispatcherPriority.Background);
        Assert.NotEqual(value, slider.Value);
        Emit(OverlayPointerEventKind.Move, 600, 700, OverlayInputModifiers.None);
        Emit(OverlayPointerEventKind.LeftDown, 600, 700, OverlayInputModifiers.LeftMouseButton);
        Emit(OverlayPointerEventKind.LeftUp, 600, 700, OverlayInputModifiers.None);
        await PumpUiAsync(DispatcherPriority.Background);
        Assert.False(shadowPopup.IsOpen, "A click outside did not close the shadow options.");
        Assert.False(captureTask.IsCompleted);

        fakeOverlay.EmitClosedByCompositor();
        await captureTask.WaitAsync(Timeout);
    }

    private static async Task VerifyRegionCaptureKeyboardAsync(double scaling)
    {
        Assert.False(PlatformServices.IsInitialized, "Fixture must not warp the desktop pointer.");
        FakePlatformOverlayWindow overlay = new(
            new PlatformRectangle(0, 0, (int)(800 / scaling), (int)(600 / scaling)), scaling, false,
            [new OverlayOutputInfo("fixture", new PlatformRectangle(0, 0, 800, 600), scaling, true)]);
        SKBitmap screenshot = new(800, 600, SKColorType.Bgra8888, SKAlphaType.Premul);
        screenshot.Erase(SKColors.DarkBlue);
        screenshot.SetPixel(101, 110, SKColors.Yellow);
        RegionCaptureWindow window = new(new AvaloniaRegionCaptureRequest
        {
            Screenshot = screenshot,
            ScreenshotIsOpaque = true,
            ScreenBounds = new DrawingRectangle(0, 0, 800, 600),
            EnableAnnotations = false,
            RegionCaptureOptions = new RegionCaptureOptions
            {
                QuickCapture = true, DetectWindows = false, ShowInfo = false, ShowMagnifier = false
            },
            ImageEditorOptions = new ImageEditorOptions()
        }, allowPlatformOverlay: true, customOverlay: overlay);
        Task<AvaloniaRegionCaptureResult?> capture = window.CaptureAsync();
        await Task.Delay(Math.Max(0, RegionCaptureOptions.InputDelay) + 50);
        await PumpUiAsync(DispatcherPriority.Loaded);
        void Move(OverlayPointerEventKind kind, int x, int y, OverlayInputModifiers modifiers) =>
            overlay.EmitPointer(new OverlayPointerEvent(kind, x / scaling, y / scaling, 10, modifiers));
        async Task Arrow(uint scan, uint symbol, OverlayInputModifiers modifiers = OverlayInputModifiers.None)
        {
            overlay.EmitKey(new OverlayKeyEvent(true, scan, symbol, null, 20, modifiers));
            overlay.EmitKey(new OverlayKeyEvent(false, scan, symbol, null, 21, modifiers));
            await PumpUiAsync(DispatcherPriority.Render);
        }
        Move(OverlayPointerEventKind.Move, 100, 100, OverlayInputModifiers.None);
        await PumpUiAsync(DispatcherPriority.Render);
        await Arrow(106, 0xff53); // Right: one screenshot pixel, including at 125%.
        await Arrow(108, 0xff54, OverlayInputModifiers.Shift); // Shift+Down: ten pixels.
        Move(OverlayPointerEventKind.LeftDown, 100, 100, OverlayInputModifiers.LeftMouseButton);
        Move(OverlayPointerEventKind.Move, 200, 200, OverlayInputModifiers.LeftMouseButton);
        await PumpUiAsync(DispatcherPriority.Render);
        await Arrow(106, 0xff53);
        await Arrow(103, 0xff52);
        // Release at the unchanged physical pointer: retain keyboard adjustment at both endpoints.
        Move(OverlayPointerEventKind.LeftUp, 200, 200, OverlayInputModifiers.None);
        AvaloniaRegionCaptureResult result = Assert.IsType<AvaloniaRegionCaptureResult>(await capture.WaitAsync(Timeout));
        using (result.Image)
        {
            Assert.Equal(new DrawingRectangle(101, 110, 102, 100), result.ScreenRectangle);
            Assert.Equal(SKColors.Yellow, result.Image.GetPixel(0, 0));
        }
        Assert.True(overlay.Disposed);
    }

    private static async Task VerifyRegionCaptureEscapeCancelsAsync()
    {
        FakePlatformOverlayWindow fakeOverlay = new(
            new PlatformRectangle(0, 0, 1280, 720),
            renderScaling: 1.0,
            transparent: false,
            [new OverlayOutputInfo("eDP-1", new PlatformRectangle(0, 0, 1280, 720), 1.0, true)]);

        SKBitmap screenshot = new(1280, 720, SKColorType.Bgra8888, SKAlphaType.Premul);
        screenshot.Erase(new SKColor(40, 50, 60, 255));

        AvaloniaRegionCaptureRequest request = new()
        {
            Screenshot = screenshot,
            ScreenshotIsOpaque = true,
            ScreenBounds = new DrawingRectangle(0, 0, 1280, 720),
            EnableAnnotations = false,
            RegionCaptureOptions = new RegionCaptureOptions
            {
                QuickCapture = true,
                DetectWindows = false,
                ShowInfo = false,
                ShowMagnifier = false
            },
            ImageEditorOptions = new ImageEditorOptions()
        };

        RegionCaptureWindow window = new(request, allowPlatformOverlay: true, customOverlay: fakeOverlay);
        Task<AvaloniaRegionCaptureResult?> captureTask = window.CaptureAsync();
        await PumpUiAsync(DispatcherPriority.Loaded);

        fakeOverlay.EmitKey(new OverlayKeyEvent(true, 1, 0xff1b, null, 20, OverlayInputModifiers.None));
        fakeOverlay.EmitKey(new OverlayKeyEvent(false, 1, 0xff1b, null, 21, OverlayInputModifiers.None));

        AvaloniaRegionCaptureResult? result = await captureTask.WaitAsync(Timeout);
        Assert.Null(result);
        Assert.True(fakeOverlay.Disposed);
    }

    private static async Task VerifyTransparentOverlayDragAndClearAsync()
    {
        FakePlatformOverlayWindow fakeOverlay = new(
            new PlatformRectangle(0, 0, 640, 480),
            renderScaling: 1.0,
            transparent: true,
            [new OverlayOutputInfo("DP-1", new PlatformRectangle(0, 0, 640, 480), 1.0, true)]);

        RegionCaptureTransparentWindow window = new(
            new DrawingRectangle(0, 0, 640, 480),
            lockCursorToWindow: false,
            customOverlay: fakeOverlay,
            allowPlatformOverlay: true);

        Task<DrawingRectangle?> selectTask = window.SelectAsync();

        Assert.True(fakeOverlay.Shown);
        Assert.NotNull(fakeOverlay.LastFrame);
        Assert.False(HasOpaquePixel(fakeOverlay.LastFrame!), "Initial transparent overlay must leave all pixels transparent (alpha == 0).");

        fakeOverlay.EmitPointer(new OverlayPointerEvent(OverlayPointerEventKind.LeftDown, 50, 5, 1, OverlayInputModifiers.LeftMouseButton));
        fakeOverlay.EmitPointer(new OverlayPointerEvent(OverlayPointerEventKind.Move, 250, 105, 2, OverlayInputModifiers.LeftMouseButton));
        await PumpUiAsync(DispatcherPriority.Render);

        Assert.NotNull(fakeOverlay.LastFrame);
        Assert.True(HasOpaquePixel(fakeOverlay.LastFrame!), "Selection drag should draw visible dashed outline on transparent overlay.");

        fakeOverlay.EmitPointer(new OverlayPointerEvent(OverlayPointerEventKind.LeftUp, 250, 105, 3, OverlayInputModifiers.None));
        DrawingRectangle? selection = await selectTask.WaitAsync(Timeout);

        Assert.Equal(new DrawingRectangle(50, 5, 201, 101), selection);
        Assert.NotNull(fakeOverlay.LastFrame);
        Assert.False(HasOpaquePixel(fakeOverlay.LastFrame!), "Final frame before close must clear the selection outline.");
        Assert.True(fakeOverlay.Disposed);
    }

    private static async Task VerifyLiveHyprlandRegionCaptureOverlayAsync()
    {
        IPlatformOverlayWindow? liveOverlay = TryCreateRealWaylandOverlay(
            new OverlayWindowOptions(PlatformRectangle.Empty, 1, 1, false, "sharex-region-capture"));
        Assert.NotNull(liveOverlay);

        PlatformRectangle logical = liveOverlay.LogicalBounds;
        int pxW = Math.Max(1, (int)Math.Round(logical.Width * liveOverlay.Outputs[0].ScaleFactor));
        int pxH = Math.Max(1, (int)Math.Round(logical.Height * liveOverlay.Outputs[0].ScaleFactor));
        liveOverlay.Dispose();

        liveOverlay = TryCreateRealWaylandOverlay(
            new OverlayWindowOptions(logical, pxW, pxH, false, "sharex-region-capture"));
        Assert.NotNull(liveOverlay);

        SKBitmap screenshot = new(pxW, pxH, SKColorType.Bgra8888, SKAlphaType.Premul);
        screenshot.Erase(new SKColor(28, 36, 48, 255));

        AvaloniaRegionCaptureRequest request = new()
        {
            Screenshot = screenshot,
            ScreenshotIsOpaque = true,
            ScreenBounds = new DrawingRectangle(logical.X, logical.Y, logical.Width, logical.Height),
            EnableAnnotations = false,
            RegionCaptureOptions = new RegionCaptureOptions
            {
                QuickCapture = true,
                DetectWindows = false,
                ShowInfo = false,
                ShowMagnifier = false
            },
            ImageEditorOptions = new ImageEditorOptions()
        };

        RegionCaptureWindow window = new(request, allowPlatformOverlay: true, customOverlay: liveOverlay);
        Stopwatch sw = Stopwatch.StartNew();
        Task<AvaloniaRegionCaptureResult?> captureTask = window.CaptureAsync();
        await PumpUiAsync(DispatcherPriority.Render);
        sw.Stop();

        Thread.Sleep(120);
        Assert.True(IsLayerMapped("sharex-region-capture", expectedLevel: 3),
            $"Expected 'sharex-region-capture' on Hyprland overlay layer 3 (startup {sw.ElapsedMilliseconds} ms).");

        window.Close();
        AvaloniaRegionCaptureResult? result = await captureTask.WaitAsync(Timeout);
        Assert.Null(result);

        Thread.Sleep(100);
        Assert.False(IsLayerMapped("sharex-region-capture", expectedLevel: 3),
            "'sharex-region-capture' remained mapped after RegionCaptureWindow closed.");
    }

    private static async Task VerifyLiveHyprlandNativeAvaloniaLayerShellAsync()
    {
        using Process proc = Process.Start(new ProcessStartInfo("hyprctl", "monitors -j")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true
        }) ?? throw new InvalidOperationException("Failed to start hyprctl.");
        string json = proc.StandardOutput.ReadToEnd();
        proc.WaitForExit();
        Assert.Equal(0, proc.ExitCode);

        using JsonDocument doc = JsonDocument.Parse(json);
        JsonElement monitor = doc.RootElement.EnumerateArray().FirstOrDefault(m =>
            m.TryGetProperty("focused", out JsonElement focused) && focused.GetBoolean());
        if (monitor.ValueKind == JsonValueKind.Undefined)
        {
            monitor = doc.RootElement.EnumerateArray().First();
        }

        int x = (int)Math.Round(monitor.GetProperty("x").GetDouble());
        int y = (int)Math.Round(monitor.GetProperty("y").GetDouble());
        int width = monitor.GetProperty("width").GetInt32();
        int height = monitor.GetProperty("height").GetInt32();
        double scale = monitor.TryGetProperty("scale", out JsonElement scaleProp) && scaleProp.GetDouble() > 0
            ? scaleProp.GetDouble()
            : 1;
        int logicalWidth = Math.Max(1, (int)Math.Round(width / scale));
        int logicalHeight = Math.Max(1, (int)Math.Round(height / scale));

        SKBitmap screenshot = new(Math.Max(1, width), Math.Max(1, height), SKColorType.Bgra8888, SKAlphaType.Premul);
        screenshot.Erase(new SKColor(28, 36, 48, 255));

        AvaloniaRegionCaptureRequest request = new()
        {
            Screenshot = screenshot,
            ScreenshotIsOpaque = true,
            ScreenBounds = new DrawingRectangle(x, y, logicalWidth, logicalHeight),
            EnableAnnotations = false,
            RegionCaptureOptions = new RegionCaptureOptions
            {
                QuickCapture = true,
                DetectWindows = false,
                ShowInfo = false,
                ShowMagnifier = false,
                ActiveMonitorMode = true
            },
            ImageEditorOptions = new ImageEditorOptions()
        };

        RegionCaptureWindow window = new(request, allowPlatformOverlay: true, customOverlay: null);
        Assert.True(WaylandProperties.IsWaylandBackend(window));
        Assert.True(WaylandProperties.IsLayerShellSupported(window));
        Assert.Equal(WaylandLayer.Overlay, WaylandProperties.GetLayer(window));

        Task<AvaloniaRegionCaptureResult?> captureTask = window.CaptureAsync();
        await PumpUiAsync(DispatcherPriority.Render);
        await Task.Delay(200);

        Assert.False(captureTask.IsFaulted, captureTask.Exception?.ToString());
        Assert.True(IsLayerMapped("sharex-region-capture", expectedLevel: 3),
            "Expected native Avalonia.Wayland layer-shell 'sharex-region-capture' on Hyprland overlay layer 3.");

        window.Close();
        AvaloniaRegionCaptureResult? result = await captureTask.WaitAsync(Timeout);
        Assert.Null(result);

        await Task.Delay(120);
        Assert.False(IsLayerMapped("sharex-region-capture", expectedLevel: 3),
            "Native layer-shell 'sharex-region-capture' remained mapped after RegionCaptureWindow closed.");

        RegionCaptureTransparentWindow transparentWindow = new(
            new DrawingRectangle(x, y, logicalWidth, logicalHeight),
            lockCursorToWindow: false,
            customOverlay: null,
            allowPlatformOverlay: true);
        Assert.True(WaylandProperties.IsWaylandBackend(transparentWindow));
        Assert.True(WaylandProperties.IsLayerShellSupported(transparentWindow));
        Assert.Equal(WaylandLayer.Overlay, WaylandProperties.GetLayer(transparentWindow));

        Task<DrawingRectangle?> selectTask = transparentWindow.SelectAsync();
        await PumpUiAsync(DispatcherPriority.Render);
        await Task.Delay(200);

        Assert.False(selectTask.IsFaulted, selectTask.Exception?.ToString());
        Assert.True(IsLayerMapped("sharex-region-capture", expectedLevel: 3),
            "Expected native Avalonia.Wayland layer-shell 'sharex-region-capture' on Hyprland overlay layer 3 for RegionCaptureTransparentWindow.");

        transparentWindow.Close();
        DrawingRectangle? rect = await selectTask.WaitAsync(Timeout);
        Assert.Null(rect);

        await Task.Delay(120);
        Assert.False(IsLayerMapped("sharex-region-capture", expectedLevel: 3),
            "Native layer-shell 'sharex-region-capture' remained mapped after RegionCaptureTransparentWindow closed.");
    }

    private static IPlatformOverlayWindow? TryCreateRealWaylandOverlay(OverlayWindowOptions options)
    {
        string baseDir = AppContext.BaseDirectory;
        string? linuxAsmPath = new[]
        {
            Path.Combine(baseDir, "ShareX.Platform.Linux.dll"),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "ShareX.Platform.Linux", "bin", "Release", "linux-x64", "ShareX.Platform.Linux.dll")),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "ShareX.Platform.Linux", "bin", "Debug", "linux-x64", "ShareX.Platform.Linux.dll")),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "ShareX.Platform.Linux", "bin", "Release", "linux-x64", "ShareX.Platform.Linux.dll")),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "ShareX.Platform.Linux", "bin", "Release", "net11.0", "ShareX.Platform.Linux.dll"))
        }.FirstOrDefault(File.Exists);

        if (linuxAsmPath == null)
        {
            return null;
        }

        Assembly linuxAsm = AssemblyLoadContext.Default.LoadFromAssemblyPath(linuxAsmPath);
        Type? type = linuxAsm.GetType("ShareX.Platform.Linux.Wayland.WaylandLayerOverlayWindow");
        MethodInfo? tryCreate = type?.GetMethod("TryCreate", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        return (IPlatformOverlayWindow?)tryCreate?.Invoke(null, [options]);
    }

    private static bool IsLayerMapped(string ns, int expectedLevel)
    {
        using Process proc = Process.Start(new ProcessStartInfo("hyprctl", "layers -j")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true
        }) ?? throw new InvalidOperationException("Failed to start hyprctl.");
        string json = proc.StandardOutput.ReadToEnd();
        proc.WaitForExit();
        if (proc.ExitCode != 0)
        {
            return false;
        }

        using JsonDocument doc = JsonDocument.Parse(json);
        foreach (JsonProperty monitor in doc.RootElement.EnumerateObject())
        {
            if (!monitor.Value.TryGetProperty("levels", out JsonElement levels))
            {
                continue;
            }

            if (!levels.TryGetProperty(expectedLevel.ToString(), out JsonElement levelArr) ||
                levelArr.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (JsonElement surface in levelArr.EnumerateArray())
            {
                if (surface.TryGetProperty("namespace", out JsonElement nsProp) &&
                    nsProp.GetString() == ns)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool HasUiSession()
    {
        if (OperatingSystem.IsLinux())
        {
            return !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")) ||
                !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"));
        }

        return true;
    }

    private static async Task PumpUiAsync(DispatcherPriority priority)
    {
        await Dispatcher.UIThread.InvokeAsync(() => { }, priority);
    }

    private static bool HasNonZeroRgbPixel(byte[] bgraPixels)
    {
        for (int i = 0; i + 3 < bgraPixels.Length; i += 4)
        {
            if (bgraPixels[i] > 10 || bgraPixels[i + 1] > 10 || bgraPixels[i + 2] > 10)
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasOpaquePixel(byte[] bgraPixels)
    {
        for (int i = 3; i < bgraPixels.Length; i += 4)
        {
            if (bgraPixels[i] > 0)
            {
                return true;
            }
        }

        return false;
    }

    [Fact]
    public void PendingMoveQueue_PreservesIntermediatePointsAndCoalescesDrainPosts()
    {
        PlatformOverlayWindowHost.PendingMoveQueue queue = new();
        OverlayPointerEvent p1 = new(OverlayPointerEventKind.Move, 10, 10, 1, OverlayInputModifiers.LeftMouseButton);
        OverlayPointerEvent p2 = new(OverlayPointerEventKind.Move, 20, 25, 2, OverlayInputModifiers.LeftMouseButton);
        OverlayPointerEvent p3 = new(OverlayPointerEventKind.Move, 35, 40, 3, OverlayInputModifiers.LeftMouseButton);

        Assert.True(queue.Enqueue(p1, out int gen1));
        Assert.False(queue.Enqueue(p2, out _));
        Assert.False(queue.Enqueue(p3, out _));

        OverlayPointerEvent[]? drained = queue.Drain(gen1);
        Assert.NotNull(drained);
        Assert.Equal([p1, p2, p3], drained);
        Assert.Null(queue.Drain(gen1));

        // TakeAll advances the generation so an earlier queued drain cannot steal subsequent moves.
        Assert.True(queue.Enqueue(p1, out int staleGen));
        Assert.Equal([p1], queue.TakeAll()!);
        Assert.True(queue.Enqueue(p2, out int freshGen));
        Assert.Null(queue.Drain(staleGen));
        Assert.Equal([p2], queue.Drain(freshGen)!);
    }

    [Fact]
    public void PendingMoveQueue_DropsOldestMovesWhenCapacityExceeded()
    {
        PlatformOverlayWindowHost.PendingMoveQueue queue = new();
        int total = PlatformOverlayWindowHost.PendingMoveQueue.MaxCount + 5;
        int generation = 0;
        for (int i = 0; i < total; i++)
        {
            if (queue.Enqueue(new OverlayPointerEvent(OverlayPointerEventKind.Move, i, i, (uint)i, OverlayInputModifiers.LeftMouseButton), out int gen))
            {
                generation = gen;
            }
        }

        OverlayPointerEvent[]? drained = queue.Drain(generation);
        Assert.NotNull(drained);
        Assert.Equal(PlatformOverlayWindowHost.PendingMoveQueue.MaxCount, drained.Length);
        Assert.Equal(5, drained[0].LogicalX);
        Assert.Equal(total - 1, drained[^1].LogicalX);
    }

    private sealed class FakePlatformOverlayWindow : IPlatformOverlayWindow
    {
        public FakePlatformOverlayWindow(
            PlatformRectangle logicalBounds,
            double renderScaling,
            bool transparent,
            IReadOnlyList<OverlayOutputInfo> outputs)
        {
            LogicalBounds = logicalBounds;
            RenderScaling = renderScaling;
            IsTransparent = transparent;
            Outputs = outputs;
        }

        public PlatformRectangle LogicalBounds { get; }
        public IReadOnlyList<OverlayOutputInfo> Outputs { get; }
        public double RenderScaling { get; }
        public bool IsTransparent { get; }

        public bool Shown { get; private set; }
        public bool Disposed { get; private set; }
        public int PresentCount { get; private set; }
        public byte[]? LastFrame { get; private set; }
        public OverlayCursor LastCursor { get; private set; } = OverlayCursor.Default;

        public event Action<OverlayPointerEvent>? PointerEvent;
        public event Action<OverlayWheelEvent>? WheelEvent;
        public event Action<OverlayKeyEvent>? KeyEvent;
        public event Action<int, int>? KeyRepeatInfoChanged;
        public event Action? Activated;
        public event Action? Deactivated;
        public event Action? ClosedByCompositor;

        public void Show()
        {
            Shown = true;
            Activated?.Invoke();
        }

        public void Hide()
        {
            Shown = false;
            Deactivated?.Invoke();
        }

        public void PresentFrame(IntPtr bgraPremulPixels, int width, int height, int stride)
        {
            PresentCount++;
            int byteLength = checked(height * stride);
            if (LastFrame == null || LastFrame.Length != byteLength)
            {
                LastFrame = new byte[byteLength];
            }

            Marshal.Copy(bgraPremulPixels, LastFrame, 0, byteLength);
        }

        public void SetCursor(OverlayCursor cursor)
        {
            LastCursor = cursor;
        }

        public void EmitPointer(OverlayPointerEvent ev) => PointerEvent?.Invoke(ev);

        public void EmitKey(OverlayKeyEvent ev) => KeyEvent?.Invoke(ev);

        public void EmitWheel(OverlayWheelEvent ev) => WheelEvent?.Invoke(ev);

        public void EmitClosedByCompositor() => ClosedByCompositor?.Invoke();

        public void EmitKeyRepeatInfo(int rate, int delay) => KeyRepeatInfoChanged?.Invoke(rate, delay);

        public void Dispose()
        {
            Disposed = true;
            Shown = false;
        }
    }
}
