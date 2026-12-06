using System.IO;
using Backpack.Visual.Settings;

namespace Backpack.Visual.Tests;

/// <summary>
/// «Инструмент включён» для кейкапов: при запуске с выключенным инструментом окно оверлея не показывается. Запуск, переключатель
/// и команда показа решают видимость одним правилом <see cref="AppPreferences.KeycapsOverlayVisible"/>.
/// </summary>
public class ToolEnabledStartupTests
{
    private static AppPreferences With(bool keycaps, DisplayParts hide = DisplayParts.All) =>
        AppPreferences.Default with { Tools = ToolToggles.Default with { Keycaps = keycaps }, HideParts = hide };

    [Fact]
    public void Disabled_keycaps_tool_keeps_the_overlay_hidden_whatever_the_display_state()
    {
        Assert.False(With(false).KeycapsOverlayVisible(displayVisible: true));
        Assert.False(With(false).KeycapsOverlayVisible(displayVisible: false));
        Assert.False(With(false, DisplayParts.None).KeycapsOverlayVisible(displayVisible: false));
    }

    [Fact]
    public void Enabled_keycaps_tool_follows_the_show_command()
    {
        Assert.True(With(true).KeycapsOverlayVisible(displayVisible: true));
        Assert.False(With(true).KeycapsOverlayVisible(displayVisible: false));
        Assert.True(With(true, DisplayParts.Mouse).KeycapsOverlayVisible(displayVisible: false));
        Assert.True(AppPreferences.Default.KeycapsOverlayVisible(displayVisible: true));
    }

    [Fact]
    public void Disabled_keycaps_tool_survives_a_restart_and_hides_the_overlay_at_startup()
    {
        string dir = Path.Combine(Path.GetTempPath(), "Backpack.Visual.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string path = Path.Combine(dir, "app.json");
            var store = AppPreferencesStore.Load(path);
            store.Update(p => p with { Tools = p.ToolsOrDefault with { Keycaps = false } });

            // Запуск: App читает app.json и решает видимость до первого показа окна (показ при запуске всегда «включён»).
            var restarted = AppPreferencesStore.Load(path);
            Assert.False(restarted.Unreadable);
            Assert.False(restarted.Current.ToolsOrDefault.Keycaps);
            Assert.False(restarted.Current.KeycapsOverlayVisible(displayVisible: true));

            // Переключатель снова включает инструмент — оверлей виден.
            restarted.Update(p => p with { Tools = p.ToolsOrDefault with { Keycaps = true } });
            Assert.True(restarted.Current.KeycapsOverlayVisible(displayVisible: true));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
