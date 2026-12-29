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
using ShareX.Platform.Linux.Desktop;
using ShareX.Platform.Linux.Native;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace ShareX.Platform.Linux;

/// <summary>FFmpeg x11grab on X11; wf-recorder feeding FFmpeg on Hyprland, sway and other wlroots compositors.</summary>
/// <remarks>
/// GNOME and KDE on Wayland need the xdg-desktop-portal ScreenCast interface feeding a PipeWire stream, which is follow up work.
/// </remarks>
public sealed class LinuxScreenRecordingService : IScreenRecordingService
{
    public const string WfRecorderDevice = "wf-recorder";

    private readonly ICommandRunner runner;
    private readonly LinuxDistribution distribution;
    private readonly IScreenRecordingBackend backend;
    private readonly ConcurrentDictionary<string, bool> isyncSupportCache = new(StringComparer.Ordinal);

    public LinuxScreenRecordingService(PlatformInfo info, ICommandRunner runner, Func<IReadOnlyList<ScreenInfo>> getScreens)
    {
        this.runner = runner;
        distribution = info.Distribution ?? LinuxDistribution.Unknown;
        backend = new LinuxDesktop(info).CreateRecordingBackend(runner, getScreens);
    }

    public FeatureSupport Support => runner.Exists("ffmpeg") ? backend.Support : LinuxPackages.Missing(distribution, LinuxTool.FFmpeg);

    public IReadOnlyList<string> GetSupportedDevices() => backend.Support.IsSupported ? [backend.Device] : Array.Empty<string>();

    public IReadOnlyList<FFmpegAudioSource> GetAudioSources()
    {
        List<FFmpegAudioSource> sources = new List<FFmpegAudioSource>();
        bool pulseReachable = false;

        if (runner.Exists("pactl"))
        {
            try
            {
                CommandResult result = System.Threading.Tasks.Task.Run(() =>
                    runner.RunAsync("pactl", ["list", "short", "sources"], timeout: TimeSpan.FromSeconds(3))).GetAwaiter().GetResult();

                if (result.Success)
                {
                    pulseReachable = true;
                    sources.AddRange(ParsePulseAudioSources(result.StandardOutputText));
                }
            }
            catch (Exception e) when (e is TimeoutException or System.ComponentModel.Win32Exception or InvalidOperationException)
            {
            }
        }

        if (!pulseReachable)
        {
            string? pulseServer = Environment.GetEnvironmentVariable("PULSE_SERVER");
            string? runtimeDir = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
            pulseReachable = !string.IsNullOrWhiteSpace(pulseServer) ||
                (!string.IsNullOrWhiteSpace(runtimeDir) && File.Exists(Path.Combine(runtimeDir, "pulse", "native")));
        }

        if (!pulseReachable)
        {
            return Array.Empty<FFmpegAudioSource>();
        }

        List<FFmpegAudioSource> ordered =
        [
            new FFmpegAudioSource("@DEFAULT_MONITOR@", "System audio (@DEFAULT_MONITOR@)"),
            new FFmpegAudioSource("@DEFAULT_SOURCE@", "Default microphone (@DEFAULT_SOURCE@)")
        ];

        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "@DEFAULT_MONITOR@",
            "@DEFAULT_SOURCE@"
        };

        foreach (FFmpegAudioSource source in sources)
        {
            if (seen.Add(source.Value))
            {
                ordered.Add(source);
            }
        }

        return ordered;
    }

    internal static IReadOnlyList<FFmpegAudioSource> ParsePulseAudioSources(string output)
    {
        if (string.IsNullOrWhiteSpace(output))
        {
            return Array.Empty<FFmpegAudioSource>();
        }

        List<FFmpegAudioSource> sources = new List<FFmpegAudioSource>();
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (string rawLine in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            string[] columns = rawLine.Split('\t', StringSplitOptions.RemoveEmptyEntries);
            if (columns.Length < 2)
            {
                continue;
            }

            string name = columns[1].Trim();
            if (name.Length == 0 || !seen.Add(name))
            {
                continue;
            }

            sources.Add(new FFmpegAudioSource(name, $"pulse ({name})"));
        }

        return sources;
    }

    internal bool SupportsInputIsync(string ffmpegPath = "ffmpeg")
    {
        if (!runner.Exists(ffmpegPath))
        {
            return false;
        }

        string cacheKey = CommandRunner.FindOnPath(ffmpegPath) ?? ffmpegPath;
        return isyncSupportCache.GetOrAdd(cacheKey, _ =>
        {
            try
            {
                CommandResult result = runner.RunAsync(ffmpegPath, ["-hide_banner", "-h", "long"], timeout: TimeSpan.FromSeconds(5))
                    .GetAwaiter().GetResult();
                return result.Success && result.StandardOutputText.Contains("-isync", StringComparison.Ordinal);
            }
            catch (Exception e) when (e is TimeoutException or System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                return false;
            }
        });
    }

    public FFmpegVideoInput CreateVideoInput(ScreenRecordingRequest request) => backend.CreateVideoInput(request);

    public FFmpegAudioInput? CreateAudioInput(string audioSource, bool syncToWallclockVideo = false)
    {
        if (string.IsNullOrWhiteSpace(audioSource))
        {
            return null;
        }

        string escaped = audioSource.Replace("\\", "\\\\").Replace("\"", "\\\"");

        if (syncToWallclockVideo)
        {
            string isyncOption = SupportsInputIsync() ? "-isync 0 " : "";
            return new FFmpegAudioInput(
                $"-f pulse {isyncOption}-i \"{escaped}\"",
                ["aresample=async=1:first_pts=0"]);
        }

        return new FFmpegAudioInput($"-f pulse -i \"{escaped}\"", Array.Empty<string>());
    }

    /// <summary>The region is in layout coordinates, as grim and wf-recorder take it; the video has the monitor's pixels.</summary>
    internal static FFmpegVideoInput CreateWfRecorderInput(ScreenRecordingRequest request, string pipePath, PlatformRectangle desktop)
    {
        PlatformRectangle region = request.GetEffectiveRegion(desktop);
        WfRecorderSource source = new WfRecorderSource(pipePath, region, request.FrameRate);
        string arguments = $"-thread_queue_size 1024 -f matroska -i \"{pipePath}\"";
        // Encoders that need even sizes get them whatever the monitor scale makes of the region.
        IReadOnlyList<string> filters = request.RequireEvenSize ? ["crop=trunc(iw/2)*2:trunc(ih/2)*2"] : Array.Empty<string>();
        return new FFmpegVideoInput(WfRecorderDevice, arguments, filters) { Source = source };
    }

    public string GetDefaultFFmpegPath(string applicationDirectory) => UnixFFmpegLocator.Find(applicationDirectory, ["/usr/bin", "/usr/local/bin"]);

    // The FFmpeg the user chose, or the system's when none was chosen; ShareX does not download one on Linux.
    public FeatureSupport GetFileMediaSupport(string ffmpegPath) =>
        (!string.IsNullOrEmpty(ffmpegPath) && System.IO.File.Exists(ffmpegPath)) || runner.Exists("ffmpeg")
            ? FeatureSupport.Supported
            : LinuxPackages.Missing(distribution, LinuxTool.FFmpeg);

    public FeatureSupport GetDeviceActionSupport(RecordingDeviceAction action) => FeatureSupport.NotSupported(action == RecordingDeviceAction.ListDirectShowDevices
        ? "DirectShow devices exist only on Windows."
        : "The screen-capture-recorder devices are DirectShow filters for Windows.");

    internal static FFmpegVideoInput CreateX11GrabInput(ScreenRecordingRequest request, string display, PlatformRectangle fallback)
    {
        PlatformRectangle region = request.GetEffectiveRegion(fallback);

        // https://ffmpeg.org/ffmpeg-devices.html#x11grab
        string arguments = string.Create(CultureInfo.InvariantCulture,
            $"-f x11grab -thread_queue_size 1024 -framerate {request.FrameRate} -draw_mouse {(request.DrawCursor ? 1 : 0)} " +
            $"-video_size {region.Width}x{region.Height} -i {display}+{region.X},{region.Y}");

        return new FFmpegVideoInput("x11grab", arguments, Array.Empty<string>());
    }

    public void PrepareDevice(string device, ScreenRecordingRequest request)
    {
    }
}
