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

using Avalonia.Platform;
using ShareX.Platform;
using System.Reflection;
using Xunit;

namespace ShareX.Tools.Tests;

[Collection("Inspector native window")]
public sealed class VideoViewTests
{
    [Fact]
    public void WaylandSessionExcludesNativeVideoPlaybackSupport()
    {
        PlatformInfo info = new(OperatingSystemKind.Linux, DisplayServer.Wayland, DesktopEnvironment.Unknown, "Unknown", false);
        PlatformServices.Initialize(new VideoPlatform(info, new SupportedVideoPlaybackService()));
        try
        {
            Assert.False(VideoView.IsSupported);
            Assert.Contains("Wayland", VideoView.Support.Reason, StringComparison.OrdinalIgnoreCase);

            using VideoTrimmerViewModel viewModel = new("ffmpeg", new VideoView());
            Assert.False(viewModel.UsesNativePlayback);
        }
        finally
        {
            PlatformServices.Shutdown();
        }
    }

    [Theory]
    [InlineData(0, "XID")]
    [InlineData(42, "WAYLAND")]
    public async Task CreateNativeControlCoreFaultsInsteadOfHangingForInvalidOrWaylandParent(long handle, string descriptor)
    {
        PlatformInfo info = new(OperatingSystemKind.Linux, DisplayServer.X11, DesktopEnvironment.Unknown, "Unknown", false);
        PlatformServices.Initialize(new VideoPlatform(info, new SupportedVideoPlaybackService()));
        try
        {
            Assert.True(VideoView.IsSupported);

            using VideoView view = new();
            MethodInfo method = typeof(VideoView).GetMethod("CreateNativeControlCore", BindingFlags.Instance | BindingFlags.NonPublic)!;
            IPlatformHandle parent = new PlatformHandle(new IntPtr(handle), descriptor);
            try
            {
                method.Invoke(view, [parent]);
            }
            catch (TargetInvocationException)
            {
                // NativeControlHost.CreateNativeControlCore may fail without a visual host;
                // the important contract is that LoadAsync faults rather than hanging.
            }

            await Assert.ThrowsAsync<PlatformNotSupportedException>(() => view.LoadAsync("video.mp4").WaitAsync(TimeSpan.FromSeconds(2)));
        }
        finally
        {
            PlatformServices.Shutdown();
        }
    }

    private sealed class SupportedVideoPlaybackService : IVideoPlaybackService
    {
        public FeatureSupport Support => FeatureSupport.Supported;

        public IVideoPlayback CreatePlayback(long parentWindowHandle) => throw new NotImplementedException();

        public Task<IReadOnlyList<VideoThumbnail>> CreateThumbnailsAsync(string path, double duration, int count,
            CancellationToken cancellationToken = default) => throw new NotImplementedException();
    }

    private sealed class VideoPlatform(PlatformInfo info, IVideoPlaybackService videoPlayback) : IPlatformServices
    {
        public IShellService Shell => throw new NotImplementedException();
        public IWindowManagementService WindowManagement => throw new NotImplementedException();
        public PlatformInfo Info => info;
        public IPathService Paths => throw new NotImplementedException();
        public IStartupService Startup => throw new NotImplementedException();
        public IClipboardService Clipboard => throw new NotImplementedException();
        public IScreenCaptureService ScreenCapture => throw new NotImplementedException();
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
        public IVideoPlaybackService VideoPlayback => videoPlayback;
        public void Dispose() { }
    }
}
