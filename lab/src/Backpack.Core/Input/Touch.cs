namespace Backpack.Core.Input;

/// <summary>
/// Касание сенсорного экрана для показа: <see cref="Id"/> уникален среди одновременных касаний (устройство и номер контакта),
/// <see cref="X"/>/<see cref="Y"/> — физические пиксели рабочего стола. Хранится только в памяти; в файлы и экспорт не попадает.
/// </summary>
public readonly record struct TouchPoint(uint Id, int X, int Y);

/// <summary>Один контакт из HID-отчёта дигитайзера: номер, касается ли (Tip Switch) и координаты 0..1 в пространстве устройства.</summary>
public readonly record struct TouchSlot(uint Id, bool Tip, double X, double Y);

/// <summary>
/// Сборка кадров мультитач-дигитайзера (HID Usage Page 0x0D) в набор удерживаемых контактов. Поддерживает оба режима
/// отчётов Windows: «параллельный» (все контакты в одном отчёте) и «гибридный» (первый отчёт кадра несёт общее число
/// контактов Contact Count, следующие — 0 и остальные контакты). Пустые слоты сверх Contact Count игнорируются. Контакт,
/// который не пришёл в завершённом кадре, считается отпущенным (защита от потерянного «Tip = 0»).
/// Не потокобезопасен: вызывается из потока источника.
/// </summary>
public sealed class TouchFrameAssembler
{
    /// <summary>Больше одновременных контактов не держим (защита от неверного устройства).</summary>
    public const int MaxContacts = 20;

    private readonly Dictionary<uint, (double X, double Y)> _active = new();
    private readonly HashSet<uint> _seen = new();
    private int _remaining;

    public IReadOnlyDictionary<uint, (double X, double Y)> Active => _active;

    /// <summary>Кадр начат и ещё ждёт контактов из следующих отчётов (гибридный режим).</summary>
    public bool InFrame => _remaining > 0;

    /// <summary>
    /// Применить один отчёт. <paramref name="contactCount"/> — значение Contact Count (null, если у устройства его нет).
    /// </summary>
    /// <returns>true — набор удерживаемых контактов или их координаты изменились.</returns>
    public bool Report(int? contactCount, ReadOnlySpan<TouchSlot> slots)
    {
        bool changed = false;
        if (contactCount is not int count)
        {
            // Без Contact Count каждый отчёт — полный набор слотов; «Tip = 0» не отменяет тот же номер, касающийся в другом слоте.
            _seen.Clear();
            foreach (var s in slots)
            {
                if (s.Tip)
                {
                    _seen.Add(s.Id);
                }
            }

            foreach (var s in slots)
            {
                changed |= s.Tip ? Set(s) : !_seen.Contains(s.Id) && _active.Remove(s.Id);
            }

            return changed;
        }

        if (count > 0)
        {
            _seen.Clear(); // новый кадр (незавершённый прежний отбрасывается без снятия контактов)
            _remaining = Math.Min(count, 255);
        }
        else if (_remaining <= 0)
        {
            // Пустой кадр: ни одного касания.
            changed = _active.Count > 0;
            _active.Clear();
            return changed;
        }

        foreach (var s in slots)
        {
            if (_remaining <= 0)
            {
                break;
            }

            _remaining--;
            if (s.Tip)
            {
                _seen.Add(s.Id);
                changed |= Set(s);
            }
            else
            {
                _seen.Remove(s.Id);
                changed |= _active.Remove(s.Id);
            }
        }

        if (_remaining <= 0)
        {
            // Кадр завершён: всё, чего в нём не было, отпущено.
            foreach (uint id in _active.Keys.Where(id => !_seen.Contains(id)).ToList())
            {
                _active.Remove(id);
                changed = true;
            }
        }

        return changed;
    }

    /// <summary>Снять все контакты (устройство удалено или давно молчит).</summary>
    public bool Clear()
    {
        bool changed = _active.Count > 0;
        _active.Clear();
        _seen.Clear();
        _remaining = 0;
        return changed;
    }

    private bool Set(TouchSlot s)
    {
        double x = Math.Clamp(s.X, 0, 1), y = Math.Clamp(s.Y, 0, 1);
        if (_active.TryGetValue(s.Id, out var old))
        {
            if (old == (x, y))
            {
                return false;
            }
        }
        else if (_active.Count >= MaxContacts)
        {
            return false;
        }

        _active[s.Id] = (x, y);
        return true;
    }
}
