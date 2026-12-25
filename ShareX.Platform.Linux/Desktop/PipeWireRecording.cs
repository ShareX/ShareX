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

using ShareX.Platform.Diagnostics;
using ShareX.Platform.Linux.DBus;
using ShareX.Platform.Linux.Native;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ShareX.Platform.Linux.Desktop;

/// <summary>
/// Records through the ScreenCast portal (GNOME, KDE Plasma and other Wayland desktops): the desktop shares a monitor as a
/// PipeWire stream, GStreamer's pipewiresrc turns it into raw frames, and ShareX crops the region and hands the frames to FFmpeg
/// as YUV4MPEG through a named pipe. Everything starts in <see cref="Start"/>, so building FFmpeg's arguments (the FFmpeg
/// options window shows them) never asks the desktop to share the screen.
/// </summary>
internal sealed partial class PipeWireRecordingSource : IScreenRecordingSource
{
    private readonly ICommandRunner runner;
    private readonly ScreenRecordingRequest request;
    private PortalScreenCast? screenCast;
    private Process? gstreamer;
    private Thread? copier;
    private volatile bool disposed;

    public PipeWireRecordingSource(ICommandRunner runner, ScreenRecordingRequest request, string pipePath)
    {
        this.runner = runner;
        this.request = request;
        PipePath = pipePath;
    }

    public string PipePath { get; }

    public void Start()
    {
        screenCast = Task.Run(() => PortalScreenCast.StartAsync(request.DrawCursor, CancellationToken.None)).GetAwaiter().GetResult();
        PlatformSize frame = ProbeFrameSize(screenCast.Stream.NodeId) ?? throw new InvalidOperationException("The shared screen sent no video frames.");

        if (!TryGetCrop(request, screenCast.Stream, frame, out PlatformRectangle crop))
        {
            if (screenCast.UsedRestoreToken)
            {
                PortalScreenCast.ClearRestoreToken();
                Task.Run(() => screenCast.DisposeAsync().AsTask()).GetAwaiter().GetResult();
                screenCast = Task.Run(() => PortalScreenCast.StartAsync(request.DrawCursor, useRestoreToken: false, CancellationToken.None)).GetAwaiter().GetResult();
                frame = ProbeFrameSize(screenCast.Stream.NodeId) ?? throw new InvalidOperationException("The shared screen sent no video frames.");
            }

            if (!TryGetCrop(request, screenCast.Stream, frame, out crop))
            {
                throw new InvalidOperationException("The selected recording region does not overlap the shared monitor.");
            }
        }

        uint node = screenCast.Stream.NodeId;

        if (File.Exists(PipePath))
        {
            File.Delete(PipePath);
        }

        if (LibC.MakeFifo(PipePath, Convert.ToUInt32("600", 8)) != 0)
        {
            throw new Win32Exception(System.Runtime.InteropServices.Marshal.GetLastPInvokeError(), "Cannot create the recording pipe.");
        }

        ProcessStartInfo startInfo = new ProcessStartInfo("gst-launch-1.0")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        bool fullFrame = IsFullFrame(frame, crop);
        bool useVideoCrop = !fullFrame && HasVideoCrop();
        bool streamIsBgrx = !fullFrame && !useVideoCrop;

        foreach (string argument in CreatePipelineArguments(node, frame, crop, request.FrameRate, useVideoCrop))
        {
            startInfo.ArgumentList.Add(argument);
        }

        gstreamer = Process.Start(startInfo) ?? throw new InvalidOperationException("GStreamer could not be started.");
        gstreamer.ErrorDataReceived += (_, _) => { };
        gstreamer.BeginErrorReadLine();

        Stream frames = gstreamer.StandardOutput.BaseStream;
        int fps = Math.Max(1, request.FrameRate);
        PlatformSize i420FrameSize = useVideoCrop ? new PlatformSize(crop.Width, crop.Height) : frame;
        PlatformRectangle i420Crop = useVideoCrop ? new PlatformRectangle(0, 0, crop.Width, crop.Height) : crop;
        copier = new Thread(() => CopyFrames(frames, frame, crop, fps, streamIsBgrx, i420FrameSize, i420Crop))
        {
            IsBackground = true,
            Name = "ShareX PipeWire frames"
        };
        copier.Start();
    }

    private static bool IsFullFrame(PlatformSize frame, PlatformRectangle crop) =>
        crop.X == 0 && crop.Y == 0 && crop.Width == frame.Width && crop.Height == frame.Height;

    private bool HasVideoCrop()
    {
        try
        {
            return runner.Exists("gst-inspect-1.0") &&
                Task.Run(() => runner.RunAsync("gst-inspect-1.0", ["videocrop"], timeout: TimeSpan.FromSeconds(5))).GetAwaiter().GetResult().Success;
        }
        catch (Exception e) when (e is TimeoutException or Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>
    /// Request the capture rate at the source and drain it independently of conversion and pipe writes. A bounded queue
    /// drops stale source frames before videorate makes the stream constant-rate. A second, non-leaky queue lets conversion
    /// overlap pipe writes without dropping constant-rate frames. Serializing these stages can cause escalating duplication.
    /// </summary>
    internal static IReadOnlyList<string> CreatePipelineArguments(uint node, PlatformSize frame, int frameRate) =>
    [
        "-q",
        "pipewiresrc", $"path={node.ToString(CultureInfo.InvariantCulture)}", "do-timestamp=true", "keepalive-time=1000", "always-copy=true", "!",
        string.Create(CultureInfo.InvariantCulture, $"video/x-raw,max-framerate={Math.Max(1, frameRate)}/1"), "!",
        "queue", "max-size-buffers=4", "max-size-bytes=0", "max-size-time=0", "leaky=downstream", "!",
        "videorate", "!",
        "videoconvert", "!",
        string.Create(CultureInfo.InvariantCulture,
            $"video/x-raw,format=I420,width={frame.Width},height={frame.Height},framerate={Math.Max(1, frameRate)}/1"), "!",
        "queue", "max-size-buffers=4", "max-size-bytes=0", "max-size-time=0", "!",
        "fdsink", "sync=true", "fd=1"
    ];

    /// <summary>
    /// Crops sub-regions in BGRx before converting to I420 so odd crop origins stay exact and border pixels outside the
    /// selection never bleed into chroma. Uses GStreamer's videocrop when installed, otherwise outputs BGRx for in-process crop.
    /// </summary>
    internal static IReadOnlyList<string> CreatePipelineArguments(uint node, PlatformSize frame, PlatformRectangle crop, int frameRate, bool useVideoCrop)
    {
        if (IsFullFrame(frame, crop))
        {
            return CreatePipelineArguments(node, frame, frameRate);
        }

        int fps = Math.Max(1, frameRate);

        if (useVideoCrop)
        {
            int right = Math.Max(0, frame.Width - crop.Right);
            int bottom = Math.Max(0, frame.Height - crop.Bottom);
            return
            [
                "-q",
                "pipewiresrc", $"path={node.ToString(CultureInfo.InvariantCulture)}", "do-timestamp=true", "keepalive-time=1000", "always-copy=true", "!",
                string.Create(CultureInfo.InvariantCulture, $"video/x-raw,max-framerate={Math.Max(1, frameRate)}/1"), "!",
                "queue", "max-size-buffers=4", "max-size-bytes=0", "max-size-time=0", "leaky=downstream", "!",
                "videorate", "!",
                "videoconvert", "!",
                string.Create(CultureInfo.InvariantCulture,
                    $"video/x-raw,format=BGRx,width={frame.Width},height={frame.Height},framerate={fps}/1"), "!",
                "videocrop",
                string.Create(CultureInfo.InvariantCulture, $"left={crop.X}"),
                string.Create(CultureInfo.InvariantCulture, $"right={right}"),
                string.Create(CultureInfo.InvariantCulture, $"top={crop.Y}"),
                string.Create(CultureInfo.InvariantCulture, $"bottom={bottom}"), "!",
                "videoconvert", "!",
                string.Create(CultureInfo.InvariantCulture,
                    $"video/x-raw,format=I420,width={crop.Width},height={crop.Height},framerate={fps}/1"), "!",
                "queue", "max-size-buffers=4", "max-size-bytes=0", "max-size-time=0", "!",
                "fdsink", "sync=true", "fd=1"
            ];
        }

        return
        [
            "-q",
            "pipewiresrc", $"path={node.ToString(CultureInfo.InvariantCulture)}", "do-timestamp=true", "keepalive-time=1000", "always-copy=true", "!",
            string.Create(CultureInfo.InvariantCulture, $"video/x-raw,max-framerate={Math.Max(1, frameRate)}/1"), "!",
            "queue", "max-size-buffers=4", "max-size-bytes=0", "max-size-time=0", "leaky=downstream", "!",
            "videorate", "!",
            "videoconvert", "!",
            string.Create(CultureInfo.InvariantCulture,
                $"video/x-raw,format=BGRx,width={frame.Width},height={frame.Height},framerate={fps}/1"), "!",
            "queue", "max-size-buffers=4", "max-size-bytes=0", "max-size-time=0", "!",
            "fdsink", "sync=true", "fd=1"
        ];
    }

    /// <summary>
    /// The region in stream pixels, keeping exact X/Y origins (cropped in BGRx before chroma subsampling) and even width/height
    /// as I420 requires. Scales compositor logical regions to stream pixels, while leaving regions already in physical pixels
    /// (for example XWayland on a fractionally scaled desktop) unscaled so scaling is never applied twice.
    /// </summary>
    internal static PlatformRectangle GetCrop(ScreenRecordingRequest request, ScreenCastStream stream, PlatformSize frame) =>
        TryGetCrop(request, stream, frame, out PlatformRectangle crop)
            ? crop
            : throw new InvalidOperationException("The selected recording region does not overlap the shared monitor.");

    internal static bool TryGetCrop(ScreenRecordingRequest request, ScreenCastStream stream, PlatformSize frame, out PlatformRectangle result)
    {
        PlatformRectangle full = new PlatformRectangle(0, 0, frame.Width & ~1, frame.Height & ~1);

        if (request.Region.IsEmpty || stream.Position is not PlatformPoint origin || stream.Size is not PlatformSize size || size.Width <= 0 || size.Height <= 0)
        {
            result = full;
            return true;
        }

        double streamScaleX = frame.Width / (double)size.Width;
        double streamScaleY = frame.Height / (double)size.Height;
        bool physicalRegion = IsRegionInPhysicalPixels(request, origin, size, frame, streamScaleX, streamScaleY);

        int left;
        int top;
        int right;
        int bottom;

        if (physicalRegion)
        {
            int physicalOriginX = (int)Math.Round(origin.X * streamScaleX);
            int physicalOriginY = (int)Math.Round(origin.Y * streamScaleY);
            left = request.Region.X - physicalOriginX;
            top = request.Region.Y - physicalOriginY;
            right = request.Region.Right - physicalOriginX;
            bottom = request.Region.Bottom - physicalOriginY;
        }
        else
        {
            left = (int)Math.Round((request.Region.X - origin.X) * streamScaleX);
            top = (int)Math.Round((request.Region.Y - origin.Y) * streamScaleY);
            right = (int)Math.Round((request.Region.Right - origin.X) * streamScaleX);
            bottom = (int)Math.Round((request.Region.Bottom - origin.Y) * streamScaleY);
        }

        PlatformRectangle frameBounds = new PlatformRectangle(0, 0, frame.Width, frame.Height);
        PlatformRectangle crop = PlatformRectangle.FromLTRB(left, top, right, bottom).Intersect(frameBounds);
        int width = crop.Width & ~1;
        int height = crop.Height & ~1;

        if (crop.IsEmpty || width < 2 || height < 2)
        {
            result = PlatformRectangle.Empty;
            return false;
        }

        result = crop with { Width = width, Height = height };
        return true;
    }

    private static bool IsRegionInPhysicalPixels(
        ScreenRecordingRequest request,
        PlatformPoint origin,
        PlatformSize streamSize,
        PlatformSize frame,
        double streamScaleX,
        double streamScaleY)
    {
        if (Math.Abs(streamScaleX - 1) < 0.01 && Math.Abs(streamScaleY - 1) < 0.01)
        {
            return false;
        }

        if (request.Screen is ScreenInfo screen)
        {
            if (Math.Abs(screen.Bounds.Width - frame.Width) <= 2 && Math.Abs(screen.Bounds.Height - frame.Height) <= 2)
            {
                return true;
            }

            if (Math.Abs(screen.Bounds.Width - streamSize.Width) <= 2 && Math.Abs(screen.Bounds.Height - streamSize.Height) <= 2)
            {
                return false;
            }
        }

        bool fitsLogical = request.Region.X >= origin.X - 1 &&
            request.Region.Y >= origin.Y - 1 &&
            request.Region.Right <= origin.X + streamSize.Width + 1 &&
            request.Region.Bottom <= origin.Y + streamSize.Height + 1;

        int physicalOriginX = (int)Math.Round(origin.X * streamScaleX);
        int physicalOriginY = (int)Math.Round(origin.Y * streamScaleY);
        bool fitsPhysical = request.Region.X >= physicalOriginX - 1 &&
            request.Region.Y >= physicalOriginY - 1 &&
            request.Region.Right <= physicalOriginX + frame.Width + 1 &&
            request.Region.Bottom <= physicalOriginY + frame.Height + 1;

        return !fitsLogical && fitsPhysical;
    }

    private PlatformSize? ProbeFrameSize(uint node)
    {
        try
        {
            CommandResult result = Task.Run(() => runner.RunAsync("gst-launch-1.0",
                ["-v", "pipewiresrc", $"path={node.ToString(CultureInfo.InvariantCulture)}", "num-buffers=1", "!", "videoconvert", "!", "fakesink"],
                timeout: TimeSpan.FromSeconds(15))).GetAwaiter().GetResult();
            return ParseFrameSize(result.StandardOutputText + "\n" + result.StandardError);
        }
        catch (Exception e) when (e is TimeoutException or Win32Exception or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>The first negotiated "width=(int)W, height=(int)H" in gst-launch -v output.</summary>
    internal static PlatformSize? ParseFrameSize(string output)
    {
        Match match = CapsSizeRegex().Match(output);
        return match.Success
            ? new PlatformSize(int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture))
            : null;
    }

    [GeneratedRegex(@"video/x-raw[^\n]*?width=\(int\)(\d+), height=\(int\)(\d+)")]
    private static partial Regex CapsSizeRegex();

    internal readonly record struct I420Layout(int YStride, int UOffset, int VOffset, int UVStride, int FrameSize)
    {
        /// <summary>
        /// GStreamer's default raw I420 plane layout aligns Y and UV row strides to 4 bytes and Y plane height to 2 rows.
        /// https://gstreamer.freedesktop.org/documentation/additional/design/mediatype-video-raw.html#formats
        /// </summary>
        public static I420Layout ForGStreamer(PlatformSize frame)
        {
            int yStride = Align4(frame.Width);
            int yHeight = Align2(frame.Height);
            int uvStride = Align4((frame.Width + 1) / 2);
            int uvHeight = (frame.Height + 1) / 2;
            int uOffset = yStride * yHeight;
            int vOffset = uOffset + uvStride * uvHeight;
            int frameSize = vOffset + uvStride * uvHeight;
            return new I420Layout(yStride, uOffset, vOffset, uvStride, frameSize);
        }

        public static I420Layout Packed(PlatformSize frame)
        {
            int yStride = frame.Width;
            int uvStride = frame.Width / 2;
            int uvHeight = frame.Height / 2;
            int uOffset = yStride * frame.Height;
            int vOffset = uOffset + uvStride * uvHeight;
            int frameSize = vOffset + uvStride * uvHeight;
            return new I420Layout(yStride, uOffset, vOffset, uvStride, frameSize);
        }

        private static int Align2(int value) => (value + 1) & ~1;
        private static int Align4(int value) => (value + 3) & ~3;
    }

    /// <summary>Reads frames from GStreamer and writes tightly packed YUV4MPEG frames to the pipe until FFmpeg stops reading.</summary>
    private void CopyFrames(Stream frames, PlatformSize frame, PlatformRectangle crop, int fps, bool streamIsBgrx, PlatformSize i420FrameSize, PlatformRectangle i420Crop)
    {
        try
        {
            using FileStream pipe = new FileStream(PipePath, FileMode.Open, FileAccess.Write, FileShare.ReadWrite, 1 << 20);

            if (streamIsBgrx)
            {
                CopyBgrxFrames(frames, pipe, frame, crop, fps, () => disposed);
            }
            else
            {
                CopyI420Frames(frames, pipe, i420FrameSize, i420Crop, fps, () => disposed);
            }
        }
        catch (Exception e) when (e is IOException or EndOfStreamException or ObjectDisposedException or UnauthorizedAccessException)
        {
            // FFmpeg finished (stop or duration) or GStreamer ended.
        }
    }

    internal static void CopyI420Frames(Stream frames, Stream pipe, PlatformSize frame, PlatformRectangle crop, int fps, Func<bool>? shouldStop = null)
    {
        WriteY4mHeader(pipe, crop.Width, crop.Height, fps);

        I420Layout layout = I420Layout.ForGStreamer(frame);
        byte[] input = new byte[layout.FrameSize];
        byte[] output = new byte[crop.Width * crop.Height * 3 / 2];
        byte[] marker = "FRAME\n"u8.ToArray();

        while (shouldStop?.Invoke() != true)
        {
            frames.ReadExactly(input);
            CropI420(input, layout, crop, output);
            pipe.Write(marker);
            pipe.Write(output);
            pipe.Flush();
        }
    }

    internal static void CopyBgrxFrames(Stream frames, Stream pipe, PlatformSize frame, PlatformRectangle crop, int fps, Func<bool>? shouldStop = null)
    {
        WriteY4mHeader(pipe, crop.Width, crop.Height, fps);

        byte[] input = new byte[frame.Width * frame.Height * 4];
        byte[] output = new byte[crop.Width * crop.Height * 3 / 2];
        byte[] marker = "FRAME\n"u8.ToArray();

        while (shouldStop?.Invoke() != true)
        {
            frames.ReadExactly(input);
            CropBgrxToI420(input, frame, crop, output);
            pipe.Write(marker);
            pipe.Write(output);
            pipe.Flush();
        }
    }

    private static void WriteY4mHeader(Stream pipe, int width, int height, int fps)
    {
        byte[] header = Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture,
            $"YUV4MPEG2 W{width} H{height} F{fps}:1 Ip A1:1 C420jpeg\n"));
        pipe.Write(header);
        pipe.Flush();
    }

    internal static void CropI420(byte[] input, PlatformSize frame, PlatformRectangle crop, byte[] output)
    {
        I420Layout gstreamer = I420Layout.ForGStreamer(frame);
        I420Layout layout = input.Length >= gstreamer.FrameSize ? gstreamer : I420Layout.Packed(frame);
        CropI420(input, layout, crop, output);
    }

    internal static void CropI420(byte[] input, I420Layout layout, PlatformRectangle crop, byte[] output)
    {
        int offset = 0;

        // Y plane, then the half resolution U and V planes.
        for (int y = 0; y < crop.Height; y++)
        {
            Buffer.BlockCopy(input, (crop.Y + y) * layout.YStride + crop.X, output, offset, crop.Width);
            offset += crop.Width;
        }

        int chromaCropX = crop.X / 2;
        int chromaCropY = crop.Y / 2;
        int chromaCropWidth = crop.Width / 2;
        int chromaCropHeight = crop.Height / 2;

        for (int y = 0; y < chromaCropHeight; y++)
        {
            Buffer.BlockCopy(input, layout.UOffset + (chromaCropY + y) * layout.UVStride + chromaCropX, output, offset, chromaCropWidth);
            offset += chromaCropWidth;
        }

        for (int y = 0; y < chromaCropHeight; y++)
        {
            Buffer.BlockCopy(input, layout.VOffset + (chromaCropY + y) * layout.UVStride + chromaCropX, output, offset, chromaCropWidth);
            offset += chromaCropWidth;
        }
    }

    /// <summary>
    /// Crops a BGRx frame at exact pixel boundaries (including odd X/Y origins) and converts only the cropped pixels to
    /// tightly packed BT.601 full-range I420 (matching the Y4M C420jpeg header), preventing pixels outside the selection from
    /// bleeding into chroma.
    /// </summary>
    internal static void CropBgrxToI420(byte[] input, PlatformSize frame, PlatformRectangle crop, byte[] output)
    {
        int srcStride = frame.Width * 4;
        int width = crop.Width;
        int height = crop.Height;
        int uOffset = width * height;
        int vOffset = uOffset + (width / 2) * (height / 2);

        for (int y = 0; y < height; y += 2)
        {
            int srcRow0 = (crop.Y + y) * srcStride + crop.X * 4;
            int srcRow1 = (crop.Y + y + 1) * srcStride + crop.X * 4;
            int yRow0 = y * width;
            int yRow1 = (y + 1) * width;
            int uvRow = (y / 2) * (width / 2);

            for (int x = 0; x < width; x += 2)
            {
                int p00 = srcRow0 + x * 4;
                int p01 = p00 + 4;
                int p10 = srcRow1 + x * 4;
                int p11 = p10 + 4;

                int b00 = input[p00], g00 = input[p00 + 1], r00 = input[p00 + 2];
                int b01 = input[p01], g01 = input[p01 + 1], r01 = input[p01 + 2];
                int b10 = input[p10], g10 = input[p10 + 1], r10 = input[p10 + 2];
                int b11 = input[p11], g11 = input[p11 + 1], r11 = input[p11 + 2];

                output[yRow0 + x] = (byte)Math.Clamp((77 * r00 + 150 * g00 + 29 * b00 + 128) >> 8, 0, 255);
                output[yRow0 + x + 1] = (byte)Math.Clamp((77 * r01 + 150 * g01 + 29 * b01 + 128) >> 8, 0, 255);
                output[yRow1 + x] = (byte)Math.Clamp((77 * r10 + 150 * g10 + 29 * b10 + 128) >> 8, 0, 255);
                output[yRow1 + x + 1] = (byte)Math.Clamp((77 * r11 + 150 * g11 + 29 * b11 + 128) >> 8, 0, 255);

                int avgR = (r00 + r01 + r10 + r11 + 2) >> 2;
                int avgG = (g00 + g01 + g10 + g11 + 2) >> 2;
                int avgB = (b00 + b01 + b10 + b11 + 2) >> 2;

                int uvIndex = uvRow + (x >> 1);
                output[uOffset + uvIndex] = (byte)Math.Clamp(((-43 * avgR - 85 * avgG + 128 * avgB + 128) >> 8) + 128, 0, 255);
                output[vOffset + uvIndex] = (byte)Math.Clamp(((128 * avgR - 107 * avgG - 21 * avgB + 128) >> 8) + 128, 0, 255);
            }
        }
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;

        if (gstreamer != null)
        {
            try
            {
                if (!gstreamer.HasExited)
                {
                    LibC.Kill(gstreamer.Id, LibC.SIGINT);

                    if (!gstreamer.WaitForExit(2000))
                    {
                        gstreamer.Kill();
                    }
                }
            }
            catch (InvalidOperationException)
            {
            }

            gstreamer.Dispose();
        }

        copier?.Join(TimeSpan.FromSeconds(2));

        if (screenCast != null)
        {
            Task.Run(() => screenCast.DisposeAsync().AsTask()).Wait(TimeSpan.FromSeconds(2));
        }

        try
        {
            File.Delete(PipePath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }
}

/// <summary>GNOME, KDE Plasma and other Wayland desktops: the ScreenCast portal and GStreamer's PipeWire plugin feed FFmpeg.</summary>
internal sealed class PortalRecordingBackend(ICommandRunner runner, LinuxDistribution distribution) : IScreenRecordingBackend
{
    public const string DeviceName = "pipewire";

    private FeatureSupport? support;

    public string Device => DeviceName;

    public FeatureSupport Support => support ??= DetectSupport();

    private FeatureSupport DetectSupport()
    {
        uint? version = DBusSession.IsAvailable ? DBusSession.RunSync(() => PortalScreenCast.GetVersionAsync(), TimeSpan.FromSeconds(3)) : null;

        if (version == null)
        {
            return FeatureSupport.NotSupported("This desktop's xdg-desktop-portal does not offer screen sharing (ScreenCast).");
        }

        bool pipewire = runner.Exists("gst-launch-1.0") && runner.Exists("gst-inspect-1.0") &&
            Task.Run(() => runner.RunAsync("gst-inspect-1.0", ["pipewiresrc"], timeout: TimeSpan.FromSeconds(5))).GetAwaiter().GetResult().Success;

        return pipewire ? FeatureSupport.Supported : LinuxPackages.Missing(distribution, LinuxTool.GStreamerPipeWire);
    }

    public FFmpegVideoInput CreateVideoInput(ScreenRecordingRequest request)
    {
        string directory = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") is { Length: > 0 } runtime ? runtime : Path.GetTempPath();
        string pipe = Path.Combine(directory, $"sharex-recording-{Guid.NewGuid():N}.y4m");
        // Keep the first wallclock timestamp for audio alignment, then preserve the constant-rate sequence supplied
        // by videorate. Retimestamping every pipe read otherwise turns delivery jitter into duplicated/dropped frames.
        return new FFmpegVideoInput(
            DeviceName,
            $"-use_wallclock_as_timestamps 1 -probesize 32 -analyzeduration 0 -f yuv4mpegpipe -i \"{pipe}\"",
            [string.Create(CultureInfo.InvariantCulture, $"setpts=STARTPTS+N/({Math.Max(1, request.FrameRate)}*TB)")])
        {
            Source = new PipeWireRecordingSource(runner, request, pipe),
            UsesWallclockTimestamps = true
        };
    }
}
