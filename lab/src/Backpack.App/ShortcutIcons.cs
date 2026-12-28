using System.IO;
using Backpack.Visual.Brand;
using Backpack.Visual.Settings;

namespace Backpack.App;

/// <summary>
/// Значок собственных ярлыков программы (рабочий стол, «Пуск», закреплённый на панели задач) — цветной или чёрно-белый (0.5.0).
/// Меняются только существующие ярлыки, которые запускают именно этот exe, и только когда значок отличается. Чёрно-белый ICO
/// лежит рядом с настройками. Ошибка (например, Windows Script Host отключён политикой) оставляет ярлык как был.
/// </summary>
internal static class ShortcutIcons
{
    private static readonly string[] Names = ["Space.tools.lnk", "Backpack.lnk"];

    public static void Apply(bool mono, string dataDirectory)
    {
        try
        {
            string exe = Environment.ProcessPath ?? "";
            string icon = exe;
            if (mono)
            {
                bool light = UiTheme.TaskbarIsLight();
                icon = Path.Combine(dataDirectory, light ? "icon-black.ico" : "icon-white.ico");
                if (!File.Exists(icon))
                {
                    File.WriteAllBytes(icon, LogoArt.Ico(LogoArt.IconSizes, color: UiTheme.MonoIconColor(light)));
                }
            }

            string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string[] folders =
            [
                Environment.GetFolderPath(Environment.SpecialFolder.Programs), Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Path.Combine(roaming, "Microsoft", "Internet Explorer", "Quick Launch", "User Pinned", "TaskBar"),
            ];
            var links = folders.SelectMany(f => Names.Select(n => Path.Combine(f, n))).Where(File.Exists).ToList();
            if (links.Count == 0 || Type.GetTypeFromProgID("WScript.Shell") is not { } type)
            {
                return;
            }

            dynamic shell = Activator.CreateInstance(type)!;
            string wanted = icon + ",0";
            foreach (string path in links)
            {
                dynamic link = shell.CreateShortcut(path); // существующий файл открывается для изменения
                string now = link.IconLocation;
                bool same = string.Equals(now, wanted, StringComparison.OrdinalIgnoreCase) || (!mono && now is "" or ",0");
                if (!same && string.Equals((string)link.TargetPath, exe, StringComparison.OrdinalIgnoreCase))
                {
                    link.IconLocation = wanted;
                    link.Save();
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
        }
    }
}
