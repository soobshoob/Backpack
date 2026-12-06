using System.Runtime.InteropServices;
using Backpack.Core.Input;
using Backpack.Win32.Interop;

namespace Backpack.Win32;

/// <summary>
/// Касания сенсорных экранов для показа: Raw Input HID-дигитайзера «Touch Screen» (Usage Page 0x0D, Usage 0x04) с
/// RIDEV_INPUTSINK | RIDEV_DEVNOTIFY на message-only окне собственного потока. Отчёты разбираются через hid.dll
/// (HidP_*): каждый контакт — логическая коллекция с Contact Identifier, Tip Switch, X и Y; сборку кадров ведёт
/// <see cref="TouchFrameAssembler"/>. Координаты устройства переводятся в пиксели монитора, к которому Windows привязала
/// экран (<c>GetPointerDeviceRects</c>). Ввод не перехватывается и не изменяется (без RIDEV_NOLEGACY), прав администратора
/// не нужно. Касания хранятся только в памяти.
/// </summary>
public sealed unsafe partial class TouchInputSource : MessageThreadHost
{
    private const ushort UsagePageDigitizer = 0x0D, UsageTouchScreen = 0x04;
    private const ushort UsagePageGeneric = 0x01, UsageX = 0x30, UsageY = 0x31;
    private const ushort UsageTipSwitch = 0x42, UsageContactId = 0x51, UsageContactCount = 0x54;
    private const uint RimTypeHid = 2;
    private const uint RidiPreparsedData = 0x20000005;
    private const int HidpInput = 0;
    private const int HidpStatusSuccess = 0x00110000;
    private const uint WmTimer = 0x0113;
    private const nuint TimerId = 1;
    private const uint TimerMs = 250;

    /// <summary>Устройство молчит дольше — его касания снимаются (потерянный отпуск, блокировка, сон).</summary>
    public static readonly TimeSpan StaleAfter = TimeSpan.FromSeconds(2);

    private readonly Dictionary<nint, Device> _devices = new();
    private byte* _buffer = (byte*)NativeMemory.Alloc(1024);
    private uint _bufferSize = 1024;
    private TouchPoint[] _points = [];
    private int _nextIndex;
    private long _ticks;
    private long _reports;

    public TouchInputSource()
        : base("Backpack.Touch")
    {
    }

    /// <summary>Текущие касания (неизменяемый массив; читается из любого потока).</summary>
    public IReadOnlyList<TouchPoint> Points => Volatile.Read(ref _points);

    public long Reports => Interlocked.Read(ref _reports);

    public int DevicesSeen => Volatile.Read(ref _deviceCount);

    private int _deviceCount;

    protected override int OnThreadStart(nint hwnd, out string stage)
    {
        stage = "RegisterRawInputDevices(touch screen)";
        var device = new RAWINPUTDEVICE { usUsagePage = UsagePageDigitizer, usUsage = UsageTouchScreen, dwFlags = Native.RIDEV_INPUTSINK | Native.RIDEV_DEVNOTIFY, hwndTarget = hwnd };
        if (!Native.RegisterRawInputDevices(&device, 1, (uint)sizeof(RAWINPUTDEVICE)))
        {
            return Marshal.GetLastPInvokeError();
        }

        SetTimer(hwnd, TimerId, TimerMs, 0);
        return 0;
    }

    protected override void OnThreadStop()
    {
        KillTimer(Hwnd, TimerId);
        var device = new RAWINPUTDEVICE { usUsagePage = UsagePageDigitizer, usUsage = UsageTouchScreen, dwFlags = Native.RIDEV_REMOVE, hwndTarget = 0 };
        if (!Native.RegisterRawInputDevices(&device, 1, (uint)sizeof(RAWINPUTDEVICE)))
        {
            StopError = Marshal.GetLastPInvokeError();
        }

        foreach (var d in _devices.Values)
        {
            d.Dispose();
        }

        _devices.Clear();
        Volatile.Write(ref _points, []);
        NativeMemory.Free(_buffer);
        _buffer = null;
    }

    protected override bool OnMessage(nint hwnd, uint msg, nint wParam, nint lParam, out nint result)
    {
        result = 0;
        switch (msg)
        {
            case Native.WM_INPUT:
                ReadInput(lParam);
                return false; // DefWindowProc обязателен для WM_INPUT (очистка)
            case Native.WM_INPUT_DEVICE_CHANGE:
                if ((int)wParam == Native.GIDC_REMOVAL && _devices.Remove(lParam, out var gone))
                {
                    gone.Dispose();
                    Publish();
                }

                return true;
            case WmTimer when wParam == (nint)TimerId:
                OnTimer();
                return true;
        }

        return false;
    }

    private void OnTimer()
    {
        bool changed = false;
        long now = Environment.TickCount64;
        bool remap = ++_ticks % 8 == 0; // раз в ~2 с: монитор экрана мог смениться (настройка «Откалибровать», смена разрешения)
        foreach (var d in _devices.Values)
        {
            if (remap)
            {
                d.Display = DisplayRect(d.Handle);
                changed |= d.Frames.Active.Count > 0;
            }

            if (d.Frames.Active.Count > 0 && now - d.LastReport > StaleAfter.TotalMilliseconds)
            {
                changed |= d.Frames.Clear();
            }
        }

        if (changed)
        {
            Publish();
        }
    }

    private void ReadInput(nint hRawInput)
    {
        uint headerSize = (uint)sizeof(RAWINPUTHEADER);
        uint size = 0;
        if (Native.GetRawInputData(hRawInput, Native.RID_INPUT, null, &size, headerSize) != 0 || size == 0 || size > 1 << 20)
        {
            return;
        }

        if (size > _bufferSize)
        {
            NativeMemory.Free(_buffer);
            _bufferSize = Math.Max(size, _bufferSize * 2);
            _buffer = (byte*)NativeMemory.Alloc(_bufferSize);
        }

        uint read = Native.GetRawInputData(hRawInput, Native.RID_INPUT, _buffer, &size, headerSize);
        if (read == unchecked((uint)-1) || read < headerSize + 8)
        {
            return;
        }

        var header = (RAWINPUTHEADER*)_buffer;
        if (header->dwType != RimTypeHid || header->hDevice == 0 || GetDevice(header->hDevice) is not { } device)
        {
            return;
        }

        // RAWHID: dwSizeHid, dwCount, затем dwCount отчётов по dwSizeHid байт.
        uint reportSize = *(uint*)(_buffer + headerSize);
        uint count = *(uint*)(_buffer + headerSize + 4);
        byte* reports = _buffer + headerSize + 8;
        if (reportSize == 0 || headerSize + 8 + ((ulong)reportSize * count) > read)
        {
            return;
        }

        bool changed = false;
        for (uint i = 0; i < count; i++)
        {
            changed |= device.Read(reports + (i * reportSize), reportSize);
        }

        Interlocked.Add(ref _reports, count);
        if (changed)
        {
            Publish();
        }
    }

    private Device? GetDevice(nint handle)
    {
        if (_devices.TryGetValue(handle, out var d))
        {
            return d.Usable ? d : null;
        }

        d = Device.Open(handle, _nextIndex++);
        d.Display = DisplayRect(handle);
        _devices[handle] = d;
        Volatile.Write(ref _deviceCount, _devices.Count);
        return d.Usable ? d : null;
    }

    private void Publish()
    {
        var list = new List<TouchPoint>();
        foreach (var d in _devices.Values)
        {
            var r = d.Display;
            foreach (var (id, (x, y)) in d.Frames.Active)
            {
                list.Add(new TouchPoint(
                    ((uint)(d.Index & 0xFF) << 24) | (id & 0xFFFFFF),
                    r.Left + (int)Math.Round(x * (r.Right - r.Left - 1)),
                    r.Top + (int)Math.Round(y * (r.Bottom - r.Top - 1))));
            }
        }

        Volatile.Write(ref _points, list.ToArray());
    }

    /// <summary>
    /// Прямоугольник монитора (физические пиксели), к которому Windows привязала сенсорный экран. Если устройство не найдено
    /// среди указательных устройств — единственный сенсорный экран системы, иначе основной монитор.
    /// </summary>
    private static Rect DisplayRect(nint handle)
    {
        uint n = 0;
        if (GetPointerDevices(&n, null) && n is > 0 and <= 64)
        {
            var list = new PointerDeviceInfo[n];
            fixed (PointerDeviceInfo* p = list)
            {
                if (GetPointerDevices(&n, p))
                {
                    nint touch = 0;
                    int touchCount = 0;
                    for (int i = 0; i < n; i++)
                    {
                        if (list[i].Device == handle && GetPointerDeviceRects(handle, out _, out var exact))
                        {
                            return exact;
                        }

                        if (list[i].PointerDeviceType == 3 /* POINTER_DEVICE_TYPE_TOUCH */)
                        {
                            touch = list[i].Device;
                            touchCount++;
                        }
                    }

                    if (touchCount == 1 && GetPointerDeviceRects(touch, out _, out var only))
                    {
                        return only;
                    }
                }
            }
        }

        return new Rect { Left = 0, Top = 0, Right = GetSystemMetrics(0 /* SM_CXSCREEN */), Bottom = GetSystemMetrics(1 /* SM_CYSCREEN */) };
    }

    /// <summary>Устройство: разобранное описание HID и его кадры. Описание (preparsed data) живёт в неуправляемой памяти.</summary>
    private sealed class Device : IDisposable
    {
        private readonly List<Finger> _fingers = new();
        private TouchSlot[] _slots = [];
        private byte* _preparsed;
        private bool _hasCount;
        private ushort _countLink;
        private readonly ushort[] _usages = new ushort[32];

        private Device(nint handle, int index)
        {
            Handle = handle;
            Index = index;
        }

        public nint Handle { get; }

        public int Index { get; }

        public bool Usable => _fingers.Count > 0;

        public TouchFrameAssembler Frames { get; } = new();

        public Rect Display { get; set; }

        public long LastReport { get; private set; }

        public static Device Open(nint handle, int index)
        {
            var d = new Device(handle, index);
            try
            {
                d.Describe();
            }
            catch
            {
                d._fingers.Clear();
            }

            return d;
        }

        public bool Read(byte* report, uint length)
        {
            int? count = null;
            if (_hasCount)
            {
                if (HidP_GetUsageValue(HidpInput, UsagePageDigitizer, _countLink, UsageContactCount, out uint c, _preparsed, report, length) == HidpStatusSuccess)
                {
                    count = (int)Math.Min(c, 255);
                }
            }

            int n = 0;
            foreach (var f in _fingers)
            {
                if (HidP_GetUsageValue(HidpInput, UsagePageDigitizer, f.Link, UsageContactId, out uint id, _preparsed, report, length) != HidpStatusSuccess
                    || HidP_GetUsageValue(HidpInput, UsagePageGeneric, f.Link, UsageX, out uint x, _preparsed, report, length) != HidpStatusSuccess
                    || HidP_GetUsageValue(HidpInput, UsagePageGeneric, f.Link, UsageY, out uint y, _preparsed, report, length) != HidpStatusSuccess)
                {
                    continue; // слот в отчёте с другим Report ID
                }

                _slots[n++] = new TouchSlot(id, Tip(f, report, length), f.X.Normalize(x), f.Y.Normalize(y));
            }

            if (n == 0 && count is null)
            {
                return false; // не отчёт о касаниях (другой Report ID)
            }

            if (_hasCount && count is null)
            {
                return false;
            }

            LastReport = Environment.TickCount64;
            return Frames.Report(count, _slots.AsSpan(0, n));
        }

        public void Dispose()
        {
            if (_preparsed is not null)
            {
                NativeMemory.Free(_preparsed);
                _preparsed = null;
            }
        }

        private bool Tip(Finger f, byte* report, uint length)
        {
            if (!f.HasTip)
            {
                return true; // без Tip Switch присутствие контакта в отчёте и есть касание
            }

            uint n = (uint)_usages.Length;
            fixed (ushort* u = _usages)
            {
                if (HidP_GetUsages(HidpInput, UsagePageDigitizer, f.Link, u, &n, _preparsed, report, length) != HidpStatusSuccess)
                {
                    return false;
                }

                for (int i = 0; i < n; i++)
                {
                    if (u[i] == UsageTipSwitch)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private void Describe()
        {
            uint size = 0;
            if (GetRawInputDeviceInfoW(Handle, RidiPreparsedData, null, &size) != 0 || size == 0 || size > 1 << 20)
            {
                return;
            }

            _preparsed = (byte*)NativeMemory.Alloc(size);
            if (GetRawInputDeviceInfoW(Handle, RidiPreparsedData, _preparsed, &size) == unchecked((uint)-1))
            {
                return;
            }

            HidpCaps caps;
            if (HidP_GetCaps(_preparsed, &caps) != HidpStatusSuccess || caps.UsagePage != UsagePageDigitizer)
            {
                return;
            }

            var byLink = new SortedDictionary<ushort, Finger>();
            Finger At(ushort link) => byLink.TryGetValue(link, out var f) ? f : byLink[link] = new Finger { Link = link };

            ushort valueCount = caps.NumberInputValueCaps;
            if (valueCount > 0)
            {
                var values = new HidpValueCaps[valueCount];
                fixed (HidpValueCaps* v = values)
                {
                    if (HidP_GetValueCaps(HidpInput, v, &valueCount, _preparsed) != HidpStatusSuccess)
                    {
                        return;
                    }
                }

                foreach (var v in values.AsSpan(0, valueCount))
                {
                    for (int usage = v.UsageMin; usage <= (v.IsRange != 0 ? v.UsageMax : v.UsageMin); usage++)
                    {
                        switch ((v.UsagePage, usage))
                        {
                            case (UsagePageGeneric, UsageX): At(v.LinkCollection).X = Range.From(v); break;
                            case (UsagePageGeneric, UsageY): At(v.LinkCollection).Y = Range.From(v); break;
                            case (UsagePageDigitizer, UsageContactId): At(v.LinkCollection).HasId = true; break;
                            case (UsagePageDigitizer, UsageContactCount):
                                _hasCount = true;
                                _countLink = v.LinkCollection;
                                break;
                        }
                    }
                }
            }

            ushort buttonCount = caps.NumberInputButtonCaps;
            if (buttonCount > 0)
            {
                var buttons = new HidpButtonCaps[buttonCount];
                fixed (HidpButtonCaps* b = buttons)
                {
                    if (HidP_GetButtonCaps(HidpInput, b, &buttonCount, _preparsed) == HidpStatusSuccess)
                    {
                        foreach (var b0 in buttons.AsSpan(0, buttonCount))
                        {
                            if (b0.UsagePage == UsagePageDigitizer && UsageTipSwitch >= b0.UsageMin && UsageTipSwitch <= (b0.IsRange != 0 ? b0.UsageMax : b0.UsageMin))
                            {
                                At(b0.LinkCollection).HasTip = true;
                            }
                        }
                    }
                }
            }

            _fingers.AddRange(byLink.Values.Where(f => f.HasId && f.X.Valid && f.Y.Valid));
            _slots = new TouchSlot[_fingers.Count];
        }
    }

    private sealed class Finger
    {
        public ushort Link;
        public bool HasId;
        public bool HasTip;
        public Range X;
        public Range Y;
    }

    private readonly record struct Range(long Min, long Max)
    {
        public bool Valid => Max > Min;

        public double Normalize(uint raw) => Valid ? (raw - Min) / (double)(Max - Min) : 0;

        public static Range From(in HidpValueCaps v)
        {
            if (v.LogicalMax > v.LogicalMin)
            {
                return new Range(v.LogicalMin, v.LogicalMax);
            }

            // Неверный логический диапазон (бывает у дешёвых панелей): весь диапазон поля.
            return v.BitSize is > 0 and < 32 ? new Range(0, (1L << v.BitSize) - 1) : new Range(0, uint.MaxValue);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HidpCaps
    {
        public ushort Usage;
        public ushort UsagePage;
        public ushort InputReportByteLength;
        public ushort OutputReportByteLength;
        public ushort FeatureReportByteLength;
        public fixed ushort Reserved[17];
        public ushort NumberLinkCollectionNodes;
        public ushort NumberInputButtonCaps;
        public ushort NumberInputValueCaps;
        public ushort NumberInputDataIndices;
        public ushort NumberOutputButtonCaps;
        public ushort NumberOutputValueCaps;
        public ushort NumberOutputDataIndices;
        public ushort NumberFeatureButtonCaps;
        public ushort NumberFeatureValueCaps;
        public ushort NumberFeatureDataIndices;
    }

    /// <summary>HIDP_VALUE_CAPS (72 байта); объединение Range/NotRange — UsageMin совпадает с NotRange.Usage.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 72)]
    private struct HidpValueCaps
    {
        [FieldOffset(0)] public ushort UsagePage;
        [FieldOffset(6)] public ushort LinkCollection;
        [FieldOffset(12)] public byte IsRange;
        [FieldOffset(18)] public ushort BitSize;
        [FieldOffset(40)] public int LogicalMin;
        [FieldOffset(44)] public int LogicalMax;
        [FieldOffset(56)] public ushort UsageMin;
        [FieldOffset(58)] public ushort UsageMax;
    }

    /// <summary>HIDP_BUTTON_CAPS (72 байта).</summary>
    [StructLayout(LayoutKind.Explicit, Size = 72)]
    private struct HidpButtonCaps
    {
        [FieldOffset(0)] public ushort UsagePage;
        [FieldOffset(6)] public ushort LinkCollection;
        [FieldOffset(12)] public byte IsRange;
        [FieldOffset(56)] public ushort UsageMin;
        [FieldOffset(58)] public ushort UsageMax;
    }

    /// <summary>POINTER_DEVICE_INFO.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct PointerDeviceInfo
    {
        public uint DisplayOrientation;
        public nint Device;
        public int PointerDeviceType;
        public nint Monitor;
        public uint StartingCursorId;
        public ushort MaxActiveContacts;
        public fixed char ProductString[520];
    }

    [LibraryImport("user32.dll")]
    private static partial uint GetRawInputDeviceInfoW(nint device, uint command, void* data, uint* size);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetPointerDevices(uint* count, PointerDeviceInfo* devices);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetPointerDeviceRects(nint device, out Rect pointerDeviceRect, out Rect displayRect);

    [LibraryImport("user32.dll")]
    private static partial int GetSystemMetrics(int index);

    [LibraryImport("user32.dll")]
    private static partial nuint SetTimer(nint hwnd, nuint id, uint ms, nint proc);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool KillTimer(nint hwnd, nuint id);

    [LibraryImport("hid.dll")]
    private static partial int HidP_GetCaps(void* preparsed, HidpCaps* caps);

    [LibraryImport("hid.dll")]
    private static partial int HidP_GetValueCaps(int reportType, HidpValueCaps* caps, ushort* length, void* preparsed);

    [LibraryImport("hid.dll")]
    private static partial int HidP_GetButtonCaps(int reportType, HidpButtonCaps* caps, ushort* length, void* preparsed);

    [LibraryImport("hid.dll")]
    private static partial int HidP_GetUsageValue(int reportType, ushort usagePage, ushort linkCollection, ushort usage, out uint value, void* preparsed, byte* report, uint reportLength);

    [LibraryImport("hid.dll")]
    private static partial int HidP_GetUsages(int reportType, ushort usagePage, ushort linkCollection, ushort* usages, uint* length, void* preparsed, byte* report, uint reportLength);
}
