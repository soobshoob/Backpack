using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Backpack.Visual.Settings;
using Backpack.Visual.Windows;

namespace Backpack.Visual.Mouse;

/// <summary>Касание для показа: номер (уникален среди одновременных) и точка в физических пикселях рабочего стола.</summary>
public readonly record struct TouchSpot(uint Id, int X, int Y);

/// <summary>Круг касания: заливка и контур; центр — <see cref="Origin"/> внутри элемента. Используется окнами касаний и превью.</summary>
public sealed class TouchPointVisual : Canvas
{
    private readonly ScaleTransform _scale = new(1, 1);
    private TouchSettings? _settings;

    public TouchPointVisual()
    {
        IsHitTestVisible = false;
        Focusable = false;
    }

    /// <summary>Центр круга внутри элемента (DIP).</summary>
    public Point Origin { get; private set; }

    /// <summary>Текущий масштаб круга (анимация нажатия и отпуска); размер элемента не меняется.</summary>
    public double Scale
    {
        get => _scale.ScaleX;
        set
        {
            double v = Math.Max(0, value);
            if (_scale.ScaleX != v)
            {
                _scale.ScaleX = v;
                _scale.ScaleY = v;
            }
        }
    }

    public void Apply(TouchSettings s)
    {
        if (s == _settings && Children.Count > 0)
        {
            return;
        }

        _settings = s;
        Children.Clear();
        double d = s.Size;

        // Место под наибольший масштаб: окно не меняет размер во время анимации.
        double box = (d * Math.Max(1, Math.Max(s.ZoomFactor, s.ReleaseZoom))) + 4;
        Width = box;
        Height = box;
        Origin = new Point(box / 2, box / 2);
        var circle = new Ellipse
        {
            Width = d,
            Height = d,
            Fill = s.Fill.ToFrozenBrush(),
            Stroke = s.OutlineWidth > 0 ? s.Outline.ToFrozenBrush() : null,
            StrokeThickness = Math.Min(s.OutlineWidth, d / 2),
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = _scale,
        };
        SetLeft(circle, Origin.X - (d / 2));
        SetTop(circle, Origin.Y - (d / 2));
        Children.Add(circle);
    }
}

/// <summary>Окно одного касания: no-activate, click-through — касания и щелчки проходят сквозь него.</summary>
public sealed class TouchPointWindow : NoActivateWindow
{
    public TouchPointWindow()
    {
        Title = "Backpack — касание";
        SizeToContent = SizeToContent.WidthAndHeight;
        Left = -32000;
        Top = -32000;
        Content = Visual;
    }

    public TouchPointVisual Visual { get; } = new();
}

/// <summary>
/// Показ касаний сенсорного экрана (мультитач): под каждым пальцем — круг в собственном окне, которое двигается
/// <c>SetWindowPos</c> без активации (как окно мыши у курсора). Пока режим включён, таймер ~60 Гц читает текущие касания
/// у источника; при нажатии и отпуске круг масштабируется и/или гаснет (<see cref="Animate"/>). Пока защита конфиденциальности закрыта
/// (<paramref name="allowed"/> = false) круги скрыты сразу, без затухания: касания экранной клавиатуры в поле пароля не видны.
/// Положение касаний не сохраняется.
/// </summary>
public sealed partial class TouchPointsController : IDisposable
{
    /// <summary>Больше окон не создаётся; лишние касания не показываются.</summary>
    public const int MaxWindows = 20;

    private readonly Func<IReadOnlyList<TouchSpot>> _contacts;
    private readonly Func<bool> _allowed;
    private readonly DispatcherTimer _timer;
    private readonly Dictionary<uint, Spot> _shown = new();
    private readonly Stack<TouchPointWindow> _pool = new();
    private readonly List<TouchPointWindow> _all = new();
    private TouchSettings _settings = TouchSettings.Default;
    private bool _suppressed;
    private bool _disposed;

    public TouchPointsController(Func<IReadOnlyList<TouchSpot>> contacts, Func<bool>? allowed = null)
    {
        _contacts = contacts;
        _allowed = allowed ?? (() => true);
        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = MouseCursorController.Interval };
        _timer.Tick += (_, _) => Tick();
    }

    /// <summary>Изменилось, нужен ли источник касаний (включение или выключение показа).</summary>
    public event Action<bool>? ActiveChanged;

    public bool IsRunning => _timer.IsEnabled;

    /// <summary>Сколько кругов сейчас на экране (включая гаснущие).</summary>
    public int Shown => _shown.Count;

    public long Moves { get; private set; }

    /// <summary>Только для тестов: окна не выводятся на экран.</summary>
    internal bool ShowOnScreen { get; set; } = true;

    public IEnumerable<nint> WindowHandles => _all.Select(w => w.Hwnd).Where(h => h != 0);

    /// <summary>Отображение скрыто командой «показать/скрыть» (вместе с мышью у курсора).</summary>
    public bool Suppressed
    {
        get => _suppressed;
        set
        {
            if (_suppressed != value)
            {
                _suppressed = value;
                Apply(_settings);
            }
        }
    }

    public void Apply(TouchSettings settings)
    {
        if (_disposed)
        {
            return;
        }

        bool wasRunning = _timer.IsEnabled;
        _settings = settings.Sanitized();
        foreach (var w in _all)
        {
            w.Visual.Apply(_settings);
        }

        if (_settings.Enabled && !_suppressed)
        {
            _timer.Start();
            Tick();
        }
        else
        {
            _timer.Stop();
            HideAll();
        }

        if (wasRunning != _timer.IsEnabled)
        {
            ActiveChanged?.Invoke(_timer.IsEnabled);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _timer.Stop();
        HideAll();
        foreach (var w in _all)
        {
            w.Close();
        }

        _all.Clear();
        _pool.Clear();
    }

    /// <summary>Один шаг: новые и сдвинутые касания, затухание отпущенных. Внутренний для тестов.</summary>
    internal void Tick()
    {
        if (_disposed)
        {
            return;
        }

        long now = Environment.TickCount64;
        if (!_allowed())
        {
            HideAll();
            return;
        }

        var current = _contacts();
        foreach (var c in current)
        {
            if (!_shown.TryGetValue(c.Id, out var spot))
            {
                if (_shown.Count >= MaxWindows || Rent() is not { } w)
                {
                    continue;
                }

                spot = new Spot(w) { PressedAt = now };
                _shown[c.Id] = spot;
            }
            else if (spot.ReleasedAt is not null)
            {
                spot.PressedAt = now; // тот же палец снова коснулся, пока круг исчезал, — новое нажатие
                spot.ReleasedAt = null;
            }

            var a = Animate(_settings, spot.PressedAt, null, 1, now);
            spot.Window.Visual.Scale = a.Scale;
            spot.Window.Opacity = 1;
            Place(spot, c.X, c.Y);
        }

        foreach (var (id, spot) in _shown.ToList())
        {
            if (current.Any(c => c.Id == id))
            {
                continue;
            }

            if (spot.ReleasedAt is null)
            {
                spot.ReleasedAt = now;
                spot.ReleaseFrom = spot.Window.Visual.Scale; // нажатие могло не доиграть
            }

            var a = Animate(_settings, spot.PressedAt, spot.ReleasedAt, spot.ReleaseFrom, now);
            if (a.Done)
            {
                Return(spot);
                _shown.Remove(id);
            }
            else
            {
                spot.Window.Visual.Scale = a.Scale;
                spot.Window.Opacity = a.Opacity;
            }
        }
    }

    /// <summary>
    /// Состояние круга в момент <paramref name="now"/> (мс). Нажатие: масштаб от <see cref="TouchSettings.ZoomFactor"/> к 1 за
    /// <see cref="TouchSettings.ZoomMs"/>. Отпуск (<paramref name="releasedAt"/>): затухание за <see cref="TouchSettings.FadeMs"/>
    /// и/или масштаб от <paramref name="releaseFrom"/> к <see cref="TouchSettings.ReleaseZoom"/> за <see cref="TouchSettings.ReleaseZoomMs"/> — по
    /// <see cref="TouchSettings.Release"/>; круг убирается, когда закончились обе включённые анимации.
    /// </summary>
    internal static (double Scale, double Opacity, bool Done) Animate(TouchSettings s, long pressedAt, long? releasedAt, double releaseFrom, long now)
    {
        if (releasedAt is not long released)
        {
            double factor = s.ZoomFactor;
            double tp = s.ZoomMs <= 0 ? 1 : Math.Clamp((now - pressedAt) / (double)s.ZoomMs, 0, 1);
            return (factor + ((1 - factor) * EaseOut(tp)), 1, false);
        }

        double e = now - released;
        int fade = s.ReleaseFades ? s.FadeMs : 0;
        int zoom = s.ReleaseZooms ? s.ReleaseZoomMs : 0;
        double target = s.ReleaseZoom;
        if (e >= Math.Max(fade, zoom))
        {
            return (s.ReleaseZooms ? target : releaseFrom, 0, true);
        }

        double opacity = fade > 0 ? 1 - Math.Clamp(e / fade, 0, 1) : 1;
        double scale = zoom > 0 ? releaseFrom + ((target - releaseFrom) * EaseOut(Math.Clamp(e / zoom, 0, 1))) : releaseFrom;
        return (scale, opacity, false);
    }

    private static double EaseOut(double t) => 1 - Math.Pow(1 - t, 3);

    private void Place(Spot spot, int x, int y)
    {
        var w = spot.Window;
        if (w.Hwnd == 0)
        {
            return;
        }

        double scale = MouseCursorController.DpiScaleAt(x, y);
        var o = w.Visual.Origin;
        int left = x - (int)Math.Round(o.X * scale);
        int top = y - (int)Math.Round(o.Y * scale);
        // Сравнение с настоящим положением окна, а не с запомненным: WPF после первого показа может вернуть окно на
        // Left/Top (за экран), и неподвижный палец остался бы без круга.
        if (spot.Last == (left, top) && GetWindowRect(w.Hwnd, out var r) && r.Left == left && r.Top == top)
        {
            return;
        }

        spot.Last = (left, top);
        Moves++;
        SetWindowPos(w.Hwnd, -1 /* HWND_TOPMOST */, left, top, 0, 0, SwpNoSize | SwpNoActivate | SwpNoOwnerZOrder);
    }

    private TouchPointWindow? Rent()
    {
        if (!_pool.TryPop(out var w))
        {
            if (_all.Count >= MaxWindows)
            {
                return null;
            }

            w = new TouchPointWindow();
            w.Visual.Apply(_settings);
            _all.Add(w);
        }

        if (ShowOnScreen && !w.IsVisible)
        {
            w.Show();
        }
        else if (!ShowOnScreen)
        {
            new System.Windows.Interop.WindowInteropHelper(w).EnsureHandle();
        }

        return w;
    }

    private void Return(Spot spot)
    {
        spot.Window.Hide();
        spot.Window.Opacity = 1;
        spot.Window.Visual.Scale = 1;
        if (spot.Window.Hwnd != 0)
        {
            // За пределы экрана: при следующем показе окно не мелькнёт на прежнем месте.
            SetWindowPos(spot.Window.Hwnd, 0, -32000, -32000, 0, 0, SwpNoSize | SwpNoActivate | SwpNoZOrder);
        }

        _pool.Push(spot.Window);
    }

    private void HideAll()
    {
        foreach (var spot in _shown.Values)
        {
            Return(spot);
        }

        _shown.Clear();
    }

    private sealed class Spot(TouchPointWindow window)
    {
        public TouchPointWindow Window { get; } = window;

        public long PressedAt { get; set; }

        public long? ReleasedAt { get; set; }

        public double ReleaseFrom { get; set; } = 1;

        public (int X, int Y)? Last { get; set; }
    }

    private const uint SwpNoSize = 0x0001, SwpNoZOrder = 0x0004, SwpNoActivate = 0x0010, SwpNoOwnerZOrder = 0x0200;

    [StructLayout(LayoutKind.Sequential)]
    private struct WinRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowRect(nint hwnd, out WinRect rect);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(nint hwnd, nint after, int x, int y, int cx, int cy, uint flags);
}
