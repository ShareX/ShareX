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

using System.Collections.Generic;

namespace ShareX.Platform;

public sealed record ScreenRecordingRequest
{
    /// <summary>Area to record on the virtual desktop. Empty records the whole primary screen.</summary>
    public PlatformRectangle Region { get; init; }

    public int FrameRate { get; init; } = 30;

    public bool DrawCursor { get; init; } = true;

    /// <summary>Round the size down to even numbers, which yuv420p encoders such as libx264 require.</summary>
    public bool RequireEvenSize { get; init; } = true;

    /// <summary>Optional screen to record, as returned by <see cref="IScreenCaptureService.GetScreens"/>.</summary>
    public ScreenInfo? Screen { get; init; }
}

public static class ScreenRecordingRequestExtensions
{
    /// <summary>The region to record with <see cref="ScreenRecordingRequest.RequireEvenSize"/> applied.</summary>
    public static PlatformRectangle GetEffectiveRegion(this ScreenRecordingRequest request, PlatformRectangle fallback)
    {
        PlatformRectangle region = request.Region.IsEmpty ? request.Screen?.Bounds ?? fallback : request.Region;

        if (request.RequireEvenSize)
        {
            region = region with { Width = region.Width & ~1, Height = region.Height & ~1 };
        }

        return region;
    }
}

/// <summary>FFmpeg arguments describing the video input for the current platform.</summary>
/// <param name="Device">The FFmpeg input device, for example gdigrab, avfoundation or x11grab.</param>
/// <param name="InputArguments">Arguments placed before and including -i.</param>
/// <param name="VideoFilters">Filters that must be applied to the input, for example a crop on macOS. Empty when none are needed.</param>
public sealed record FFmpegVideoInput(string Device, string InputArguments, IReadOnlyList<string> VideoFilters)
{
    /// <summary>
    /// A helper that produces the input FFmpeg reads, such as wf-recorder writing into a pipe on Wayland. Null when FFmpeg captures
    /// the screen itself. The recorder starts it right before FFmpeg and disposes it when FFmpeg has finished.
    /// </summary>
    public IScreenRecordingSource? Source { get; init; }

    /// <summary>
    /// True when the video input timestamps frames from the live receive wallclock (-use_wallclock_as_timestamps 1),
    /// so a paired platform audio input should synchronize to input 0 rather than running on an independent clock.
    /// </summary>
    public bool UsesWallclockTimestamps { get; init; }

    public override string ToString() => InputArguments;
}

/// <summary>An audio input source discovered from the platform's audio server (for example PulseAudio or PipeWire on Linux).</summary>
/// <param name="Value">Identifier stored in settings and passed to <see cref="IScreenRecordingService.CreateAudioInput"/>.</param>
/// <param name="Title">Label shown in the FFmpeg options audio source list.</param>
public sealed record FFmpegAudioSource(string Value, string Title);

/// <summary>FFmpeg arguments describing a platform audio input.</summary>
/// <param name="InputArguments">Arguments placed before and including -i.</param>
/// <param name="AudioFilters">Audio filters required for the input, for example live A/V resampling. Empty when none are needed.</param>
public sealed record FFmpegAudioInput(string InputArguments, IReadOnlyList<string> AudioFilters)
{
    public override string ToString() => InputArguments;
}

/// <summary>Device actions the recording settings offer besides recording itself.</summary>
public enum RecordingDeviceAction
{
    /// <summary>Listing DirectShow video and audio sources through FFmpeg (-list_devices, dshow).</summary>
    ListDirectShowDevices,
    /// <summary>Downloading and setting up the screen-capture-recorder and virtual-audio-capturer DirectShow devices.</summary>
    InstallRecorderDevices
}

/// <summary>A helper process that feeds the screen to FFmpeg.</summary>
public interface IScreenRecordingSource : System.IDisposable
{
    /// <summary>Starts the helper. Called once, right before FFmpeg starts reading.</summary>
    void Start();
}

/// <summary>Screen recording through FFmpeg: gdigrab/ddagrab on Windows, avfoundation on macOS, x11grab on Linux.</summary>
public interface IScreenRecordingService
{
    FeatureSupport Support { get; }

    /// <summary>
    /// <see cref="Support"/> with the FFmpeg that ShareX's settings point to, where FFmpeg is the only requirement (macOS). A
    /// program started from the Dock or Finder has a short PATH, so a configured or Homebrew FFmpeg must count.
    /// </summary>
    FeatureSupport GetSupport(string ffmpegPath) => Support;

    /// <summary>
    /// Whether a device action of the recording settings works here. Independent of <see cref="Support"/>: Linux can record
    /// through its own devices while DirectShow, which only exists on Windows, is unsupported.
    /// </summary>
    FeatureSupport GetDeviceActionSupport(RecordingDeviceAction action);

    /// <summary>
    /// Whether the file video tools (converter, trimmer, thumbnailer) can run with the FFmpeg at <paramref name="ffmpegPath"/>.
    /// Independent of <see cref="Support"/>: they need no screen access. Windows offers to download a missing FFmpeg.
    /// </summary>
    FeatureSupport GetFileMediaSupport(string ffmpegPath);

    /// <summary>FFmpeg input devices usable on this platform, most preferred first.</summary>
    IReadOnlyList<string> GetSupportedDevices();

    /// <summary>Audio sources provided directly by the platform's audio server. Empty where DirectShow or another discovery path supplies them.</summary>
    IReadOnlyList<FFmpegAudioSource> GetAudioSources() => System.Array.Empty<FFmpegAudioSource>();

    FFmpegVideoInput CreateVideoInput(ScreenRecordingRequest request);

    /// <summary>
    /// Builds FFmpeg arguments for <paramref name="audioSource"/> on this platform, or null to let the caller use DirectShow.
    /// When <paramref name="syncToWallclockVideo"/> is true, the caller places video at input 0 with live wallclock timestamps.
    /// </summary>
    FFmpegAudioInput? CreateAudioInput(string audioSource, bool syncToWallclockVideo = false) => null;

    /// <summary>
    /// Configures an FFmpeg input device that reads the capture area from system settings instead of its arguments
    /// (the screen-capture-recorder DirectShow filter on Windows). Does nothing for every other device.
    /// </summary>
    void PrepareDevice(string device, ScreenRecordingRequest request);

    /// <summary>
    /// The FFmpeg program to use when the user has not chosen one: ffmpeg.exe next to ShareX on Windows (which ShareX downloads),
    /// an ffmpeg next to ShareX or the one installed with the system on Linux and macOS.
    /// </summary>
    string GetDefaultFFmpegPath(string applicationDirectory);
}
