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
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Transformation;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using ShareX.AvaloniaUI.Controls;
using ShareX.Platform;
using ShareX.AvaloniaUI.Imaging;
using ShareX.AvaloniaUI.Theming;
using ShareX.HelpersLib;
using ShareX.Icons;
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using DrawingBitmap = SkiaSharp.SKBitmap;
using DrawingColor = System.Drawing.Color;
using DrawingContentAlignment = ShareX.HelpersLib.ImageContentAlignment;

namespace ShareX;

public partial class NotificationWindow : Window
{
    private const double ShadowMargin = 14;
    private const double MinimumTextWidth = 240;
    private const double MaximumTextWidth = 520;
    private const double SlideDistance = 12;
    private static readonly TimeSpan ShowAnimationDuration = TimeSpan.FromMilliseconds(220);
    private static readonly TimeSpan RestoreAnimationDuration = TimeSpan.FromMilliseconds(150);
    private static NotificationWindow? _instance;

    private readonly DispatcherTimer _durationTimer;
    private readonly DispatcherTimer _fadeTimer;
    private readonly DispatcherTimer _hoverTimer;
    private readonly DoubleTransition _opacityTransition = new() { Property = OpacityProperty };
    private readonly TransformOperationsTransition _slideTransition = new() { Property = RenderTransformProperty };
    private bool _isFading;
    private bool _hasAppeared;
    private NotificationWindowConfig? _config;
    private Bitmap? _previewBitmap;
    private bool _durationEnded;
    private bool _pointerInside;
    private CardGesture _gesture;
    // The drag-and-drop operation itself; it can outlive the gesture, which a button press or release resets.
    private bool _isFileDragActive;
    private Point _dragStart;
    private PointerPressedEventArgs? _dragEvent;

    public NotificationWindowConfig? Config => _config;

    public NotificationWindow()
    {
        InitializeComponent();
        // The card, caption and action bar are dark whatever the app theme, so the theme dependent accent brushes
        // (the card border) must resolve for a dark background.
        RequestedThemeVariant = ThemeManager.ShareXDark;

        _durationTimer = new DispatcherTimer();
        _durationTimer.Tick += OnDurationElapsed;
        _fadeTimer = new DispatcherTimer();
        _fadeTimer.Tick += OnFadeElapsed;
        _hoverTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        _hoverTimer.Tick += OnHoverTick;

        ApplyToolWindowStyle();

        // Opacity and position are animated by Avalonia transitions, which advance on every rendered
        // frame. The window starts hidden and slides in once it has been positioned.
        AnimationRoot.Transitions = [_opacityTransition, _slideTransition];
        SetAnimationState(0, SlideDistance, null, null);

        Opened += OnOpened;
        Closed += OnClosed;
    }

    // ShowInTaskbar="False" alone leaves the window in Alt+Tab, so mark it as a tool window
    // before it is first shown, and keep the styles whenever Avalonia rewrites them.
    private void ApplyToolWindowStyle()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        // WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE
        const uint extraExStyles = 0x00000080 | 0x08000000;

        Win32Properties.AddWindowStylesCallback(this, (style, exStyle) => (style, exStyle | extraExStyles));

        IntPtr handle = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (handle != IntPtr.Zero)
        {
            PlatformServices.Current.Windows.SetOverlayStyle(handle, false);
        }
    }

    public static void Show(NotificationWindowConfig config)
    {
        if (config == null || !config.IsValid)
        {
            config?.Dispose();
            return;
        }

        if (config.Image == null)
        {
            config.Image = SkiaImageHelpers.LoadImage(config.FilePath);
        }

        if (config.Image == null && string.IsNullOrEmpty(config.Text))
        {
            config.Dispose();
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            if (_instance == null)
            {
                _instance = new NotificationWindow();
                _instance.LoadConfig(config);
                _instance.Show();
            }
            else
            {
                _instance.LoadConfig(config);

                if (!_instance.IsVisible)
                {
                    _instance.Show();
                }
            }
        });
    }

    public static async Task CloseActiveWindowAsync()
    {
        if (Application.Current == null)
        {
            return;
        }

        await Dispatcher.UIThread.InvokeAsync(() => _instance?.Close());
    }

    public void LoadConfig(NotificationWindowConfig config)
    {
        _durationTimer.Stop();
        _durationEnded = false;
        _pointerInside = false;
        ResetPointerInteraction();

        if (IsVisible)
        {
            CancelFade();
        }

        _previewBitmap?.Dispose();
        _previewBitmap = null;
        _config?.Dispose();
        _config = config;

        LoadPreview(config);
        ApplyContent(config);
        BuildActionButtons(config);
        UpdateHoverState(false);

        if (IsVisible)
        {
            Dispatcher.UIThread.Post(PositionWindow, DispatcherPriority.Loaded);
        }

        if (config.Duration <= 0)
        {
            EndDuration();
        }
        else
        {
            _durationTimer.Interval = TimeSpan.FromMilliseconds(config.Duration);
            _durationTimer.Start();
        }
    }

    private void LoadPreview(NotificationWindowConfig config)
    {
        DrawingBitmap? source = config.Image;

        if (source == null && !string.IsNullOrEmpty(config.FilePath))
        {
            source = SkiaImageHelpers.LoadImage(config.FilePath);
            config.Image = source;
        }

        if (source == null)
        {
            PreviewImage.Source = null;
            PreviewImage.Clip = null;
            PreviewImage.IsVisible = false;
            return;
        }

        double maxWidth = Math.Max(1, config.Size.Width);
        double maxHeight = Math.Max(1, config.Size.Height);
        double scale = Math.Min(1, Math.Min(maxWidth / source.Width, maxHeight / source.Height));
        PreviewImage.Width = Math.Max(1, Math.Round(source.Width * scale));
        PreviewImage.Height = Math.Max(1, Math.Round(source.Height * scale));
        _previewBitmap = BitmapConversionHelpers.CreatePreview(source,
            PixelSize.FromSize(new Size(PreviewImage.Width, PreviewImage.Height), RenderScaling));
        PreviewImage.Source = _previewBitmap;
        PreviewImage.IsVisible = true;
        PreviewImage.Clip = new RectangleGeometry(
            new Rect(0, 0, PreviewImage.Width, PreviewImage.Height), 3, 3);
    }

    private void ApplyContent(NotificationWindowConfig config)
    {
        bool hasImage = _previewBitmap != null;
        bool hasTitle = !string.IsNullOrWhiteSpace(config.Title);
        bool hasText = !string.IsNullOrWhiteSpace(config.Text);
        bool hasCaption = hasImage && (hasTitle || hasText);

        TextContent.IsVisible = !hasImage;
        ImageCaption.IsVisible = hasCaption;
        TitleText.Text = config.Title ?? string.Empty;
        BodyText.Text = config.Text ?? string.Empty;
        ImageTitleText.Text = config.Title ?? string.Empty;
        ImageBodyText.Text = config.Text ?? string.Empty;
        TitleText.IsVisible = hasTitle;
        BodyText.IsVisible = hasText;
        ImageTitleText.IsVisible = hasTitle;
        ImageBodyText.IsVisible = hasText;

        NotificationCard.Background = hasImage
            ? Brushes.Transparent
            : new SolidColorBrush(ToAvaloniaColor(config.BackgroundColor));
        TitleText.Foreground = new SolidColorBrush(ToAvaloniaColor(config.TitleColor));
        BodyText.Foreground = new SolidColorBrush(ToAvaloniaColor(config.TextColor));

        if (!hasImage)
        {
            double width = Math.Clamp(config.Size.Width, MinimumTextWidth, MaximumTextWidth);
            NotificationCard.Width = width;
            NotificationCard.Height = double.NaN;
            TextContent.MaxHeight = Math.Max(96, config.Size.Height);
        }
        else
        {
            // Overlay content must not participate in the notification's desired
            // width. Keep image notifications anchored to the preview and let the
            // caption wrap/trim inside that fixed surface.
            NotificationCard.Width = PreviewImage.Width + 2;
            NotificationCard.Height = double.NaN;
        }
    }

    private void BuildActionButtons(NotificationWindowConfig config)
    {
        ActionButtons.Children.Clear();
        int buttonSize = Math.Clamp(config.ActionButtonSize, 16, 128);
        double iconSize = buttonSize / 2d;

        foreach (NotificationActionButton definition in config.ActionButtons ?? [])
        {
            if (definition == null || !CanExecute(definition.Action, config))
            {
                continue;
            }

            string label = string.IsNullOrWhiteSpace(definition.Label)
                ? definition.Action.GetLocalizedDescription()
                : definition.Label;
            // A saved icon that is not an icon key, such as one from an older version, falls back to the default.
            string icon = IconCatalog.Find(definition.Icon) != null
                ? definition.Icon!
                : NotificationActionButton.GetDefaultIcon(definition.Action);

            IconPresenter iconText = new()
            {
                Icon = icon,
                FontSize = iconSize,
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
            };

            Button button = new()
            {
                Content = iconText,
                Tag = definition,
                Width = buttonSize,
                Height = buttonSize,
                CornerRadius = new CornerRadius(Math.Clamp(buttonSize / 4d, 4, 16)),
                Classes = { "notification-action" }
            };
            ToolTip.SetTip(button, label);
            ToolTip.SetPlacement(button, PlacementMode.Top);
            ToolTip.SetVerticalOffset(button, -4);
            ToolTip.SetShowDelay(button, 400);
            ToolTip.SetBetweenShowDelay(button, 100);
            button.PointerPressed += OnActionButtonPointerPressed;
            button.Click += OnActionButtonClick;
            ActionButtons.Children.Add(button);
        }

        bool hasActions = ActionButtons.Children.Count > 0;
        ActionsPanel.IsVisible = hasActions;
        TextContent.Margin = hasActions
            ? new Thickness(18, 16, 18, buttonSize + 20)
            : new Thickness(18, 16);
    }

    private void OnOpened(object? sender, EventArgs e)
    {
        _hoverTimer.Start();
        Dispatcher.UIThread.Post(PositionWindow, DispatcherPriority.Loaded);
        Dispatcher.UIThread.Post(UpdatePointerInside, DispatcherPriority.Loaded);
        Dispatcher.UIThread.Post(PlayShowAnimation, DispatcherPriority.Loaded);
    }

    private void PlayShowAnimation()
    {
        if (!IsVisible)
        {
            return;
        }

        SetAnimationState(0, GetSlideOffset(), null, null);
        WaitForSteadyFrames(() =>
        {
            if (!IsVisible)
            {
                return;
            }

            _hasAppeared = true;
            SetAnimationState(1, 0, ShowAnimationDuration, new CubicEaseOut());

            // The duration can end before the window appears, for example when it is 0, so the
            // fade that was held back starts once the window is fully shown.
            if (_durationEnded && !_pointerInside)
            {
                DispatcherTimer.RunOnce(() =>
                {
                    if (IsVisible && _durationEnded && !_pointerInside && !_isFading)
                    {
                        StartFade();
                    }
                }, ShowAnimationDuration);
            }
        });
    }

    // The first frames of a new window can take much longer than a normal frame while it is
    // created, positioned and its preview uploaded. Starting the animation before then would skip
    // most of it, so wait until two frames in a row arrive at a normal pace.
    private void WaitForSteadyFrames(Action onReady)
    {
        const double SteadyFrameMilliseconds = 34;
        const int MaxFrames = 30;
        Stopwatch stopwatch = Stopwatch.StartNew();
        double lastFrameTime = -1;
        int frameCount = 0;
        int steadyFrames = 0;

        void OnFrame(TimeSpan _)
        {
            double now = stopwatch.Elapsed.TotalMilliseconds;
            steadyFrames = lastFrameTime >= 0 && now - lastFrameTime < SteadyFrameMilliseconds ? steadyFrames + 1 : 0;
            lastFrameTime = now;
            frameCount++;

            if (steadyFrames >= 2 || frameCount >= MaxFrames || !IsVisible)
            {
                onReady();
            }
            else
            {
                RequestAnimationFrame(OnFrame);
            }
        }

        RequestAnimationFrame(OnFrame);
    }

    private double GetSlideOffset() => _config?.Placement switch
    {
        DrawingContentAlignment.TopLeft or DrawingContentAlignment.TopCenter or DrawingContentAlignment.TopRight => -SlideDistance,
        _ => SlideDistance
    };

    private void SetAnimationState(double opacity, double offsetY, TimeSpan? duration, Easing? easing)
    {
        Transitions? transitions = AnimationRoot.Transitions;

        if (duration == null)
        {
            AnimationRoot.Transitions = null;
        }
        else
        {
            _opacityTransition.Duration = duration.Value;
            _opacityTransition.Easing = easing ?? new LinearEasing();
            _slideTransition.Duration = duration.Value;
            _slideTransition.Easing = easing ?? new LinearEasing();
        }

        AnimationRoot.Opacity = opacity;
        AnimationRoot.RenderTransform = TransformOperations.Parse(
            string.Format(CultureInfo.InvariantCulture, "translateY({0}px)", offsetY));

        if (duration == null)
        {
            AnimationRoot.Transitions = transitions;
        }
    }

    private void PositionWindow()
    {
        if (_config == null)
        {
            return;
        }

        Screen? screen = GetTargetScreen(_config.Monitor, _config.MonitorDeviceName);
        if (screen == null)
        {
            return;
        }

        PixelRect area = screen.WorkingArea;
        PixelSize size = PixelSize.FromSize(Bounds.Size, screen.Scaling);
        int offset = Math.Max(0, _config.Offset) - (int)Math.Round(ShadowMargin * screen.Scaling);
        int x = GetHorizontalPosition(_config.Placement, area, size.Width, offset);
        int y = GetVerticalPosition(_config.Placement, area, size.Height, offset);
        Position = new PixelPoint(x, y);
    }

    // A specific monitor that is no longer connected falls back to the primary monitor.
    private Screen? GetTargetScreen(ToastWindowMonitor monitor, string? deviceName)
    {
        if (monitor == ToastWindowMonitor.SpecificMonitor && !string.IsNullOrEmpty(deviceName))
        {
            Screen? namedScreen = Screens.All.FirstOrDefault(x =>
                string.Equals(DesktopScreen.GetDeviceName(x), deviceName, StringComparison.OrdinalIgnoreCase));
            if (namedScreen != null)
            {
                return namedScreen;
            }
        }
        else if (monitor == ToastWindowMonitor.ActiveMonitor)
        {
            System.Drawing.Point cursor = CaptureHelpers.GetCursorPosition();
            Screen? cursorScreen = Screens.ScreenFromPoint(new PixelPoint(cursor.X, cursor.Y));
            if (cursorScreen != null)
            {
                return cursorScreen;
            }
        }

        return Screens.Primary;
    }

    private static int GetHorizontalPosition(DrawingContentAlignment placement, PixelRect area, int width, int offset) => placement switch
    {
        DrawingContentAlignment.TopLeft or DrawingContentAlignment.MiddleLeft or DrawingContentAlignment.BottomLeft => area.X + offset,
        DrawingContentAlignment.TopCenter or DrawingContentAlignment.MiddleCenter or DrawingContentAlignment.BottomCenter => area.X + (area.Width - width) / 2,
        _ => area.Right - width - offset
    };

    private static int GetVerticalPosition(DrawingContentAlignment placement, PixelRect area, int height, int offset) => placement switch
    {
        DrawingContentAlignment.TopLeft or DrawingContentAlignment.TopCenter or DrawingContentAlignment.TopRight => area.Y + offset,
        DrawingContentAlignment.MiddleLeft or DrawingContentAlignment.MiddleCenter or DrawingContentAlignment.MiddleRight => area.Y + (area.Height - height) / 2,
        _ => area.Bottom - height - offset
    };

    private void OnDurationElapsed(object? sender, EventArgs e) => EndDuration();

    private void EndDuration()
    {
        _durationEnded = true;
        _durationTimer.Stop();

        if (!_pointerInside)
        {
            StartFade();
        }
    }

    private void StartFade()
    {
        if (_config == null || _isFileDragActive || !_hasAppeared)
        {
            return;
        }

        if (_config.FadeDuration <= 0)
        {
            Close();
            return;
        }

        TimeSpan fadeDuration = TimeSpan.FromMilliseconds(_config.FadeDuration);
        _isFading = true;
        SetAnimationState(0, GetSlideOffset() / 2, fadeDuration, new CubicEaseInOut());
        _fadeTimer.Interval = fadeDuration;
        _fadeTimer.Start();
    }

    private void CancelFade()
    {
        _fadeTimer.Stop();

        if (_isFading)
        {
            _isFading = false;
            SetAnimationState(1, 0, RestoreAnimationDuration, new CubicEaseOut());
        }
    }

    private void OnFadeElapsed(object? sender, EventArgs e)
    {
        _fadeTimer.Stop();

        if (_isFading)
        {
            Close();
        }
    }

    private void OnHoverTick(object? sender, EventArgs e) => UpdatePointerInside();

    private void UpdatePointerInside()
    {
        if (!IsVisible || NotificationCard.Bounds.Width <= 0 || NotificationCard.Bounds.Height <= 0)
        {
            return;
        }

        PixelPoint topLeft = NotificationCard.PointToScreen(default);
        PixelPoint bottomRight = NotificationCard.PointToScreen(
            new Point(NotificationCard.Bounds.Width, NotificationCard.Bounds.Height));
        System.Drawing.Point cursor = CaptureHelpers.GetCursorPosition();
        bool isInside = cursor.X >= topLeft.X && cursor.X < bottomRight.X &&
            cursor.Y >= topLeft.Y && cursor.Y < bottomRight.Y;

        if (isInside == _pointerInside)
        {
            return;
        }

        _pointerInside = isInside;
        UpdateHoverState(isInside);

        if (isInside)
        {
            CancelFade();
        }
        else
        {
            ResetPointerInteraction();

            if (_durationEnded)
            {
                StartFade();
            }
        }
    }

    private void UpdateHoverState(bool isHovered)
    {
        ActionsPanel.Opacity = isHovered ? 1 : 0;
        ActionsPanel.IsHitTestVisible = isHovered;
        ImageCaption.Opacity = isHovered ? 1 : 0;
    }

    private void OnCardPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        PointerPoint point = e.GetCurrentPoint(NotificationCard);
        _dragStart = point.Position;
        _gesture = point.Properties.IsLeftButtonPressed ? CardGesture.DragCandidate : CardGesture.Pressed;
        _dragEvent = _gesture == CardGesture.DragCandidate ? e : null;
    }

    private async void OnCardPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_gesture != CardGesture.DragCandidate || _dragEvent == null || _config == null ||
            string.IsNullOrEmpty(_config.FilePath) || !File.Exists(_config.FilePath))
        {
            return;
        }

        Point current = e.GetPosition(NotificationCard);
        if (Math.Abs(current.X - _dragStart.X) < 20 && Math.Abs(current.Y - _dragStart.Y) < 20)
        {
            return;
        }

        _gesture = CardGesture.Dragging;
        PointerPressedEventArgs dragEvent = _dragEvent;
        _isFileDragActive = true;
        CancelFade();

        try
        {
            IStorageFile? file = await StorageProvider.TryGetFileFromPathAsync(_config.FilePath);
            if (file == null)
            {
                return;
            }

            DataTransfer data = new();
            data.Add(DataTransferItem.CreateFile(file));
            await DragDrop.DoDragDropAsync(dragEvent, data, DragDropEffects.Copy | DragDropEffects.Move);
        }
        finally
        {
            _isFileDragActive = false;
            ResetPointerInteraction();
            bool wasPointerInside = _pointerInside;
            UpdatePointerInside();

            if (_durationEnded && !_pointerInside && !wasPointerInside)
            {
                StartFade();
            }
        }
    }

    private void OnCardPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        CardGesture gesture = _gesture;
        ResetPointerInteraction();

        // Only a press that did not turn into a drag is a click.
        if (gesture is CardGesture.None or CardGesture.Dragging || _config == null)
        {
            return;
        }

        PointerPoint point = e.GetCurrentPoint(NotificationCard);
        ToastClickAction action = point.Properties.PointerUpdateKind switch
        {
            PointerUpdateKind.LeftButtonReleased => _config.LeftClickAction,
            PointerUpdateKind.RightButtonReleased => _config.RightClickAction,
            PointerUpdateKind.MiddleButtonReleased => _config.MiddleClickAction,
            _ => ToastClickAction.CloseNotification
        };

        NotificationWindowConfig config = _config;
        Action? run = PrepareAction(action, config);
        Close();
        run?.Invoke();
        e.Handled = true;
    }

    private void OnActionButtonClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: NotificationActionButton definition } || _config == null)
        {
            return;
        }

        e.Handled = true;
        NotificationWindowConfig config = _config;
        Action? run = PrepareAction(definition.Action, config);

        if (definition.DismissNotification)
        {
            Close();
        }

        run?.Invoke();
    }

    private void OnActionButtonPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        ResetPointerInteraction();
        e.Handled = true;
    }

    /// <summary>What the pointer is doing on the card, from press to release.</summary>
    private enum CardGesture
    {
        None,
        /// <summary>Pressed with a button that cannot drag; releasing it is a click.</summary>
        Pressed,
        /// <summary>Pressed with the left button: a click when released, a file drag once it moves far enough.</summary>
        DragCandidate,
        /// <summary>The file is being dragged; releasing is not a click.</summary>
        Dragging
    }

    private void ResetPointerInteraction()
    {
        _gesture = CardGesture.None;
        _dragEvent = null;
    }

    // Runs before the window closes, because closing disposes config.Image. Actions on an image that was
    // never saved get their own copy of it, which the action then owns.
    private static Action? PrepareAction(ToastClickAction action, NotificationWindowConfig config)
    {
        // A click action with nothing to act on, such as Open URL for an image that was only copied to the clipboard, does nothing.
        if (action == ToastClickAction.CloseNotification || !CanExecute(action, config))
        {
            return null;
        }

        DrawingBitmap? image = UsesImageInMemory(action, config) ? config.Image!.Copy() : null;
        return () => ExecuteAction(action, config, image);
    }

    private static bool UsesImageInMemory(ToastClickAction action, NotificationWindowConfig config) =>
        (action is ToastClickAction.AnnotateImage or ToastClickAction.CopyImageToClipboard or ToastClickAction.PinToScreen or
            ToastClickAction.Upload) &&
        string.IsNullOrWhiteSpace(config.FilePath) && config.Image != null;

    private static void ExecuteAction(ToastClickAction action, NotificationWindowConfig config, DrawingBitmap? image)
    {
        void Execute()
        {
            switch (action)
            {
                case ToastClickAction.AnnotateImage:
                    if (image != null)
                    {
                        TaskHelpers.AnnotateImageAsync(image, null, TaskSettings.GetDefaultTaskSettings());
                    }
                    else if (!string.IsNullOrEmpty(config.FilePath) && FileHelpers.IsImageFile(config.FilePath))
                    {
                        TaskHelpers.AnnotateImageFromFile(config.FilePath);
                    }
                    break;
                case ToastClickAction.CopyImageToClipboard:
                    if (image != null)
                    {
                        using (image)
                        {
                            ClipboardHelpers.CopyImage(image);
                        }
                    }
                    else if (!string.IsNullOrEmpty(config.FilePath))
                    {
                        ClipboardHelpers.CopyImageFromFile(config.FilePath);
                    }
                    break;
                case ToastClickAction.CopyFile:
                    if (!string.IsNullOrEmpty(config.FilePath))
                    {
                        ClipboardHelpers.CopyFile(config.FilePath);
                    }
                    break;
                case ToastClickAction.CopyFilePath:
                    if (!string.IsNullOrEmpty(config.FilePath))
                    {
                        ClipboardHelpers.CopyText(config.FilePath);
                    }
                    break;
                case ToastClickAction.CopyUrl:
                    ClipboardHelpers.CopyText(!string.IsNullOrEmpty(config.URL) ? config.URL : config.FilePath);
                    break;
                case ToastClickAction.OpenFile:
                    FileHelpers.OpenFile(config.FilePath);
                    break;
                case ToastClickAction.OpenFolder:
                    FileHelpers.OpenFolderWithFile(config.FilePath);
                    break;
                case ToastClickAction.OpenUrl:
                    if (!string.IsNullOrEmpty(config.URL))
                    {
                        URLHelpers.OpenURL(config.URL);
                    }
                    else
                    {
                        FileHelpers.OpenFile(config.FilePath);
                    }
                    break;
                case ToastClickAction.Upload:
                    if (image != null)
                    {
                        UploadManager.UploadImage(image);
                    }
                    else
                    {
                        UploadManager.UploadFile(config.FilePath);
                    }
                    break;
                case ToastClickAction.PinToScreen:
                    if (image != null)
                    {
                        TaskHelpers.PinToScreen(image);
                    }
                    else
                    {
                        TaskHelpers.PinToScreen(config.FilePath);
                    }
                    break;
                case ToastClickAction.DeleteFile:
                    if (TaskHelpers.ConfirmFileDelete())
                    {
                        FileHelpers.DeleteFile(config.FilePath, true);
                    }
                    break;
            }
        }

        if (Dispatcher.UIThread.CheckAccess())
        {
            Execute();
        }
        else
        {
            Dispatcher.UIThread.Post(Execute);
        }
    }

    private static bool CanExecute(ToastClickAction action, NotificationWindowConfig config)
    {
        bool hasFile = !string.IsNullOrWhiteSpace(config.FilePath);
        bool hasImageFile = hasFile && FileHelpers.IsImageFile(config.FilePath);
        bool hasTarget = hasFile || !string.IsNullOrWhiteSpace(config.URL);
        bool hasImageInMemory = !hasFile && config.Image != null;

        return action switch
        {
            ToastClickAction.AnnotateImage or ToastClickAction.CopyImageToClipboard or ToastClickAction.PinToScreen =>
                hasImageFile || hasImageInMemory,
            ToastClickAction.Upload => hasFile || hasImageInMemory,
            ToastClickAction.CopyFile or ToastClickAction.CopyFilePath or ToastClickAction.OpenFile or
                ToastClickAction.OpenFolder or ToastClickAction.DeleteFile => hasFile,
            ToastClickAction.CopyUrl or ToastClickAction.OpenUrl => hasTarget,
            ToastClickAction.CloseNotification => true,
            _ => false
        };
    }

    private static Avalonia.Media.Color ToAvaloniaColor(DrawingColor color) =>
        Avalonia.Media.Color.FromArgb(color.A, color.R, color.G, color.B);

    private void OnClosed(object? sender, EventArgs e)
    {
        _durationTimer.Stop();
        _fadeTimer.Stop();
        _hoverTimer.Stop();
        _previewBitmap?.Dispose();
        _previewBitmap = null;
        _config?.Dispose();
        _config = null;

        if (ReferenceEquals(_instance, this))
        {
            _instance = null;
        }
    }
}
