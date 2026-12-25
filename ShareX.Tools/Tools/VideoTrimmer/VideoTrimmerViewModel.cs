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
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ShareX.Platform;
using ShareX.Platform.Imaging;
using ShareX.Tools.Localization;

namespace ShareX.Tools;

public sealed record VideoTrimmerThumbnail(double Position, Bitmap Image);

public sealed partial class VideoTrimmerViewModel : ViewModelBase, IDisposable
{
    private readonly VideoTrimmerService _service;
    // Null in tests and where the system has no video playback.
    private readonly VideoView? _player;
    private readonly Func<string?>? _resolveFFmpegPath;
    private readonly Func<FeatureSupport> _getSupport;
    private readonly Action? _playNotificationSound;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly List<VideoTrimmerThumbnail> _thumbnails = [];
    // Without the system's video playback (Linux, macOS), FFmpeg decodes still frames for the preview.
    private readonly SemaphoreSlim _previewGate = new(1);
    private readonly LinkedList<(long Key, Bitmap Image)> _frames = [];
    private CancellationTokenSource? _seekCancellation;
    private CancellationTokenSource? _loadCancellation;
    private CancellationTokenSource? _exportCancellation;
    private bool _disposed;
    private bool _updatingPlaybackPosition;

    [ObservableProperty] private string _inputFilePath = string.Empty;
    [ObservableProperty] private double _duration;
    [ObservableProperty] private double _position;
    [ObservableProperty] private double _start;
    [ObservableProperty] private double _end;
    [ObservableProperty] private bool _isPlaying;
    [ObservableProperty] private Bitmap? _preview;
    [ObservableProperty] private string _previewText = Strings.VideoTrimmer_PreviewHint;
    [ObservableProperty] private string _statusText = Strings.VideoTrimmer_ChooseVideo;
    [ObservableProperty] private string _outputFilePath = string.Empty;
    [ObservableProperty] private bool _precise;
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private bool _isExporting;
    [ObservableProperty] private double _progress;

    public VideoTrimmerViewModel(string ffmpegPath, VideoView? player = null, Action? playNotificationSound = null,
        Func<string?>? resolveFFmpegPath = null, Func<FeatureSupport>? getSupport = null, bool? nativePlayback = null)
    {
        _service = new(ffmpegPath);
        _player = player;
        _resolveFFmpegPath = resolveFFmpegPath;
        UsesNativePlayback = player != null && (nativePlayback ?? VideoView.IsSupported);
        // Native playback opens videos without FFmpeg, which is needed only to export. FFmpeg previews need it to load.
        _getSupport = getSupport ?? (() => UsesNativePlayback ? FeatureSupport.Supported : FileMediaFeatureSupport.Get(ffmpegPath));
        _playNotificationSound = playNotificationSound;
        if (_player != null)
        {
            _player.PositionChanged += UpdatePlaybackPosition;
            _player.IsPlayingChanged += UpdatePlaybackState;
            _player.PlaybackFailed += HandlePlaybackFailure;
        }
    }

    public Func<Task<string?>>? SelectInputRequested { get; set; }
    public Func<string, Task<string?>>? SelectOutputRequested { get; set; }
    public Action<string>? ShowErrorRequested { get; set; }
    public IReadOnlyList<VideoTrimmerThumbnail> Thumbnails => _thumbnails;
    public bool HasVideo => Duration > 0;
    public bool HasStatus => !string.IsNullOrEmpty(StatusText);
    public string PlayActionText => IsPlaying ? Strings.AnimatedGifTrimmer_Pause : Strings.AnimatedGifTrimmer_Play;
    /// <summary>True when the system plays the video (Windows); otherwise FFmpeg shows still frames and there is no playback.</summary>
    public bool UsesNativePlayback { get; }
    public bool ShowsFramePreview => HasVideo && !UsesNativePlayback;
    public bool ShowsPlayer => HasVideo && UsesNativePlayback;
    public FeatureSupport Support => FileMediaFeatureSupport.ForUI(_getSupport());
    public string? SupportReason => _disposed ? null : Support.Reason;
    public bool CanSelect => !_disposed && Support.IsSupported;
    public bool CanEdit => CanSelect && HasVideo && !IsExporting;
    public bool CanPlay => CanEdit && UsesNativePlayback;
    public bool CanTrim => CanEdit && (Start >= 0.001 || End <= Duration - 0.001);
    public bool CanBrowse => CanSelect && !IsExporting;
    public bool IsWorking => IsLoading || IsExporting;
    public bool CanUsePrimaryAction => !_disposed && (IsExporting || CanTrim);
    public bool HasOutput => !string.IsNullOrEmpty(OutputFilePath);
    public System.Windows.Input.ICommand PrimaryActionCommand => IsExporting ? CancelCommand : ExportCommand;
    public string PrimaryActionText => IsExporting ? Strings.VideoTrimmer_Cancel : Strings.VideoTrimmer_Export;
    public bool Lossless
    {
        get => !Precise;
        set { if (value) Precise = false; }
    }
    public string PositionText => FormatTime(Position);
    public string DurationText => FormatTime(Duration);
    public string StartTimeText => FormatTime(Start);
    public string EndTimeText => FormatTime(End);
    public string SelectionDurationText => FormatTime(End - Start);
    public string SelectionText => string.Format(Strings.VideoTrimmer_Selection, FormatTime(End - Start));
    public string InputDisplay => string.IsNullOrEmpty(InputFilePath) ? Strings.VideoTrimmer_ChooseVideo : InputFilePath;

    public static string FormatTime(double seconds)
    {
        TimeSpan time = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return $"{(int)time.TotalHours:00}:{time.Minutes:00}:{time.Seconds:00}.{time.Milliseconds:000}";
    }

    public void SetStartTime(string? text)
    {
        if (!CanEdit) return;
        if (TryParseTime(text, out double seconds)) Start = seconds;
        OnPropertyChanged(nameof(StartTimeText));
    }

    public void SetEndTime(string? text)
    {
        if (!CanEdit) return;
        if (TryParseTime(text, out double seconds)) End = seconds;
        OnPropertyChanged(nameof(EndTimeText));
    }

    internal static bool TryParseTime(string? text, out double seconds)
    {
        seconds = 0;
        string[] parts = text?.Trim().Split(':') ?? [];
        if (parts.Length != 3 ||
            !int.TryParse(parts[0], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int hours) ||
            !int.TryParse(parts[1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int minutes) ||
            !double.TryParse(parts[2], System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture, out double secondsPart) ||
            hours < 0 || minutes is < 0 or > 59 || secondsPart is < 0 or >= 60)
        {
            return false;
        }

        seconds = hours * 3600d + minutes * 60d + secondsPart;
        return double.IsFinite(seconds);
    }

    [RelayCommand]
    private async Task BrowseAsync()
    {
        if (!CheckSupport() || !CanBrowse || SelectInputRequested == null) return;
        try
        {
            string? file = await SelectInputRequested();
            if (file != null && !_disposed && CheckSupport()) await LoadInputAsync(file);
        }
        catch (Exception ex) { StatusText = ex.Message; }
    }

    public async Task LoadInputAsync(string file)
    {
        if (!CheckSupport() || !CanBrowse) return;
        _loadCancellation?.Cancel();
        _seekCancellation?.Cancel();
        if (UsesNativePlayback) _player!.Unload();
        using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _loadCancellation = cancellation;
        CancellationToken token = cancellation.Token;
        Duration = 0;
        Position = Start = End = 0;
        ClearThumbnails();
        InputFilePath = file;
        OutputFilePath = string.Empty;
        IsLoading = true;
        StatusText = Strings.VideoTrimmer_Loading;
        try
        {
            if (!File.Exists(file)) throw new FileNotFoundException(Strings.VideoTrimmer_InvalidVideo);
            if (!UsesNativePlayback)
            {
                await LoadFramePreviewAsync(file, token);
                return;
            }
            VideoPlaybackInfo info = await _player!.LoadAsync(file, token);
            token.ThrowIfCancellationRequested();
            _updatingPlaybackPosition = true;
            try
            {
                Duration = info.Duration;
                End = info.Duration;
                Position = 0;
            }
            finally { _updatingPlaybackPosition = false; }
            // The filmstrip has its own persistent decoder. Building it cannot move the playback cursor.
            // Thumbnail failures are nonfatal; native playback may support formats the reader cannot convert.
            try
            {
                IReadOnlyList<VideoThumbnail> thumbnails = await PlatformServices.Current.VideoPlayback.CreateThumbnailsAsync(file, info.Duration, 12, token);
                token.ThrowIfCancellationRequested();
                if (_disposed) return;
                _thumbnails.AddRange(thumbnails.Select(thumbnail => new VideoTrimmerThumbnail(thumbnail.Position, ToBitmap(thumbnail.Image))));
                OnPropertyChanged(nameof(Thumbnails));
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                token.ThrowIfCancellationRequested();
                System.Diagnostics.Debug.WriteLine(ex);
            }

            StatusText = string.Empty;
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (!token.IsCancellationRequested)
            {
                StatusText = string.Format(Strings.VideoTrimmer_PlaybackError, ex.Message);
                ShowErrorRequested?.Invoke(StatusText);
            }
        }
        finally
        {
            if (_loadCancellation == cancellation)
            {
                _loadCancellation = null;
                IsLoading = false;
            }
        }
    }

    partial void OnPositionChanged(double value)
    {
        if (!double.IsFinite(value) || value < 0 || value > Duration)
        {
            Position = double.IsFinite(value) ? Math.Clamp(value, 0, Duration) : 0;
            return;
        }

        OnPropertyChanged(nameof(PositionText));
        if (!HasVideo || _disposed || _updatingPlaybackPosition) return;
        if (UsesNativePlayback) _player!.Seek(value);
        else if (CanSelect) _ = RefreshPreviewAsync();
    }

    /// <summary>Duration and a filmstrip through FFmpeg, for systems without video playback.</summary>
    private Task LoadFramePreviewAsync(string file, CancellationToken token) =>
        LoadFramePreviewAsync(file, token, _service.GetDurationAsync, _service.GetFrameAsync, bytes =>
        {
            using MemoryStream stream = new(bytes);
            return new Bitmap(stream);
        });

    internal async Task LoadFramePreviewAsync(
        string file,
        CancellationToken token,
        Func<string, CancellationToken, Task<double>> getDuration,
        Func<string, double, CancellationToken, Task<byte[]>> getFrame,
        Func<byte[], Bitmap?> decodeBitmap)
    {
        if (!CheckSupport()) return;
        double duration = await getDuration(file, token);
        token.ThrowIfCancellationRequested();
        if (!CheckSupport()) return;
        _updatingPlaybackPosition = true;
        try
        {
            Duration = duration;
            End = duration;
            Position = 0;
        }
        finally { _updatingPlaybackPosition = false; }
        // A fixed number of sparse input seeks bounds work even for hours-long recordings.
        for (int i = 0; i < 12; i++)
        {
            if (!CheckSupport()) return;
            double position = duration * i / 12;
            try
            {
                byte[] bytes = await getFrame(file, position, token);
                token.ThrowIfCancellationRequested();
                if (!CheckSupport()) return;
                Bitmap? bitmap = decodeBitmap(bytes);
                if (bitmap != null)
                {
                    _thumbnails.Add(new(position, bitmap));
                    OnPropertyChanged(nameof(Thumbnails));
                    if (Preview == null)
                    {
                        Preview = bitmap;
                        PreviewText = Strings.VideoTrimmer_CachedPreview;
                    }
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                token.ThrowIfCancellationRequested();
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }

        StatusText = string.Empty;
    }

    private async Task RefreshPreviewAsync()
    {
        if (!CanSelect || !CheckSupport()) return;
        _seekCancellation?.Cancel();
        using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _seekCancellation = cancellation;
        CancellationToken token = cancellation.Token;
        // Avoid seeking exactly to EOF, where no frame exists.
        double target = Math.Min(Position, Math.Max(0, Duration - 0.1));
        long key = (long)Math.Round(target * 1000);
        try
        {
            var cached = _frames.First;
            while (cached != null && cached.Value.Key != key) cached = cached.Next;
            if (cached != null)
            {
                Preview = cached.Value.Image;
                _frames.Remove(cached);
                _frames.AddFirst(cached);
                PreviewText = string.Format(Strings.VideoTrimmer_FrameAt, FormatTime(target));
                return;
            }

            if (_thumbnails.Count > 0)
            {
                Preview = _thumbnails.MinBy(x => Math.Abs(x.Position - target))!.Image;
                PreviewText = Strings.VideoTrimmer_CachedPreview;
            }

            await Task.Delay(220, token);
            await _previewGate.WaitAsync(token);
            try
            {
                if (!CheckSupport()) return;
                byte[] bytes = await _service.GetFrameAsync(InputFilePath, target, token);
                token.ThrowIfCancellationRequested();
                if (!CheckSupport()) return;
                using MemoryStream stream = new(bytes);
                Bitmap bitmap = new(stream);
                Preview = bitmap;
                PreviewText = string.Format(Strings.VideoTrimmer_FrameAt, FormatTime(target));
                _frames.AddFirst((key, bitmap));
                if (_frames.Count > 48)
                {
                    _frames.Last!.Value.Image.Dispose();
                    _frames.RemoveLast();
                }
            }
            finally { _previewGate.Release(); }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (!token.IsCancellationRequested) PreviewText = ex.Message;
        }
        finally
        {
            if (_seekCancellation == cancellation) _seekCancellation = null;
        }
    }

    private static unsafe Bitmap ToBitmap(PixelBuffer image)
    {
        fixed (byte* pixels = image.Pixels)
        {
            return new Bitmap(PixelFormat.Bgra8888, AlphaFormat.Unpremul, (IntPtr)pixels, new PixelSize(image.Width, image.Height),
                new Vector(96, 96), image.Stride);
        }
    }

    private void UpdatePlaybackPosition(double position)
    {
        if (_disposed || !HasVideo) return;
        bool reachedEnd = IsPlaying && position >= End;
        if (reachedEnd) _player!.Pause();
        _updatingPlaybackPosition = true;
        try
        {
            Position = reachedEnd ? End : position;
        }
        finally { _updatingPlaybackPosition = false; }
        if (reachedEnd) _player!.Seek(End);
    }

    private void UpdatePlaybackState(bool playing) => IsPlaying = playing;

    private void HandlePlaybackFailure(Exception error)
    {
        if (_disposed) return;
        _loadCancellation?.Cancel();
        Duration = 0;
        ClearThumbnails();
        StatusText = string.Format(Strings.VideoTrimmer_PlaybackError, error.Message);
        ShowErrorRequested?.Invoke(StatusText);
    }

    [RelayCommand]
    private void TogglePlay()
    {
        if (!CanPlay) return;
        if (IsPlaying) _player!.Pause();
        else
        {
            if (Position < Start || Position >= End - 0.001) Position = Start;
            _player!.Play();
        }
    }

    [RelayCommand] private void StepBackward() { if (CanPlay) _player!.StepFrame(false); }
    [RelayCommand] private void StepForward() { if (CanPlay) _player!.StepFrame(true); }
    partial void OnIsPlayingChanged(bool value) => OnPropertyChanged(nameof(PlayActionText));
    partial void OnStatusTextChanged(string value) => OnPropertyChanged(nameof(HasStatus));

    partial void OnStartChanged(double value)
    {
        double clamped = double.IsFinite(value) ? Math.Clamp(value, 0, Math.Max(0, End - MinimumSelection)) : 0;
        if (value != clamped) { Start = clamped; return; }
        OnPropertyChanged(nameof(StartTimeText));
        OnPropertyChanged(nameof(SelectionDurationText));
        OnPropertyChanged(nameof(SelectionText));
        OnPropertyChanged(nameof(CanTrim));
        OnPropertyChanged(nameof(CanUsePrimaryAction));
        if (HasVideo) Position = Start;
    }

    partial void OnEndChanged(double value)
    {
        double clamped = double.IsFinite(value) ? Math.Clamp(value, Math.Min(Duration, Start + MinimumSelection), Duration) : Duration;
        if (value != clamped) { End = clamped; return; }
        OnPropertyChanged(nameof(EndTimeText));
        OnPropertyChanged(nameof(SelectionDurationText));
        OnPropertyChanged(nameof(SelectionText));
        OnPropertyChanged(nameof(CanTrim));
        OnPropertyChanged(nameof(CanUsePrimaryAction));
        if (HasVideo) Position = End;
    }

    private double MinimumSelection => Math.Min(0.001, Duration);
    partial void OnDurationChanged(double value)
    {
        OnPropertyChanged(nameof(HasVideo));
        OnPropertyChanged(nameof(ShowsFramePreview));
        OnPropertyChanged(nameof(ShowsPlayer));
        OnPropertyChanged(nameof(CanPlay));
        OnPropertyChanged(nameof(CanEdit));
        OnPropertyChanged(nameof(CanTrim));
        OnPropertyChanged(nameof(CanUsePrimaryAction));
        OnPropertyChanged(nameof(DurationText));
    }
    partial void OnInputFilePathChanged(string value) => OnPropertyChanged(nameof(InputDisplay));
    partial void OnOutputFilePathChanged(string value) => OnPropertyChanged(nameof(HasOutput));
    partial void OnPreciseChanged(bool value)
    {
        OnPropertyChanged(nameof(Lossless));
    }
    partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(IsWorking));
    partial void OnIsExportingChanged(bool value)
    {
        if (value && UsesNativePlayback) _player!.Pause();
        OnPropertyChanged(nameof(CanEdit));
        OnPropertyChanged(nameof(CanPlay));
        OnPropertyChanged(nameof(CanTrim));
        OnPropertyChanged(nameof(CanBrowse));
        OnPropertyChanged(nameof(IsWorking));
        OnPropertyChanged(nameof(CanUsePrimaryAction));
        OnPropertyChanged(nameof(PrimaryActionCommand));
        OnPropertyChanged(nameof(PrimaryActionText));
    }

    [RelayCommand] private void SetStart() { if (CanEdit) Start = Position; }
    [RelayCommand] private void SetEnd() { if (CanEdit) End = Position; }
    [RelayCommand] private void Reset() { if (CanEdit) { Start = 0; End = Duration; Position = 0; } }
    [RelayCommand] private void OpenOutput() { if (HasOutput) ShareX.HelpersLib.FileHelpers.OpenFolderWithFile(OutputFilePath); }
    [RelayCommand]
    private void Cancel()
    {
        _loadCancellation?.Cancel();
        _exportCancellation?.Cancel();
        if (!IsExporting) StatusText = Strings.VideoTrimmer_Cancelled;
    }

    [RelayCommand]
    private async Task ExportAsync()
    {
        if (!CheckSupport() || !CanTrim || SelectOutputRequested == null || _disposed) return;
        IsExporting = true;
        using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _exportCancellation = cancellation;
        string? errorMessage = null;
        try
        {
            // Playback can open without FFmpeg installed. Resolve/download the configured executable only for export.
            if (_resolveFFmpegPath != null)
            {
                string? ffmpegPath = _resolveFFmpegPath();
                if (string.IsNullOrEmpty(ffmpegPath)) return;
                _service.FFmpegPath = ffmpegPath;
            }
            string extension = Precise ? ".mp4" : Path.GetExtension(InputFilePath);
            if (!CheckSupport()) return;
            string? output = await SelectOutputRequested(Path.GetFileNameWithoutExtension(InputFilePath) + "-trimmed" + extension);
            if (output == null || !CheckSupport()) return;
            cancellation.Token.ThrowIfCancellationRequested();
            _loadCancellation?.Cancel();
            Progress = 0;
            StatusText = Strings.VideoTrimmer_Exporting;
            if (!CheckSupport()) return;
            await _service.TrimAsync(InputFilePath, output, Start, End, Duration, Precise,
                new Progress<double>(value => { if (!cancellation.IsCancellationRequested && !_disposed) Progress = value; }), cancellation.Token);
            Progress = 100;
            OutputFilePath = output;
            StatusText = string.Format(Strings.VideoTrimmer_Saved, output);
            _playNotificationSound?.Invoke();
        }
        catch (OperationCanceledException)
        {
            Progress = 0;
            StatusText = Strings.VideoTrimmer_Cancelled;
        }
        catch (Exception ex)
        {
            Progress = 0;
            StatusText = ex.Message;
            if (!cancellation.IsCancellationRequested) errorMessage = ex.Message;
        }
        finally
        {
            _exportCancellation = null;
            IsExporting = false;
        }

        if (errorMessage != null && !_disposed) ShowErrorRequested?.Invoke(errorMessage);
    }

    private bool CheckSupport()
    {
        if (_disposed) return false;
        FeatureSupport support = Support;
        OnPropertyChanged(nameof(SupportReason));
        OnPropertyChanged(nameof(CanSelect));
        OnPropertyChanged(nameof(CanBrowse));
        OnPropertyChanged(nameof(CanEdit));
        OnPropertyChanged(nameof(CanPlay));
        OnPropertyChanged(nameof(CanTrim));
        OnPropertyChanged(nameof(CanUsePrimaryAction));
        if (!support.IsSupported && !_disposed) StatusText = support.Reason!;
        return support.IsSupported;
    }

    private void ClearThumbnails()
    {
        Preview = null;
        PreviewText = Strings.VideoTrimmer_PreviewHint;
        foreach (var thumbnail in _thumbnails) thumbnail.Image.Dispose();
        _thumbnails.Clear();
        foreach (var frame in _frames) frame.Image.Dispose();
        _frames.Clear();
        OnPropertyChanged(nameof(Thumbnails));
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _lifetime.Cancel();
        _lifetime.Dispose();
        OnPropertyChanged(nameof(SupportReason));
        if (_player != null)
        {
            _player.PositionChanged -= UpdatePlaybackPosition;
            _player.IsPlayingChanged -= UpdatePlaybackState;
            _player.PlaybackFailed -= HandlePlaybackFailure;
            _player.Dispose();
        }
        ClearThumbnails();
    }
}
