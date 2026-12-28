using Backpack.Visual.Settings;

namespace Backpack.Visual.Styles;

/// <summary>
/// Фирменные пресеты «Backpack Neon Emerald» (Phase 4I) — кейкапы и значок мыши в одном характере с оформлением Backpack Neon +
/// Emerald: почти чёрная поверхность с изумрудным оттенком, тонкий изумрудный контур, мягкое свечение, светлые подписи.
/// Цвета — те же константы, что у палитры интерфейса <see cref="UiPalettes.Emerald"/>, но записаны в стиль значениями: смена
/// темы приложения выбранные кейкапы и мышь не перекрашивает. Толщина контура, скругление и интенсивность свечения согласованы
/// между кейкапом и мышью.
/// <para>
/// Чистая установка и «Сбросить раздел» выбирают эти пресеты (<see cref="Starter"/>). Существующие настройки не меняются:
/// <see cref="AppearanceSettings.Default"/> остаётся прежним, потому что из него читаются отсутствующие поля старых файлов.
/// </para>
/// </summary>
public static class BrandStyles
{
    public const string Name = "Backpack Neon Emerald";
    public const string KeycapId = "backpack.neon.emerald";
    public const string MouseId = "backpack.mouse.neon-emerald";

    /// <summary>Пресеты семьи Space (0.5.0): те же контуры, синий вместо изумрудного, нейтральная основа, без свечения.</summary>
    public const string SpaceName = "Space Sapphire";
    public const string SpaceKeycapId = "backpack.neon.sapphire";
    public const string SpaceMouseId = "backpack.mouse.neon-sapphire";

    /// <summary>Свечение по умолчанию (0…1) — одно для кейкапа и мыши.</summary>
    public const double Glow = 0.6;

    private static ThemeColor Rgb(uint rgb, byte a = 0xFF) => new((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, a);

    /// <summary>Почти чёрная поверхность с лёгким изумрудным оттенком (темнее фона окна Emerald 0x111513).</summary>
    public static ThemeColor Surface => new(0x0B, 0x12, 0x0F);

    public static ThemeColor Line => Rgb(UiPalettes.Emerald.Glow);

    public static ThemeColor Text => Rgb(UiPalettes.Emerald.Text);

    public static AppearanceSettings Keycap { get; } = AppearanceSettings.Default with
    {
        KeycapStyleId = null,
        Renderer = KeycapRenderer.Neon,
        Primary = Surface,
        Secondary = Line,          // умеренная заливка нажатой грани
        TextColor = Text,
        BorderEnabled = true,
        BorderWidth = 1.25,
        BorderColor = Line,
        Radius = 0.4,
        BackgroundEnabled = false, // группа без подложки: свечение не прячется под плашкой
        UseGradient = false,
        Glow = Glow,
    };

    public static MouseVisual Mouse { get; } = MouseVisual.Default with
    {
        StyleId = null,
        Renderer = MouseRenderer.Neon,
        BodyColor = Surface,
        IconForeground = Line,
        IconAccent = Line,
        IconBackground = new ThemeColor(0, 0, 0, 0),
        WheelArrowColor = Rgb(0x8FF5D2),
        ClickColor = Rgb(UiPalettes.Emerald.Glow, 0x59),
        OutlineWidth = 2.0,
        Glow = Glow,
    };

    public static AppearanceSettings SpaceKeycap { get; } = Keycap with
    {
        Primary = new ThemeColor(0x1B, 0x1C, 0x1F),
        Secondary = Rgb(UiPalettes.Sapphire.Glow),
        TextColor = new ThemeColor(0xF2, 0xF4, 0xF7),
        BorderColor = Rgb(UiPalettes.Sapphire.Glow),
        Glow = 0,
    };

    public static MouseVisual SpaceMouse { get; } = Mouse with
    {
        BodyColor = new ThemeColor(0x1B, 0x1C, 0x1F),
        IconForeground = Rgb(UiPalettes.Sapphire.Glow),
        IconAccent = Rgb(UiPalettes.Sapphire.Glow),
        WheelArrowColor = Rgb(0xB9D3FF),
        ClickColor = Rgb(UiPalettes.Sapphire.Glow, 0x59),
        Glow = 0,
    };

    /// <summary>Прежний шрифт чистой установки (Backpack Neon Emerald): встроенный Spectral и в интерфейсе, и на кейкапах.</summary>
    public static FontSettings PreviousFonts { get; } = new(FontSettings.Spectral, FontSettings.Spectral);

    /// <summary>
    /// Настройки чистой установки, нового профиля и сброса: значения по умолчанию с кейкапами и мышью семьи Space и стандартным шрифтом.
    /// </summary>
    public static LabSettings Starter => s_starter ??= CreateStarter(); // лениво: каталог стилей сам ссылается на пресеты

    private static LabSettings CreateStarter()
    {
        var s = WithBrand(LabSettings.Default);
        // Круг щелчка у указателя стиль не хранит (это настройка пользователя) — у чистой установки он синий, как мышь.
        // Вторая подпись — активная раскладка (0.4.0-preview.8): в новом файле настроек поле записывается, прежний выбор не меняется.
        return s with
        {
            Labels = SecondaryLabelSettings.Default with { Mode = SecondaryLabelMode.ActiveLayout },
            Appearance = s.Appearance with { Mouse = s.Appearance.MouseLook with { ClickColor = SpaceMouse.ClickColor } },
        };
    }

    private static LabSettings? s_starter;

    /// <summary>Применить фирменные кейкапы и мышь (только стили — включение инструментов и плагинов не меняется).</summary>
    public static LabSettings WithBrand(LabSettings s)
    {
        var withKeycap = StyleOps.Apply(s, BuiltInStyles.Find(SpaceKeycapId)!);
        return StyleOps.Apply(withKeycap, BuiltInStyles.Find(SpaceMouseId)!);
    }

    /// <summary>
    /// Разовая замена прежнего оформления чистой установки (см. AppPreferencesStore, v6): кейкапы, мышь и шрифт — каждое отдельно и
    /// только если оно осталось нетронутым; размер, раскладка и остальные настройки не меняются.
    /// </summary>
    public static LabSettings Modernize(LabSettings s)
    {
        if (s.Appearance.KeycapStyleId == KeycapId && StyleOps.Matches(s, BuiltInStyles.Find(KeycapId)!))
        {
            s = StyleOps.Apply(s, BuiltInStyles.Find(SpaceKeycapId)!);
        }

        if (s.Appearance.MouseLook.StyleId == MouseId && StyleOps.Matches(s, BuiltInStyles.Find(MouseId)!))
        {
            bool click = s.Appearance.MouseLook.ClickColor == Mouse.ClickColor;
            s = StyleOps.Apply(s, BuiltInStyles.Find(SpaceMouseId)!);
            if (click)
            {
                s = s with { Appearance = s.Appearance with { Mouse = s.Appearance.MouseLook with { ClickColor = SpaceMouse.ClickColor } } };
            }
        }

        return s.FontsOrDefault == PreviousFonts ? s with { Fonts = FontSettings.Default } : s;
    }
}
