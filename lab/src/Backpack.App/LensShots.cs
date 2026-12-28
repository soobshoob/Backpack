using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Backpack.Visual.Presentation;
using Backpack.Visual.Settings;
using Backpack.Visual.Windows;

namespace Backpack.App;

/// <summary>
/// Проверка рамки линзы на каждом мониторе (--lab --lens-shots=папка): линза в оформлении Neon Emerald над собственной
/// подложкой-сеткой (чужие окна и рабочий стол в увеличение и снимки не попадают), снимки области вокруг линзы в покое, во
/// время перемещения и изменения размера и после отпускания. Процесс — Per-Monitor V2, как обычный запуск.
/// </summary>
internal static class LensShots
{
    public static int Run(string dir)
    {
        Directory.CreateDirectory(dir);
        var notes = new List<string>();
        var monitors = DisplayMonitors.Enumerate();
        for (int i = 0; i < monitors.Count; i++)
        {
            var monitor = monitors[i];
            var stage = Stage(monitor);
            var settings = FocusSettings.Default with
            {
                Mode = FocusMode.Lens, ShowSource = true, Shadow = true, Glow = true, BorderWidth = 5, BorderColor = "#31C99A", Radius = 16, AppearMs = 0, Zoom = 1.5,
            };
            var f = new FocusController(() => settings, () => monitors);
            var b = monitor.Work;
            int w = (int)(360 * monitor.Scale), h = (int)(220 * monitor.Scale);
            f.Activate(new PixelRect(b.Left + (b.Width / 2) - w, b.Top + (b.Height / 2) - h, w, h));
            Pump(700);
            string p = Path.Combine(dir, $"m{i + 1}-");
            Shot(f, p + "1-static.png");
            f.RevealControls();
            f.DragBy(FocusGripKind.Move, (int)(90 * monitor.Scale), (int)(50 * monitor.Scale));
            Pump(250);
            Shot(f, p + "2-moving.png");
            f.EndDrag();
            f.DragBy(FocusGripKind.Resize, (int)(120 * monitor.Scale), (int)(70 * monitor.Scale));
            Pump(250);
            Shot(f, p + "3-resizing.png");
            f.EndDrag();
            Pump(400);
            Shot(f, p + "4-released.png");
            SaveFrame(f, p + "4-captured-frame.png");
            // Источник далеко от линзы: окно рамки не исключается из захвата — видно и на снимке экрана.
            f.DragBy(FocusGripKind.Move, -(int)(330 * monitor.Scale), (int)(260 * monitor.Scale));
            f.EndDrag();
            Pump(400);
            Shot(f, p + "5-apart.png");
            SaveFrame(f, p + "5-captured-frame.png");
            notes.Add($"monitor {i + 1}: capture mode {f.Surface?.CaptureMode}, frame excluded when apart {f.Surface?.FrameExcludedFromCapture}");
            notes.Add($"monitor {i + 1}: {monitor.Bounds.Width}x{monitor.Bounds.Height} at ({monitor.Bounds.Left},{monitor.Bounds.Top}), scale {monitor.Scale:0.##}, " +
                $"status {f.Surface?.Status}, frames {f.Surface?.Frames}, failures {f.Surface?.SourceFailures}");
            f.Dispose();
            stage.Close();
        }

        File.WriteAllLines(Path.Combine(dir, "info.txt"), notes);
        return 0;
    }

    /// <summary>Подложка на весь монитор: сетка и градиент — видно увеличение, края и скругления; ничего личного в кадре.</summary>
    private static Window Stage(MonitorDesc m)
    {
        var grid = new DrawingBrush(new GeometryDrawing(null, new Pen(new SolidColorBrush(Color.FromRgb(0x6B, 0x7A, 0x90)), 1), new RectangleGeometry(new Rect(0, 0, 24, 24))))
        { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 24, 24), ViewportUnits = BrushMappingMode.Absolute };
        var root = new System.Windows.Controls.Grid
        {
            Background = new LinearGradientBrush(Color.FromRgb(0x5A, 0x6E, 0x86), Color.FromRgb(0xC9, 0xD3, 0xDE), 45),
        };
        root.Children.Add(new System.Windows.Controls.Border { Background = grid });
        var w = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true, ShowActivated = false, Content = root, Title = "Backpack lens stage" };
        PhysicalPlacement.Place(w, m.Bounds);
        w.Show();
        PhysicalPlacement.Place(w, m.Bounds);
        return w;
    }

    private static void Shot(FocusController f, string path)
    {
        var o = f.Region!.Output;
        int m = 70;
        ShotRect(new PixelRect(o.Left - m, o.Top - m - 30, o.Width + (2 * m), o.Height + (2 * m) + 30), path);
    }

    private static void ShotRect(PixelRect r, string path)
    {
        nint screen = GetDC(0);
        nint mem = CreateCompatibleDC(screen);
        nint bmp = CreateCompatibleBitmap(screen, r.Width, r.Height);
        nint old = SelectObject(mem, bmp);
        BitBlt(mem, 0, 0, r.Width, r.Height, screen, r.Left, r.Top, 0x00CC0020 | 0x40000000); // SRCCOPY | CAPTUREBLT: с прозрачными окнами
        SelectObject(mem, old);
        var src = Imaging.CreateBitmapSourceFromHBitmap(bmp, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(src));
        using (var fs = File.Create(path))
        {
            enc.Save(fs);
        }

        DeleteObject(bmp);
        DeleteDC(mem);
        ReleaseDC(0, screen);
    }

    private static void SaveFrame(FocusController f, string path)
    {
        if (f.Surface?.CapturedFrame is { } frame)
        {
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(frame));
            using var fs = File.Create(path);
            enc.Save(fs);
        }
    }

    private static void Pump(int ms)
    {
        var frame = new DispatcherFrame();
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        t.Tick += (_, _) =>
        {
            t.Stop();
            frame.Continue = false;
        };
        t.Start();
        Dispatcher.PushFrame(frame);
    }

    [DllImport("user32.dll")] private static extern nint GetDC(nint hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint hwnd, nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleBitmap(nint dc, int w, int h);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint dc, nint obj);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(nint dst, int x, int y, int w, int h, nint src, int sx, int sy, int rop);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);
}
