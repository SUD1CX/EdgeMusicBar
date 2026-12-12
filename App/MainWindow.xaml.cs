using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using WinForms = System.Windows.Forms;
using Drawing = System.Drawing;
using Point = System.Windows.Point;
using Size = System.Windows.Size;
using Button = System.Windows.Controls.Button;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Color = System.Windows.Media.Color;
using Brushes = System.Windows.Media.Brushes;

namespace EdgeMusicBar;

public partial class MainWindow : Window
{
    private const double CollapsedLong = 114;
    private const double CollapsedShort = 16;
    private const double ExpandedW = 252;
    private const double ExpandedH = 228;
    private const double SlideOpenMs = 190;
    private const double SlideCloseMs = 160;

    private const string SpotifySvg = "M12,2 A10,10 0 1 0 12,22 A10,10 0 1 0 12,2 Z M7.5,9.5 C10.8,8.5 14.3,8.8 16.9,10.3 M8.1,12.5 C10.8,11.7 13.7,12 15.9,13.3 M8.7,15.3 C10.9,14.7 13.2,14.9 14.9,15.9";
    private const string YtMusicSvg = "M12,2 A10,10 0 1 0 12,22 A10,10 0 1 0 12,2 Z M9.5,8 L16.5,12 L9.5,16 Z";
    private const string AppleSvg = "M16.3,12.6 C16.3,10.4 18.1,9.3 18.2,9.2 C17.1,7.7 15.5,7.5 15,7.4 C13.6,7.3 12.3,8.2 11.6,8.2 C10.9,8.2 9.8,7.4 8.6,7.4 C7.1,7.4 5.7,8.3 4.9,9.6 C3.3,12.3 4.5,16.4 6,18.6 C6.8,19.7 7.7,20.9 8.9,20.9 C10.1,20.8 10.5,20.1 11.9,20.1 C13.3,20.1 13.7,20.9 14.9,20.9 C16.2,20.9 16.9,19.8 17.7,18.7 C18.6,17.4 19,16.1 19,16 C18.9,16 16.3,15 16.3,12.6 Z M14,5.8 C14.6,5 15.1,3.9 14.9,2.8 C14,2.8 12.9,3.4 12.2,4.2 C11.7,4.8 11.2,5.9 11.4,7 C12.4,7.1 13.4,6.5 14,5.8 Z";

    private readonly AppSettings _settings;
    private readonly WebSocketHub _hub = new();
    private readonly DispatcherTimer _hoverOpenTimer = new() { Interval = TimeSpan.FromMilliseconds(70) };
    private readonly DispatcherTimer _hoverCloseTimer = new() { Interval = TimeSpan.FromMilliseconds(320) };
    private readonly DispatcherTimer _tickTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };

    private readonly Dictionary<string, TrackState?> _apps = new()
    {
        ["spotify"] = null,
        ["ytmusic"] = null,
        ["apple"] = null
    };

    private bool _isExpanded;
    private double _slideAmount;
    private double _animStart;
    private double _animTarget;
    private bool _isAnimating;
    private readonly Stopwatch _animWatch = new();

    private bool _isSeeking;
    private bool _isSettingVol;
    private DateTime _ignoreRemoteVolUntil = DateTime.MinValue;
    private DateTime _ignoreRemoteSeekUntil = DateTime.MinValue;
    private DateTime _lastVolSend = DateTime.MinValue;

    private bool _isDragging;
    private Drawing.Point _dragStartCursor;
    private Point _dragStartWinPos;
    private double _preMuteVolume = 0.7;
    private string _lastMarqueeTitle = "";

    private WinForms.NotifyIcon? _trayIcon;
    private Drawing.Icon? _customTrayIcon;
    private WinForms.ToolStripMenuItem? _startupMenuItem;

    public MainWindow()
    {
        InitializeComponent();
        _settings = SettingsManager.Load();

        // Keep registry in sync with saved startup preference
        if (_settings.RunOnStartup || SettingsManager.IsStartupEnabled())
        {
            _settings.RunOnStartup = true;
            SettingsManager.SetStartup(true);
            SettingsManager.Save(_settings);
        }

        HeaderAppIcon.Data = Geometry.Parse(SpotifySvg);
        AppSpotifyPath.Data = Geometry.Parse(SpotifySvg);
        AppYtPath.Data = Geometry.Parse(YtMusicSvg);
        AppApplePath.Data = Geometry.Parse(AppleSvg);

        _hoverOpenTimer.Tick += (_, _) => { _hoverOpenTimer.Stop(); SetExpanded(true); };
        _hoverCloseTimer.Tick += (_, _) => { _hoverCloseTimer.Stop(); if (!_settings.Pinned && !_isDragging) SetExpanded(false); };
        _tickTimer.Tick += TickTimer_Tick;

        _hub.StatesUpdated += OnStatesUpdated;
        SourceInitialized += MainWindow_SourceInitialized;
        Loaded += MainWindow_Loaded;
        Closing += MainWindow_Closing;

        SetupTrayIcon();
    }

    private void MainWindow_SourceInitialized(object? sender, EventArgs e)
    {
        NativeMethods.HideFromAltTab(this);
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        NativeMethods.HideFromAltTab(this);
        SetExpanded(_settings.Pinned, immediate: true);
        ApplyTheme();
        RefreshUI();
        _tickTimer.Start();

        await StartHubWithRetryAsync();
    }

    private async Task StartHubWithRetryAsync()
    {
        for (int i = 0; i < 12; i++)
        {
            try
            {
                _hub.Start();
                return;
            }
            catch
            {
                await Task.Delay(500);
            }
        }
    }

    private void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        CompositionTarget.Rendering -= OnRenderAnimation;
        _trayIcon?.Dispose();
        _customTrayIcon?.Dispose();
        _hub.Dispose();
    }

    private static Drawing.Icon CreateCustomTrayIcon()
    {
        using var bmp = new Drawing.Bitmap(32, 32);
        using var g = Drawing.Graphics.FromImage(bmp);
        g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.Clear(Drawing.Color.Transparent);

        using (var bg = new Drawing.SolidBrush(Drawing.Color.FromArgb(245, 16, 18, 24)))
            g.FillEllipse(bg, 1, 1, 30, 30);
        using (var ring = new Drawing.Pen(Drawing.Color.FromArgb(150, 255, 255, 255), 1.5f))
            g.DrawEllipse(ring, 1.5f, 1.5f, 29, 29);

        using (var bar1 = new Drawing.SolidBrush(Drawing.Color.FromArgb(29, 185, 84)))
            g.FillRectangle(bar1, 8, 13, 3, 10);
        using (var bar2 = new Drawing.SolidBrush(Drawing.Color.White))
            g.FillRectangle(bar2, 14, 8, 4, 15);
        using (var bar3 = new Drawing.SolidBrush(Drawing.Color.FromArgb(29, 185, 84)))
            g.FillRectangle(bar3, 21, 11, 3, 12);

        return Drawing.Icon.FromHandle(bmp.GetHicon());
    }

    private void SetupTrayIcon()
    {
        try
        {
            _customTrayIcon = CreateCustomTrayIcon();
            _trayIcon = new WinForms.NotifyIcon
            {
                Text = "EdgeMusicBar",
                Icon = _customTrayIcon,
                Visible = true
            };

            var menu = new WinForms.ContextMenuStrip();
            menu.Items.Add("Show / Pin Widget", null, (_, _) => Dispatcher.Invoke(() =>
            {
                _settings.Pinned = !_settings.Pinned;
                SettingsManager.Save(_settings);
                SetExpanded(_settings.Pinned);
                RefreshUI();
            }));

            var dockMenu = new WinForms.ToolStripMenuItem("Dock Edge");
            foreach (DockEdge edge in Enum.GetValues<DockEdge>())
            {
                var eCopy = edge;
                dockMenu.DropDownItems.Add(edge.ToString(), null, (_, _) => Dispatcher.Invoke(() =>
                {
                    _settings.Edge = eCopy;
                    _settings.EdgeOffsetRatio = 0.5;
                    SettingsManager.Save(_settings);
                    PositionWindow(_isExpanded || _isAnimating);
                    UpdateRegionForCurrentState();
                }));
            }
            menu.Items.Add(dockMenu);

            var themeMenu = new WinForms.ToolStripMenuItem("Theme");
            themeMenu.DropDownItems.Add("Dark", null, (_, _) => Dispatcher.Invoke(() => SetTheme(0)));
            themeMenu.DropDownItems.Add("Glass (0% Haze)", null, (_, _) => Dispatcher.Invoke(() => SetTheme(1)));
            themeMenu.DropDownItems.Add("Glass (100% Haze)", null, (_, _) => Dispatcher.Invoke(() => SetTheme(2)));
            menu.Items.Add(themeMenu);

            _startupMenuItem = new WinForms.ToolStripMenuItem("Run on Windows Startup")
            {
                Checked = _settings.RunOnStartup && SettingsManager.IsStartupEnabled(),
                CheckOnClick = true
            };
            _startupMenuItem.CheckedChanged += (_, _) =>
            {
                bool want = _startupMenuItem.Checked;
                bool ok = SettingsManager.SetStartup(want);
                _settings.RunOnStartup = want;
                SettingsManager.Save(_settings);
                _trayIcon?.ShowBalloonTip(2200, "EdgeMusicBar",
                    ok ? (want ? "Run on Startup enabled." : "Run on Startup disabled.") : "Could not update Windows Startup registry.",
                    ok ? WinForms.ToolTipIcon.Info : WinForms.ToolTipIcon.Warning);
            };
            menu.Items.Add(_startupMenuItem);

            menu.Items.Add(new WinForms.ToolStripSeparator());
            menu.Items.Add("Quit", null, (_, _) => Dispatcher.Invoke(Close));

            _trayIcon.ContextMenuStrip = menu;
            _trayIcon.DoubleClick += (_, _) => Dispatcher.Invoke(() => SetExpanded(!_isExpanded));
        }
        catch { }
    }

    private void SetTheme(int mode)
    {
        _settings.ThemeMode = mode % 3;
        SettingsManager.Save(_settings);
        ApplyTheme();
    }

    private void ApplyTheme()
    {
        bool glass = _settings.ThemeMode != 0;
        int effectiveMode = _isDragging && _settings.ThemeMode == 2 ? 1 : _settings.ThemeMode;
        NativeMethods.ApplyBackdrop(this, effectiveMode);

        RootBorder.Background = effectiveMode switch
        {
            0 => new SolidColorBrush(Color.FromArgb(244, 10, 10, 12)),
            1 => new SolidColorBrush(Color.FromArgb(62, 16, 20, 32)),
            _ => new SolidColorBrush(Color.FromArgb(2, 10, 12, 18))
        };

        RootBorder.BorderBrush = effectiveMode switch
        {
            0 => new SolidColorBrush(Color.FromArgb(48, 255, 255, 255)),
            1 => new SolidColorBrush(Color.FromArgb(135, 255, 255, 255)),
            _ => new SolidColorBrush(Color.FromArgb(115, 255, 255, 255))
        };

        ThemePath.Fill = _settings.ThemeMode switch
        {
            0 => Brushes.Transparent,
            1 => new SolidColorBrush(Color.FromArgb(120, 255, 255, 255)),
            _ => new SolidColorBrush(Color.FromRgb(130, 200, 255))
        };

        ThemeBtn.ToolTip = _settings.ThemeMode switch
        {
            0 => "Mode: Dark (click to switch)",
            1 => "Mode: Glass 0% Haze (click to switch)",
            _ => "Mode: Glass 100% Haze (click to switch)"
        };

        var active = GetActiveState();
        var accent = GetAccentBrush(_settings.ActiveApp);
        if (glass)
        {
            PlayPauseBtn.Background = new SolidColorBrush(Color.FromArgb(72, 255, 255, 255));
            PlayPauseBtn.BorderBrush = new SolidColorBrush(Color.FromArgb(135, 255, 255, 255));
            PlayPausePath.Fill = Brushes.White;
        }
        else
        {
            PlayPauseBtn.Background = Brushes.White;
            PlayPauseBtn.BorderBrush = Brushes.White;
            PlayPausePath.Fill = new SolidColorBrush(Color.FromRgb(10, 10, 12));
        }

        if (active != null && active.isPlaying)
            IdlePill.Background = accent;
        else
            IdlePill.Background = new SolidColorBrush(Color.FromArgb(200, 255, 255, 255));

        UpdateRegionForCurrentState();
    }

    private void SetExpanded(bool expand, bool immediate = false)
    {
        _isExpanded = expand;
        double target = expand ? 1.0 : 0.0;

        if (immediate)
        {
            _isAnimating = false;
            CompositionTarget.Rendering -= OnRenderAnimation;
            _slideAmount = target;
            SlideTransform.X = 0;
            SlideTransform.Y = 0;
            IdleView.Visibility = expand ? Visibility.Collapsed : Visibility.Visible;
            ExpandedView.Visibility = expand ? Visibility.Visible : Visibility.Collapsed;
            PositionWindow(expand);
            UpdateRegionForCurrentState();
            if (expand)
            {
                UpdateMarquee();
                Dispatcher.BeginInvoke(RefreshUI, DispatcherPriority.Loaded);
            }
            return;
        }

        if (expand)
        {
            IdleView.Visibility = Visibility.Collapsed;
            ExpandedView.Visibility = Visibility.Visible;
            PositionWindow(expanded: true);
        }

        _animStart = _slideAmount;
        _animTarget = target;
        _animWatch.Restart();

        if (!_isAnimating)
        {
            _isAnimating = true;
            CompositionTarget.Rendering += OnRenderAnimation;
        }
    }

    private void OnRenderAnimation(object? sender, EventArgs e)
    {
        double duration = _animTarget > _animStart ? SlideOpenMs : SlideCloseMs;
        double raw = Math.Clamp(_animWatch.Elapsed.TotalMilliseconds / duration, 0.0, 1.0);
        double eased = 1.0 - Math.Pow(1.0 - raw, 3);
        _slideAmount = _animStart + (_animTarget - _animStart) * eased;

        ApplySlideOffset(_slideAmount);
        UpdateRegionForCurrentState();

        if (raw >= 1.0)
        {
            _isAnimating = false;
            CompositionTarget.Rendering -= OnRenderAnimation;
            _slideAmount = _animTarget;
            SlideTransform.X = 0;
            SlideTransform.Y = 0;

            if (_animTarget <= 0.01)
            {
                ExpandedView.Visibility = Visibility.Collapsed;
                IdleView.Visibility = Visibility.Visible;
                PositionWindow(expanded: false);
            }
            else
            {
                RefreshUI();
                UpdateMarquee();
            }
            UpdateRegionForCurrentState();
        }
    }

    private void ApplySlideOffset(double s)
    {
        double off = 1.0 - s;
        switch (_settings.Edge)
        {
            case DockEdge.Top:
                SlideTransform.X = 0;
                SlideTransform.Y = -off * (ExpandedH - CollapsedShort);
                break;
            case DockEdge.Bottom:
                SlideTransform.X = 0;
                SlideTransform.Y = off * (ExpandedH - CollapsedShort);
                break;
            case DockEdge.Left:
                SlideTransform.X = -off * (ExpandedW - CollapsedShort);
                SlideTransform.Y = 0;
                break;
            case DockEdge.Right:
                SlideTransform.X = off * (ExpandedW - CollapsedShort);
                SlideTransform.Y = 0;
                break;
        }
    }

    private void UpdateRegionForCurrentState()
    {
        if (!IsLoaded) return;
        if (!_isExpanded && !_isAnimating)
        {
            NativeMethods.SetRoundedRegion(this, 0, 0, Width, Height, 8);
            return;
        }

        double l = Math.Max(0, SlideTransform.X);
        double t = Math.Max(0, SlideTransform.Y);
        double r = Math.Min(ExpandedW, ExpandedW + SlideTransform.X);
        double b = Math.Min(ExpandedH, ExpandedH + SlideTransform.Y);
        if (r - l < 8) r = l + 8;
        if (b - t < 8) b = t + 8;
        NativeMethods.SetRoundedRegion(this, l, t, r, b, 8);
    }

    private void UpdateIdleHandleOrientation()
    {
        bool vert = _settings.Edge == DockEdge.Left || _settings.Edge == DockEdge.Right;
        IdlePill.Width = vert ? 4 : 48;
        IdlePill.Height = vert ? 48 : 4;
    }

    private WinForms.Screen GetTargetScreen()
    {
        var screens = WinForms.Screen.AllScreens;
        int idx = Math.Clamp(_settings.MonitorIndex, 0, screens.Length - 1);
        return screens[idx];
    }

    private void PositionWindow(bool expanded)
    {
        UpdateIdleHandleOrientation();

        var scr = GetTargetScreen();
        var bounds = scr.Bounds;

        var source = PresentationSource.FromVisual(this);
        double scaleX = source?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
        double scaleY = source?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;

        double sLeft = bounds.Left * scaleX;
        double sTop = bounds.Top * scaleY;
        double sW = bounds.Width * scaleX;
        double sH = bounds.Height * scaleY;

        bool vert = _settings.Edge == DockEdge.Left || _settings.Edge == DockEdge.Right;
        double w = expanded ? ExpandedW : (vert ? CollapsedShort : CollapsedLong);
        double h = expanded ? ExpandedH : (vert ? CollapsedLong : CollapsedShort);

        Width = w;
        Height = h;

        double t = Math.Clamp(_settings.EdgeOffsetRatio, 0.0, 1.0);
        switch (_settings.Edge)
        {
            case DockEdge.Top:
                Left = sLeft + t * Math.Max(0, sW - w);
                Top = sTop;
                break;
            case DockEdge.Bottom:
                Left = sLeft + t * Math.Max(0, sW - w);
                Top = sTop + sH - h;
                break;
            case DockEdge.Left:
                Left = sLeft;
                Top = sTop + t * Math.Max(0, sH - h);
                break;
            case DockEdge.Right:
                Left = sLeft + sW - w;
                Top = sTop + t * Math.Max(0, sH - h);
                break;
        }
    }

    private void Window_MouseEnter(object sender, MouseEventArgs e)
    {
        _hoverCloseTimer.Stop();
        if (_isDragging) return;
        if (_isAnimating && _animTarget < 0.5)
        {
            SetExpanded(true);
            return;
        }
        if (!_isExpanded) _hoverOpenTimer.Start();
    }

    private void Window_MouseLeave(object sender, MouseEventArgs e)
    {
        _hoverOpenTimer.Stop();
        if (_isExpanded && !_settings.Pinned && !_isDragging) _hoverCloseTimer.Start();
    }

    private void DragHandle_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) return;
        _isDragging = true;
        _hoverOpenTimer.Stop();
        _hoverCloseTimer.Stop();
        _dragStartCursor = WinForms.Cursor.Position;
        _dragStartWinPos = new Point(Left, Top);
        ApplyTheme();
        ((UIElement)sender).CaptureMouse();
    }

    private void DragHandle_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDragging) return;
        var cur = WinForms.Cursor.Position;
        var source = PresentationSource.FromVisual(this);
        double scaleX = source?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
        double scaleY = source?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;

        Left = _dragStartWinPos.X + (cur.X - _dragStartCursor.X) * scaleX;
        Top = _dragStartWinPos.Y + (cur.Y - _dragStartCursor.Y) * scaleY;
    }

    private void DragHandle_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDragging) return;
        _isDragging = false;
        ((UIElement)sender).ReleaseMouseCapture();

        var cur = WinForms.Cursor.Position;
        var scr = WinForms.Screen.FromPoint(cur);
        var all = WinForms.Screen.AllScreens;
        _settings.MonitorIndex = Math.Max(0, Array.IndexOf(all, scr));

        var source = PresentationSource.FromVisual(this);
        double scaleX = source?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
        double scaleY = source?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;

        double sLeft = scr.Bounds.Left * scaleX;
        double sTop = scr.Bounds.Top * scaleY;
        double sW = scr.Bounds.Width * scaleX;
        double sH = scr.Bounds.Height * scaleY;

        double cx = Left + Width / 2;
        double cy = Top + Height / 2;

        double dTop = Math.Abs(cy - sTop);
        double dBottom = Math.Abs((sTop + sH) - cy);
        double dLeft = Math.Abs(cx - sLeft);
        double dRight = Math.Abs((sLeft + sW) - cx);

        double min = Math.Min(Math.Min(dTop, dBottom), Math.Min(dLeft, dRight));
        if (min == dTop) _settings.Edge = DockEdge.Top;
        else if (min == dBottom) _settings.Edge = DockEdge.Bottom;
        else if (min == dLeft) _settings.Edge = DockEdge.Left;
        else _settings.Edge = DockEdge.Right;

        if (_settings.Edge == DockEdge.Top || _settings.Edge == DockEdge.Bottom)
            _settings.EdgeOffsetRatio = Math.Clamp((Left - sLeft) / Math.Max(1, sW - Width), 0, 1);
        else
            _settings.EdgeOffsetRatio = Math.Clamp((Top - sTop) / Math.Max(1, sH - Height), 0, 1);

        SettingsManager.Save(_settings);
        PositionWindow(_isExpanded || _isAnimating);
        ApplyTheme();
    }

    private void OnStatesUpdated(Dictionary<string, TrackState?> updated)
    {
        Dispatcher.Invoke(() =>
        {
            var prevActive = _apps.GetValueOrDefault(_settings.ActiveApp);
            foreach (var kv in updated)
            {
                var next = kv.Value;
                if (next != null && kv.Key == _settings.ActiveApp && prevActive != null)
                {
                    if (_isSettingVol || DateTime.UtcNow < _ignoreRemoteVolUntil)
                        next.volume = prevActive.volume;
                    if (_isSeeking || DateTime.UtcNow < _ignoreRemoteSeekUntil)
                        next.position = prevActive.position;
                }
                _apps[kv.Key] = next;
            }

            if (_apps.GetValueOrDefault(_settings.ActiveApp) == null)
            {
                var playing = _apps.FirstOrDefault(x => x.Value != null && x.Value.isPlaying).Key;
                var open = _apps.FirstOrDefault(x => x.Value != null).Key;
                if (playing != null) _settings.ActiveApp = playing;
                else if (open != null) _settings.ActiveApp = open;
            }
            RefreshUI();
        });
    }

    private void TickTimer_Tick(object? sender, EventArgs e)
    {
        var active = GetActiveState();
        if (active != null && active.isPlaying && active.duration > 0 && !_isSeeking && DateTime.UtcNow >= _ignoreRemoteSeekUntil)
        {
            active.position = Math.Min(active.duration, active.position + 0.5);
            UpdateProgressOnly(active);
        }
    }

    private TrackState? GetActiveState() => _apps.GetValueOrDefault(_settings.ActiveApp);

    private SolidColorBrush GetAccentBrush(string app) => app switch
    {
        "ytmusic" => new SolidColorBrush(Color.FromRgb(255, 75, 75)),
        "apple" => new SolidColorBrush(Color.FromRgb(250, 74, 99)),
        _ => new SolidColorBrush(Color.FromRgb(29, 185, 84))
    };

    private void RefreshUI()
    {
        var active = GetActiveState();
        var accent = GetAccentBrush(_settings.ActiveApp);

        HeaderAppIcon.Data = Geometry.Parse(_settings.ActiveApp switch
        {
            "ytmusic" => YtMusicSvg,
            "apple" => AppleSvg,
            _ => SpotifySvg
        });
        HeaderAppIcon.Fill = accent;
        SeekFill.Background = accent;
        VolFill.Background = accent;

        if (active != null)
        {
            TitleText.Text = string.IsNullOrWhiteSpace(active.title) ? "Ready" : active.title;
            ArtistText.Text = string.IsNullOrWhiteSpace(active.artist) ? "" : active.artist;
            PlayPausePath.Data = Geometry.Parse(active.isPlaying
                ? "M 4,2 H 7 V 14 H 4 Z M 10,2 H 13 V 14 H 10 Z"
                : "M 4,2 L 13,8 L 4,14 Z");

            string shuf = (active.shuffle ?? "off").ToLowerInvariant();
            ShufflePath.Stroke = shuf != "off" ? accent : Brushes.White;
            ShuffleSmartBadge.Foreground = accent;
            ShuffleSmartBadge.Visibility = shuf == "smart" ? Visibility.Visible : Visibility.Collapsed;

            string rep = (active.repeat ?? "off").ToLowerInvariant();
            RepeatPath.Stroke = rep != "off" ? accent : Brushes.White;
            RepeatOneBadge.Foreground = accent;
            RepeatOneBadge.Visibility = rep == "one" ? Visibility.Visible : Visibility.Collapsed;

            if (!_isSeeking) UpdateProgressOnly(active);
            if (!_isSettingVol) UpdateVolumeOnly(active.volume);
        }
        else
        {
            TitleText.Text = "No PWA Open";
            ArtistText.Text = "Click an icon below to launch";
            PlayPausePath.Data = Geometry.Parse("M 4,2 L 13,8 L 4,14 Z");
            ShufflePath.Stroke = Brushes.White;
            ShuffleSmartBadge.Visibility = Visibility.Collapsed;
            RepeatPath.Stroke = Brushes.White;
            RepeatOneBadge.Visibility = Visibility.Collapsed;
            SeekFill.Width = 0;
            TimeCur.Text = "0:00";
            TimeDur.Text = "0:00";
        }

        PinPath.Stroke = _settings.Pinned ? accent : Brushes.White;
        PinPath.Fill = _settings.Pinned ? accent : Brushes.Transparent;

        UpdateAppBtn(AppSpotifyBtn, "spotify");
        UpdateAppBtn(AppYtBtn, "ytmusic");
        UpdateAppBtn(AppAppleBtn, "apple");

        ApplyTheme();
        UpdateMarquee();
    }

    private void UpdateAppBtn(Button btn, string app)
    {
        bool open = _apps[app] != null;
        bool cur = _settings.ActiveApp == app;
        btn.Opacity = open ? 1.0 : 0.38;
        btn.BorderBrush = cur ? GetAccentBrush(app) : Brushes.Transparent;
    }

    private void UpdateProgressOnly(TrackState s)
    {
        double w = SeekHit.ActualWidth > 0 ? SeekHit.ActualWidth : 222;
        double ratio = s.duration > 0 ? Math.Clamp(s.position / s.duration, 0, 1) : 0;
        SeekFill.Width = ratio * w;
        TimeCur.Text = FormatTime(s.position);
        TimeDur.Text = FormatTime(s.duration);
    }

    private void UpdateVolumeOnly(double vol)
    {
        double vw = VolHit.ActualWidth > 0 ? VolHit.ActualWidth : 196;
        double clamped = Math.Clamp(vol, 0, 1);
        VolFill.Width = clamped * vw;
        VolIconPath.Data = Geometry.Parse(clamped <= 0.01
            ? "M1,6 H4 L8,2 V14 L4,10 H1 Z M11,5 L15,11 M15,5 L11,11"
            : "M1,6 H4 L8,2 V14 L4,10 H1 Z M11,5 C12.5,6.5 12.5,9.5 11,11");
    }

    private static string FormatTime(double sec)
    {
        if (double.IsNaN(sec) || sec < 0) sec = 0;
        var ts = TimeSpan.FromSeconds(sec);
        return ts.TotalHours >= 1
            ? $"{(int)ts.TotalHours}:{ts.Minutes:D2}:{ts.Seconds:D2}"
            : $"{ts.Minutes}:{ts.Seconds:D2}";
    }

    private void UpdateMarquee()
    {
        if (!_isExpanded) return;
        string text = TitleText.Text ?? "";
        if (text == _lastMarqueeTitle && TitleText.RenderTransform is TranslateTransform) return;
        _lastMarqueeTitle = text;

        TitleText.BeginAnimation(TranslateTransform.XProperty, null);
        var tt = new TranslateTransform(0, 0);
        TitleText.RenderTransform = tt;

        TitleText.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double textW = TitleText.DesiredSize.Width;
        double boxW = TitleClip.ActualWidth > 0 ? TitleClip.ActualWidth : 130;

        if (textW > boxW + 4)
        {
            double overflow = textW - boxW + 10;
            var anim = new DoubleAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever };
            anim.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            anim.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(1.2))));
            anim.KeyFrames.Add(new LinearDoubleKeyFrame(-overflow, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(1.2 + overflow / 28.0))));
            anim.KeyFrames.Add(new LinearDoubleKeyFrame(-overflow, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(2.4 + overflow / 28.0))));
            anim.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(2.8 + overflow / 28.0))));
            tt.BeginAnimation(TranslateTransform.XProperty, anim);
        }
    }

    private void CycleBtn_Click(object sender, RoutedEventArgs e)
    {
        var openApps = new[] { "spotify", "ytmusic", "apple" }.Where(a => _apps[a] != null).ToList();
        if (openApps.Count == 0) return;
        int idx = openApps.IndexOf(_settings.ActiveApp);
        _settings.ActiveApp = openApps[(idx + 1) % openApps.Count];
        SettingsManager.Save(_settings);
        RefreshUI();
    }

    private void PinBtn_Click(object sender, RoutedEventArgs e)
    {
        _settings.Pinned = !_settings.Pinned;
        SettingsManager.Save(_settings);
        RefreshUI();
    }

    private async void PlayPauseBtn_Click(object sender, RoutedEventArgs e) => await _hub.SendCommandAsync(_settings.ActiveApp, "playPause");
    private async void PrevBtn_Click(object sender, RoutedEventArgs e) => await _hub.SendCommandAsync(_settings.ActiveApp, "prev");
    private async void NextBtn_Click(object sender, RoutedEventArgs e) => await _hub.SendCommandAsync(_settings.ActiveApp, "next");
    private async void ShuffleBtn_Click(object sender, RoutedEventArgs e) => await _hub.SendCommandAsync(_settings.ActiveApp, "toggleShuffle");
    private async void RepeatBtn_Click(object sender, RoutedEventArgs e) => await _hub.SendCommandAsync(_settings.ActiveApp, "toggleRepeat");

    private void ThemeBtn_Click(object sender, RoutedEventArgs e) => SetTheme((_settings.ThemeMode + 1) % 3);

    private void AppBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string app) return;
        _settings.ActiveApp = app;
        SettingsManager.Save(_settings);

        if (_apps[app] == null) PwaLauncher.Launch(app);
        RefreshUI();
    }

    private async void AppBtn_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string app) return;
        if (_apps[app] != null) await _hub.SendCommandAsync(app, "focus");
    }

    private async void MuteBtn_Click(object sender, RoutedEventArgs e)
    {
        var s = GetActiveState();
        if (s == null) return;
        _ignoreRemoteVolUntil = DateTime.UtcNow.AddMilliseconds(700);
        if (s.volume > 0.01)
        {
            _preMuteVolume = s.volume;
            s.volume = 0;
            UpdateVolumeOnly(0);
            await _hub.SendCommandAsync(_settings.ActiveApp, "setVolume", 0);
        }
        else
        {
            double target = _preMuteVolume > 0.05 ? _preMuteVolume : 0.7;
            s.volume = target;
            UpdateVolumeOnly(target);
            await _hub.SendCommandAsync(_settings.ActiveApp, "setVolume", target);
        }
    }

    private async void VolumeArea_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        var s = GetActiveState();
        if (s == null) return;
        _ignoreRemoteVolUntil = DateTime.UtcNow.AddMilliseconds(700);
        double next = Math.Clamp(s.volume + (e.Delta > 0 ? 0.05 : -0.05), 0, 1);
        s.volume = next;
        UpdateVolumeOnly(next);
        await _hub.SendCommandAsync(_settings.ActiveApp, "setVolume", next);
    }

    private void SeekHit_MouseDown(object sender, MouseButtonEventArgs e)
    {
        _isSeeking = true;
        SeekHit.CaptureMouse();
        PreviewSeek(e.GetPosition(SeekHit).X);
    }

    private void SeekHit_MouseMove(object sender, MouseEventArgs e)
    {
        if (_isSeeking) PreviewSeek(e.GetPosition(SeekHit).X);
    }

    private async void SeekHit_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isSeeking) return;
        _isSeeking = false;
        SeekHit.ReleaseMouseCapture();
        var s = GetActiveState();
        if (s != null && s.duration > 0)
        {
            _ignoreRemoteSeekUntil = DateTime.UtcNow.AddMilliseconds(700);
            double ratio = Math.Clamp(e.GetPosition(SeekHit).X / Math.Max(1, SeekHit.ActualWidth), 0, 1);
            s.position = ratio * s.duration;
            UpdateProgressOnly(s);
            await _hub.SendCommandAsync(_settings.ActiveApp, "seek", s.position);
        }
    }

    private void PreviewSeek(double x)
    {
        var s = GetActiveState();
        if (s == null || s.duration <= 0) return;
        double ratio = Math.Clamp(x / Math.Max(1, SeekHit.ActualWidth), 0, 1);
        SeekFill.Width = ratio * SeekHit.ActualWidth;
        TimeCur.Text = FormatTime(ratio * s.duration);
    }

    private void VolHit_MouseDown(object sender, MouseButtonEventArgs e)
    {
        _isSettingVol = true;
        VolHit.CaptureMouse();
        ApplyVolFromX(e.GetPosition(VolHit).X, sendNow: true);
    }

    private void VolHit_MouseMove(object sender, MouseEventArgs e)
    {
        if (_isSettingVol)
        {
            bool throttleElapsed = (DateTime.UtcNow - _lastVolSend).TotalMilliseconds >= 45;
            ApplyVolFromX(e.GetPosition(VolHit).X, sendNow: throttleElapsed);
        }
    }

    private void VolHit_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isSettingVol) return;
        _isSettingVol = false;
        VolHit.ReleaseMouseCapture();
        ApplyVolFromX(e.GetPosition(VolHit).X, sendNow: true);
    }

    private async void ApplyVolFromX(double x, bool sendNow)
    {
        double vw = Math.Max(1, VolHit.ActualWidth);
        double ratio = Math.Clamp(x / vw, 0, 1);
        _ignoreRemoteVolUntil = DateTime.UtcNow.AddMilliseconds(700);
        UpdateVolumeOnly(ratio);

        var s = GetActiveState();
        if (s != null) s.volume = ratio;

        if (sendNow)
        {
            _lastVolSend = DateTime.UtcNow;
            await _hub.SendCommandAsync(_settings.ActiveApp, "setVolume", ratio);
        }
    }
}