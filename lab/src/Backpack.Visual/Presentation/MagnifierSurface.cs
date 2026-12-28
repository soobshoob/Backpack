using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Backpack.Visual.Windows;

namespace Backpack.Visual.Presentation;

/// <summary>Форма окна вывода увеличения.</summary>
public enum MagnifierShape { RoundedRect, Ellipse }

/// <summary>Оформление рамки окна вывода (DIP монитора окна; цвет — #RRGGBB / #AARRGGBB).</summary>
public sealed record MagnifierFrameStyle(double Radius, double BorderWidth, string BorderColor, bool Shadow, bool Glow, bool Crosshair, string? Label = null)
{
    public static MagnifierFrameStyle Default { get; } = new(16, 2, Backpack.Sdk.ToolDefaults.BorderColor, true, false, false);
}

/// <summary>
/// Общий движок живого увеличения (Phase 4C). Две независимые величины:
/// <list type="bullet">
/// <item><see cref="SourceRect"/> — прямоугольник рабочего стола (физические пиксели), который показывается;</item>
/// <item><see cref="OutputRect"/> — окно вывода (физические пиксели), где показывается увеличение.</item>
/// </list>
/// Увеличение = размер вывода / размер источника (по ширине). Перемещение окна вывода не меняет источник и наоборот.
/// Окно-хозяин — Win32, layered, click-through (WS_EX_TRANSPARENT), no-activate, topmost; клики проходят к окну под ним
/// без преобразования координат. Собственные окна исключены из источника (<c>MagSetWindowFilterList</c>) — без
/// рекурсии. Курсор Magnification API в изображение не добавляет (нет «второго курсора»). Обновление — таймер ~60 Гц
/// только пока поверхность открыта; при недоступном источнике изображение скрывается (устаревший кадр не выдаётся за живой).
/// </summary>
public sealed class MagnifierSurface : IDisposable
{
    private const string HostClass = "Backpack.MagnifierHost";
    private const uint WsPopup = 0x80000000, WsChild = 0x40000000, WsVisible = 0x10000000, WsClipChildren = 0x02000000;
    private static bool s_classRegistered;
    private static int s_open;

    private readonly Func<IEnumerable<nint>> _exclude;
    private readonly DispatcherTimer _refresh;
    private MagnifierFrame? _frame;
    private MagnifierShape _shape;
    private MagnifierFrameStyle _style;
    private double _scale = 1;
    private nint _host;
    private nint _magnifier;
    private bool _magInit;
    private bool _disposed;
    private double _appliedZoom;
    private int _hostW;
    private int _hostH;
    private bool _interactive;
    private long _lastRefresh;
    private bool _captureMode;
    private ScreenGrab? _grab;

    public MagnifierSurface(MagnifierShape shape, MagnifierFrameStyle style, Func<IEnumerable<nint>> exclude)
    {
        _shape = shape;
        _style = style;
        _exclude = exclude;
        _refresh = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
        _refresh.Tick += (_, _) => Tick?.Invoke();
        _refresh.Tick += (_, _) =>
        {
            // Кадр только что нарисован изменением геометрии (перетаскивание) — второй в том же кадре не нужен.
            if (System.Diagnostics.Stopwatch.GetElapsedTime(_lastRefresh).TotalMilliseconds >= 8)
            {
                Refresh();
            }
        };
    }

    /// <summary>Каждый кадр перед обновлением изображения (следование за курсором, анимации).</summary>
    public event Action? Tick;

    public LensStatus Status { get; private set; } = LensStatus.Closed;

    public PixelRect SourceRect { get; private set; }

    public PixelRect OutputRect { get; private set; }

    public double Zoom => SourceRect.Width > 0 ? (double)OutputRect.Width / SourceRect.Width : 1;

    public long Frames { get; private set; }

    public long SourceFailures { get; private set; }

    public nint HostHandle => _host;

    public nint FrameHandle => _frame?.Hwnd ?? 0;

    public bool IsOpen => _host != 0;

    /// <summary>
    /// Идёт перетаскивание (изменение размера или перемещение ручкой). Изменение размера окна лупы Magnification API стоит
    /// ~10 мс (новые поверхности элемента лупы), поэтому на время перетаскивания окно-хозяин и лупа растут шагами с запасом
    /// (<see cref="LayeredWindowSize.Step"/>), а видимую форму точно задаёт регион окна. По окончании размер снова точный —
    /// в простое лупа не рисует лишнего.
    /// </summary>
    public bool Interactive
    {
        get => _interactive;
        set
        {
            if (_interactive == value)
            {
                return;
            }

            _interactive = value;
            if (!value && _host != 0 && !_captureMode)
            {
                PlaceHost(OutputRect);
                Refresh();
            }
        }
    }

    /// <summary>Размер окна-хозяина и лупы (физические пиксели; в перетаскивании — с запасом).</summary>
    public (int Width, int Height) HostSize => (_hostW, _hostH);

    /// <summary>
    /// Изображение выводит сама рамка (кадр источника, <see cref="ScreenGrab"/>), а окно лупы скрыто. Включается, когда окно
    /// вывода на мониторе с DPI, отличным от системного: там элемент Magnification API не выводит изображение (без увеличения,
    /// после перемещения окна — чёрный кадр; проверено на мониторе 125 % при системных 150 %).
    /// </summary>
    public bool CaptureMode => _captureMode;

    /// <summary>Последний кадр собственного вывода (проверки); null — выводит окно лупы.</summary>
    public BitmapSource? CapturedFrame => _captureMode ? _grab?.Frame : null;

    /// <summary>Окно рамки исключено из захвата экрана (собственный вывод, источник под линзой).</summary>
    public bool FrameExcludedFromCapture => _frame?.ExcludedFromCapture == true;

    /// <summary>Подмена выбора режима (тесты): true — собственный вывод.</summary>
    public static Func<PixelRect, bool>? CaptureModeOverride { get; set; }

    /// <summary>Нужен ли собственный вывод для окна вывода <paramref name="output"/> (DPI его монитора ≠ системного).</summary>
    public static bool NeedsCapture(PixelRect output)
    {
        if (CaptureModeOverride is { } f)
        {
            return f(output);
        }

        var (_, _, scale) = Screens.MonitorAt(output.Left + (output.Width / 2), output.Top + (output.Height / 2));
        return Math.Abs(scale - (Screens.SystemDpi / 96.0)) > 0.01;
    }

    /// <summary>Открытые поверхности в процессе (проверка освобождения).</summary>
    public static int OpenCount => Volatile.Read(ref s_open);

    /// <summary>Источник размера вывода <paramref name="output"/> с увеличением <paramref name="zoom"/>, центрированный в (cx, cy).</summary>
    public static PixelRect SourceAround(int cx, int cy, PixelRect output, double zoom)
    {
        int w = Math.Max(1, (int)Math.Round(output.Width / zoom)), h = Math.Max(1, (int)Math.Round(output.Height / zoom));
        return new PixelRect(cx - (w / 2), cy - (h / 2), w, h);
    }

    public unsafe bool Open(PixelRect source, PixelRect output, double scale)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_host != 0)
        {
            SetGeometry(source, output, scale);
            return Status == LensStatus.Live;
        }

        try
        {
            if (!MagnifierApi.MagInitialize())
            {
                Status = LensStatus.Failed;
                return false;
            }
        }
        catch (DllNotFoundException)
        {
            Status = LensStatus.Failed;
            return false;
        }

        _magInit = true;
        Interlocked.Increment(ref s_open);
        nint instance = MagnifierApi.GetModuleHandleW(null);
        if (!s_classRegistered)
        {
            fixed (char* name = HostClass)
            {
                var wc = new MagnifierApi.WndClassEx
                {
                    Size = (uint)sizeof(MagnifierApi.WndClassEx),
                    WndProc = MagnifierApi.GetProcAddress(MagnifierApi.GetModuleHandleW("user32.dll"), "DefWindowProcW"),
                    Instance = instance,
                    Background = MagnifierApi.GetStockObject(4),
                    ClassName = (nint)name,
                };
                s_classRegistered = MagnifierApi.RegisterClassExW(wc) != 0 || System.Runtime.InteropServices.Marshal.GetLastPInvokeError() == 1410;
            }
        }

        uint ex = (uint)(Screens.WsExLayered | Screens.WsExTransparent | Screens.WsExTopmost | Screens.WsExToolWindow | Screens.WsExNoActivate);
        _host = MagnifierApi.CreateWindowExW(ex, HostClass, "Backpack magnifier", WsPopup | WsClipChildren, output.Left, output.Top, output.Width, output.Height, 0, 0, instance, 0);
        if (_host == 0)
        {
            Status = LensStatus.Failed;
            Close();
            return false;
        }

        MagnifierApi.SetLayeredWindowAttributes(_host, 0, 255, 0x2);
        _magnifier = MagnifierApi.CreateWindowExW(0, MagnifierApi.WindowClass, "Backpack magnifier view", WsChild | WsVisible, 0, 0, output.Width, output.Height, _host, 0, instance, 0);
        (_hostW, _hostH) = (output.Width, output.Height);
        if (_magnifier == 0)
        {
            Status = LensStatus.Failed;
            Close();
            return false;
        }

        _frame = new MagnifierFrame(_shape, _style, scale);
        _frame.Show();
        OutputRect = default; // первая геометрия — полная: рамка, режим вывода, окно лупы под рамкой
        SetGeometry(source, output, scale);
        UpdateExclusions();
        Refresh();
        _refresh.Start();
        return Status == LensStatus.Live;
    }

    /// <summary>
    /// Новый источник и/или окно вывода (перемещение, изменение размера, следование). Окна не пересоздаются. Окно лупы при
    /// изменении размера не перерисовывается синхронно (без repaint/erase): новый источник ставится сразу, а кадр рисуется
    /// одним InvalidateRect — изображение в новом размере не бывает кадром прежнего источника.
    /// </summary>
    public unsafe void SetGeometry(PixelRect source, PixelRect output, double scale)
    {
        bool outputChanged = output != OutputRect || Math.Abs(scale - _scale) > 0.001;
        bool sourceChanged = source != SourceRect;
        SourceRect = source;
        OutputRect = output;
        _scale = scale;
        if (_host == 0)
        {
            return;
        }

        if (outputChanged)
        {
            _frame?.Place(output, scale);
            SetCaptureMode(NeedsCapture(output));
            if (!_captureMode)
            {
                PlaceHost(output);
                ApplyRegion();
            }
        }

        double zoom = Zoom;
        if (Math.Abs(zoom - _appliedZoom) > 0.0001)
        {
            _appliedZoom = zoom;
            float z = (float)zoom;
            float* m = stackalloc float[9] { z, 0, 0, 0, z, 0, 0, 0, 1 };
            MagnifierApi.MagSetWindowTransform(_magnifier, m);
        }

        if ((outputChanged || sourceChanged) && Status == LensStatus.Live)
        {
            Refresh(); // кадр нового источника — сейчас, а не на следующем тике таймера
        }
    }

    /// <summary>
    /// Окно-хозяин в левом верхнем углу вывода; размер лупы меняется только при новом размере хозяина. Хозяин ставится сразу
    /// под окно рамки: рамка всегда поверх изображения, при любом порядке перекладки окон (перетаскивание, отпускание).
    /// </summary>
    private void PlaceHost(PixelRect output)
    {
        int w = _interactive ? LayeredWindowSize.Fit(_hostW, output.Width, int.MaxValue) : output.Width;
        int h = _interactive ? LayeredWindowSize.Fit(_hostH, output.Height, int.MaxValue) : output.Height;
        Screens.Place(_host, new PixelRect(output.Left, output.Top, w, h));
        if (w != _hostW || h != _hostH)
        {
            (_hostW, _hostH) = (w, h);
            MagnifierApi.MoveWindow(_magnifier, 0, 0, w, h, false);
        }

        KeepFrameAbove();
    }

    /// <summary>Окно лупы — непосредственно под окном рамки (оба поверх остальных окон).</summary>
    private void KeepFrameAbove()
    {
        if (_frame?.Hwnd is > 0 and var frame && _host != 0)
        {
            Screens.PlaceBelow(_host, frame);
        }
    }

    /// <summary>Переключить вывод: окно лупы (Magnification API) или кадр в рамке (собственный вывод).</summary>
    private void SetCaptureMode(bool on)
    {
        if (on == _captureMode && (on || _grab is null))
        {
            return;
        }

        _captureMode = on;
        if (on)
        {
            MagnifierApi.ShowWindow(_host, 0);
            _grab ??= new ScreenGrab();
        }
        else
        {
            _frame?.SetImage(null);
            _frame?.SetExcludedFromCapture(false);
            _grab?.Dispose();
            _grab = null;
            Status = LensStatus.Closed; // окно лупы показывается заново при следующем кадре
        }
    }

    public void SetStyle(MagnifierShape shape, MagnifierFrameStyle style)
    {
        if (shape == _shape && style == _style)
        {
            return; // тот же стиль: без пересоздания региона, эффектов и кистей рамки (вызывается на каждом шаге перетаскивания)
        }

        _shape = shape;
        _style = style;
        if (_host != 0)
        {
            ApplyRegion();
            _frame?.SetStyle(shape, style);
            _frame?.Place(OutputRect, _scale);
        }
    }

    private void ApplyRegion()
    {
        var o = OutputRect;
        nint rgn = _shape == MagnifierShape.Ellipse
            ? MagnifierApi.CreateRoundRectRgn(0, 0, o.Width + 1, o.Height + 1, o.Width, o.Height)
            : MagnifierApi.CreateRoundRectRgn(0, 0, o.Width + 1, o.Height + 1, (int)Math.Round(_style.Radius * _scale * 2), (int)Math.Round(_style.Radius * _scale * 2));
        MagnifierApi.SetWindowRgn(_host, rgn, false); // система владеет областью после успешного вызова; кадр рисует Refresh
    }

    /// <summary>Повторить список исключений (появилось другое окно Backpack).</summary>
    public unsafe void UpdateExclusions()
    {
        if (_magnifier == 0)
        {
            return;
        }

        var list = new List<nint> { _host };
        if (_frame?.Hwnd is > 0 and var f)
        {
            list.Add(f);
        }

        list.AddRange(_exclude().Where(h => h != 0));
        var arr = list.Distinct().ToArray();
        fixed (nint* p = arr)
        {
            MagnifierApi.MagSetWindowFilterList(_magnifier, MagnifierApi.FilterModeExclude, arr.Length, p);
        }
    }

    private void Refresh()
    {
        if (_magnifier == 0 || _disposed)
        {
            return;
        }

        _lastRefresh = System.Diagnostics.Stopwatch.GetTimestamp();
        var src = SourceRect;
        bool ok;
        if (_captureMode)
        {
            // Источник под окном линзы (следование, линза над источником): окно рамки исключается из захвата экрана, иначе кадр
            // содержал бы саму линзу (рекурсия). Исключение действует и для записи экрана, поэтому — только пока есть перекрытие.
            int pad = (int)Math.Round(48 * _scale);
            var o = OutputRect;
            bool overlap = src.Left < o.Right + pad && o.Left - pad < src.Right && src.Top < o.Bottom + pad && o.Top - pad < src.Bottom;
            _frame?.SetExcludedFromCapture(overlap);
            var frame = src.IsEmpty ? null : _grab?.Grab(src);
            ok = frame is not null;
            if (ok)
            {
                _frame?.SetImage(frame);
            }
        }
        else
        {
            ok = !src.IsEmpty && MagnifierApi.MagSetWindowSource(_magnifier, new Screens.R { Left = src.Left, Top = src.Top, Right = src.Right, Bottom = src.Bottom });
        }

        if (ok)
        {
            if (Status != LensStatus.Live)
            {
                if (!_captureMode)
                {
                    MagnifierApi.ShowWindow(_host, 8); // SW_SHOWNA
                    MagnifierApi.ShowWindow(_magnifier, 5);
                    KeepFrameAbove();
                }

                _frame?.SetUnavailable(false);
            }

            Status = LensStatus.Live;
            Frames++;
            if (!_captureMode)
            {
                MagnifierApi.InvalidateRect(_magnifier, 0, false); // без стирания фона: лупа перекрывает окно целиком
            }
        }
        else
        {
            SourceFailures++;
            if (Status != LensStatus.SourceUnavailable)
            {
                MagnifierApi.ShowWindow(_magnifier, 0);
                _frame?.SetImage(null);
                _frame?.SetUnavailable(true);
            }

            Status = LensStatus.SourceUnavailable;
        }
    }

    public void Close()
    {
        _refresh.Stop();
        if (_magnifier != 0)
        {
            MagnifierApi.DestroyWindow(_magnifier);
            _magnifier = 0;
        }

        if (_host != 0)
        {
            MagnifierApi.DestroyWindow(_host);
            _host = 0;
        }

        _frame?.Close();
        _frame = null;
        _grab?.Dispose();
        _grab = null;
        _captureMode = false;
        _appliedZoom = 0;
        (_hostW, _hostH) = (0, 0);
        if (_magInit)
        {
            _magInit = false;
            MagnifierApi.MagUninitialize();
            Interlocked.Decrement(ref s_open);
        }

        if (Status != LensStatus.Failed)
        {
            Status = LensStatus.Closed;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        Close();
        _disposed = true;
        Tick = null;
    }
}

/// <summary>
/// Рамка, тень, свечение и (по желанию) отметка реальной точки указателя поверх окна вывода. Click-through, без активации.
/// Окно рамки всегда над окном лупы (<see cref="MagnifierSurface"/> держит этот порядок), поэтому рамка — настоящая граница
/// изображения со всех сторон: кольцо лежит по краю вывода и повторяет его скругление.
/// <para>
/// Холст без ограничения раскладкой: кольцо и свечение — абсолютная геометрия в поле окна, WPF их не обрезает по слоту
/// элемента (раньше обводка и свечение срезались прямоугольником изображения — квадратные углы). Свечение (или тень) рисуется
/// только снаружи изображения: оно обрезано маской «окно минус скруглённая область изображения» и не затуманивает увеличение.
/// </para>
/// <para>
/// Режим собственного вывода (<see cref="SetImage"/>): кадр источника рисуется здесь же, под кольцом, со скруглённой маской —
/// для мониторов, где элемент Magnification API не выводит изображение.
/// </para>
/// </summary>
public sealed class MagnifierFrame : NoActivateWindow
{
    private const double FrameMargin = 24;
    private readonly Canvas _root = new() { ClipToBounds = false, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    private readonly Grid _content = new() { IsHitTestVisible = false };
    private readonly Image _image = new() { Stretch = Stretch.Fill, Visibility = Visibility.Collapsed };
    private readonly Path _halo = new() { IsHitTestVisible = false };
    private readonly Path _ring = new() { IsHitTestVisible = false };
    private readonly Path _cross = new() { StrokeThickness = 1.5, Stroke = Brushes.White, IsHitTestVisible = false };
    private readonly TextBlock _unavailable = new() { Foreground = Brushes.White, FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed, Text = "—" };
    private readonly Border _label = new() { CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 2, 8, 3), IsHitTestVisible = false };
    private readonly TextBlock _labelText = new() { Foreground = Brushes.White, FontSize = 11.5, FontWeight = FontWeights.SemiBold };
    private MagnifierShape _shape;
    private MagnifierFrameStyle _style;

    public MagnifierFrame(MagnifierShape shape, MagnifierFrameStyle style, double scale)
    {
        _shape = shape;
        _style = style;
        RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.Linear);
        _content.Children.Add(_image);
        _content.Children.Add(_unavailable);
        _content.Children.Add(_cross);
        _root.Children.Add(_content);
        _root.Children.Add(_halo);
        _root.Children.Add(_ring); // кольцо — поверх изображения и свечения
        _label.Child = _labelText;
        _root.Children.Add(_label);
        Content = _root;
        SetStyle(shape, style);
    }

    public void SetUnavailable(bool on) => _unavailable.Visibility = on ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Кадр источника (режим собственного вывода); null — изображение даёт окно лупы под рамкой.</summary>
    public void SetImage(ImageSource? frame)
    {
        _image.Source = frame;
        _image.Visibility = frame is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private bool _excluded;

    /// <summary>Окно исключено из захвата экрана (WDA_EXCLUDEFROMCAPTURE, Windows 10 2004+; на более старых — без эффекта).</summary>
    public bool ExcludedFromCapture => _excluded;

    public void SetExcludedFromCapture(bool on)
    {
        if (on == _excluded || Hwnd == 0)
        {
            return;
        }

        _excluded = on;
        GrabNative.SetWindowDisplayAffinity(Hwnd, on ? 0x11u : 0u);
    }

    /// <summary>Показан кадр собственного вывода (тесты).</summary>
    public bool ShowsImage => _image.Visibility == Visibility.Visible && _image.Source is not null;

    public void SetStyle(MagnifierShape shape, MagnifierFrameStyle style)
    {
        _placed = default; // новая форма или скругление — геометрию рамки построить заново
        _shape = shape;
        _style = style;
        var color = (Color)ColorConverter.ConvertFromString(style.BorderColor);
        var stroke = new SolidColorBrush(color);
        stroke.Freeze();
        double width = Math.Max(0.01, style.BorderWidth);
        _ring.Stroke = stroke;
        _ring.StrokeThickness = width;
        _ring.Visibility = style.BorderWidth > 0 ? Visibility.Visible : Visibility.Collapsed;
        _halo.Stroke = stroke;
        _halo.StrokeThickness = Math.Max(width, 2);
        _halo.Effect = style.Glow
            ? new DropShadowEffect { Color = color, BlurRadius = 18, ShadowDepth = 0, Opacity = 0.85 }
            : style.Shadow ? new DropShadowEffect { Color = Colors.Black, BlurRadius = 16, ShadowDepth = 2, Opacity = 0.55 } : null;
        _halo.Visibility = _halo.Effect is null ? Visibility.Collapsed : Visibility.Visible;
        _cross.Visibility = style.Crosshair ? Visibility.Visible : Visibility.Collapsed;
        _labelText.Text = style.Label ?? "";
        _label.Background = new SolidColorBrush(Color.FromArgb(0xE6, color.R, color.G, color.B));
        _labelText.Foreground = (0.2126 * color.R) + (0.7152 * color.G) + (0.0722 * color.B) > 150 ? Brushes.Black : Brushes.White;
        _label.Visibility = style.Label is null ? Visibility.Collapsed : Visibility.Visible;
        _cross.Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 3, ShadowDepth = 0, Opacity = 0.9 };
    }

    private (int W, int H, double Scale) _placed;
    private LayeredWindowSize _window;

    /// <summary>Геометрия области изображения в координатах холста (поле окна + размер вывода), со скруглением рамки.</summary>
    private Geometry Area(double m, double w, double h) => _shape == MagnifierShape.Ellipse
        ? new EllipseGeometry(new Rect(m, m, w, h))
        : new RectangleGeometry(new Rect(m, m, w, h), _style.Radius, _style.Radius);

    /// <summary>
    /// Разместить рамку вокруг окна вывода (физические пиксели) с полем под свечение. Окно прозрачное (layered): изменение
    /// размера такого окна WPF выполняет синхронно с полной перерисовкой, поэтому окно выделяется с запасом
    /// (<see cref="LayeredWindowSize"/>), а размер линзы меняет только геометрию на холсте (привязка к левому верхнему углу,
    /// лишняя часть окна прозрачна и пропускает мышь). Простое перемещение содержимое не трогает.
    /// </summary>
    public void Place(PixelRect output, double scale)
    {
        int mp = (int)Math.Round(FrameMargin * scale);
        var outer = new PixelRect(output.Left - mp, output.Top - mp, output.Width + (2 * mp), output.Height + (2 * mp));
        if (_placed != (output.Width, output.Height, scale))
        {
            _placed = (output.Width, output.Height, scale);
            double m = mp / scale, w = output.Width / scale, h = output.Height / scale;
            var area = Area(m, w, h);
            area.Freeze();
            _ring.Data = area;
            _halo.Data = area;
            // Свечение/тень — только снаружи изображения.
            var outside = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(0, 0, w + (2 * m), h + (2 * m))), area);
            outside.Freeze();
            _halo.Clip = outside;
            Canvas.SetLeft(_content, m);
            Canvas.SetTop(_content, m);
            _content.Width = w;
            _content.Height = h;
            var local = _shape == MagnifierShape.Ellipse ? (Geometry)new EllipseGeometry(new Rect(0, 0, w, h)) : new RectangleGeometry(new Rect(0, 0, w, h), _style.Radius, _style.Radius);
            local.Freeze();
            _image.Clip = local;
            double c = 7;
            _cross.Data = Geometry.Parse(FormattableString.Invariant($"M{(w / 2) - c},{h / 2} H{(w / 2) + c} M{w / 2},{(h / 2) - c} V{(h / 2) + c}"));
            Canvas.SetLeft(_label, m + 10); // ярлык окна лупы над рамкой (как на сайте), не поверх изображения
            Canvas.SetTop(_label, m - 20 - (_style.BorderWidth / 2));
            _root.Width = w + (2 * m);
            _root.Height = h + (2 * m);
        }

        PhysicalPlacement.Place(this, _window.Fit(this, outer, scale));
    }
}

/// <summary>
/// Размер прозрачного (layered) окна WPF с запасом. Изменение размера такого окна — синхронная полная перерисовка и новый буфер
/// на весь размер (десятки миллисекунд у окна на пол-экрана), поэтому при плавном изменении размера линзы окно меняет размер
/// шагами <see cref="Step"/> пикселей: растёт с округлением вверх, уменьшается, только когда запас больше двух шагов.
/// Запас не выходит за правый и нижний край монитора (окно не захватывает соседний монитор с другим DPI). Содержимое
/// привязано к левому верхнему углу; лишняя часть окна прозрачна и пропускает мышь.
/// </summary>
internal struct LayeredWindowSize
{
    public const int Step = 256;

    private int _w;
    private int _h;
    private double _scale;

    /// <summary>Прямоугольник окна для содержимого <paramref name="needed"/>; Width/Height окна меняются только при новом запасе.</summary>
    public PixelRect Fit(Window window, PixelRect needed, double scale)
    {
        var (bounds, _, _) = Screens.MonitorAt(needed.Left + (needed.Width / 2), needed.Top + (needed.Height / 2));
        int w = Fit(_w, needed.Width, bounds.Right - needed.Left), h = Fit(_h, needed.Height, bounds.Bottom - needed.Top);
        if (w != _w || h != _h || Math.Abs(scale - _scale) > 0.001)
        {
            (_w, _h, _scale) = (w, h, scale);
            // DIP точно по физическому размеру: WPF переводит их в те же пиксели — окно меняет размер один раз, а не дважды.
            window.Width = w / scale;
            window.Height = h / scale;
        }

        return new PixelRect(needed.Left, needed.Top, _w, _h);
    }

    /// <summary>Размер по одной оси: прежний, если вмещает и запас не больше двух шагов; иначе — с округлением вверх до шага.</summary>
    internal static int Fit(int current, int need, int room)
    {
        int limit = Math.Max(need, room);
        if (current >= need && current <= limit && current - need <= 2 * Step)
        {
            return current;
        }

        return Math.Clamp((need + Step - 1) / Step * Step, need, limit);
    }
}

/// <summary>
/// Кадр области экрана для собственного вывода линзы: BitBlt из экрана в DIB-секцию без CAPTUREBLT — прозрачные (layered)
/// окна в кадр не попадают, в том числе окна самой линзы, рамки, ручек и оверлеев Backpack (нет рекурсии). Буферы
/// пересоздаются только при новом размере источника; кадр копируется в один и тот же WriteableBitmap.
/// </summary>
internal sealed class ScreenGrab : IDisposable
{
    private nint _dc;
    private nint _bitmap;
    private nint _old;
    private nint _bits;
    private int _w;
    private int _h;
    private WriteableBitmap? _frame;

    public WriteableBitmap? Frame => _frame;

    public unsafe WriteableBitmap? Grab(PixelRect source)
    {
        if (source.Width <= 0 || source.Height <= 0)
        {
            return null;
        }

        if (source.Width != _w || source.Height != _h || _dc == 0)
        {
            Release();
            nint screen = GrabNative.GetDC(0);
            _dc = GrabNative.CreateCompatibleDC(screen);
            var info = new GrabNative.BitmapInfo { Size = 40, Width = source.Width, Height = -source.Height, Planes = 1, BitCount = 32 };
            _bitmap = GrabNative.CreateDIBSection(screen, ref info, 0, out _bits, 0, 0);
            GrabNative.ReleaseDC(0, screen);
            if (_dc == 0 || _bitmap == 0)
            {
                Release();
                return null;
            }

            _old = GrabNative.SelectObject(_dc, _bitmap);
            (_w, _h) = (source.Width, source.Height);
            _frame = new WriteableBitmap(_w, _h, 96, 96, PixelFormats.Bgr32, null);
        }

        nint src = GrabNative.GetDC(0);
        bool ok = GrabNative.BitBlt(_dc, 0, 0, _w, _h, src, source.Left, source.Top, 0x00CC0020); // SRCCOPY, без CAPTUREBLT
        GrabNative.ReleaseDC(0, src);
        if (!ok)
        {
            return null;
        }

        GrabNative.GdiFlush();
        _frame!.WritePixels(new Int32Rect(0, 0, _w, _h), _bits, _w * _h * 4, _w * 4);
        return _frame;
    }

    private void Release()
    {
        if (_dc != 0)
        {
            if (_old != 0)
            {
                GrabNative.SelectObject(_dc, _old);
            }

            GrabNative.DeleteDC(_dc);
        }

        if (_bitmap != 0)
        {
            GrabNative.DeleteObject(_bitmap);
        }

        (_dc, _bitmap, _old, _bits, _w, _h) = (0, 0, 0, 0, 0, 0);
        _frame = null;
    }

    public void Dispose() => Release();
}

internal static partial class GrabNative
{
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    public struct BitmapInfo
    {
        public int Size;
        public int Width;
        public int Height;
        public short Planes;
        public short BitCount;
        public int Compression;
        public int SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public int ClrUsed;
        public int ClrImportant;
        public int Colors;
    }

    [System.Runtime.InteropServices.LibraryImport("user32.dll")]
    public static partial nint GetDC(nint hwnd);

    [System.Runtime.InteropServices.LibraryImport("user32.dll")]
    public static partial int ReleaseDC(nint hwnd, nint dc);

    [System.Runtime.InteropServices.LibraryImport("gdi32.dll")]
    public static partial nint CreateCompatibleDC(nint dc);

    [System.Runtime.InteropServices.LibraryImport("gdi32.dll")]
    public static partial nint CreateDIBSection(nint dc, ref BitmapInfo info, uint usage, out nint bits, nint section, uint offset);

    [System.Runtime.InteropServices.LibraryImport("gdi32.dll")]
    public static partial nint SelectObject(nint dc, nint obj);

    [System.Runtime.InteropServices.LibraryImport("gdi32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    public static partial bool BitBlt(nint dst, int x, int y, int w, int h, nint src, int sx, int sy, uint rop);

    [System.Runtime.InteropServices.LibraryImport("gdi32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    public static partial bool DeleteObject(nint obj);

    [System.Runtime.InteropServices.LibraryImport("gdi32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    public static partial bool DeleteDC(nint dc);

    [System.Runtime.InteropServices.LibraryImport("gdi32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    public static partial bool GdiFlush();

    [System.Runtime.InteropServices.LibraryImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    public static partial bool SetWindowDisplayAffinity(nint hwnd, uint affinity);
}
