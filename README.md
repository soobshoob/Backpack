<p align="center"><img src="docs/brand/backpack-logo-512.png" width="96" alt="Space.tools"></p>
<h1 align="center">Space.tools</h1>
<p align="center">(Backpack)</p>

Space.tools, known until 0.5.0 as Backpack, is a toolkit for clear presentations, tutorial videos and screen demos on Windows 10 and 11 (x64): it shows the
keys and mouse buttons you press, and its plugins add drawing, a lens, focus, a cursor magnifier, a timer and a floating screen snapshot.

It belongs to the Space family: [Space.explore](https://github.com/soobshoob/Space.explore) (file manager),
[Space.desk](https://github.com/soobshoob/Space.desk) (desktop shell) and [Space.pdf](https://github.com/soobshoob/Space.pdf)
(PDF editor). These are personal programs: one person says what is needed, AI does the development.

![Space.tools main window, Home page, in the default look](docs/images/main-window.png)

## The core

- **Keys**: keycaps in six renderers — neon (**Space Sapphire**, the default, and **Backpack Neon Emerald**), low profile, laptop, PBT, minimal
  and volumetric — combinations, a second label for another keyboard layout, labels for Windows, macOS and Linux
  keyboards; on the primary monitor, a selected one, several, or the one under the pointer.
- **Mouse**: clicks, side buttons and scroll direction on an icon next to the pointer and in the keycap row. The Windows
  pointer itself is never replaced.
- **Dynamic privacy**: input is hidden while the focus is in a field that reports itself as a password field (UI
  Automation `IsPassword`) or in apps you list. Windows has no universal way to recognize password fields — see the help.
- **Commands and hotkeys** for every action; **profiles and styles**; themes (Emerald, Classic, Sapphire, Amber; light,
  dark or as in Windows; Standard, Liquid Glass or Neon surfaces); built-in help.
- **Start with Windows** (optional): Space.tools starts in the tray when you sign in, also as a portable copy, without
  administrator rights. A second start opens the running copy instead of a new one.
- **Plugins**: `.bppkg` packages run in their own process and only after you confirm trust; Space.tools draws their
  windows, so a plugin never receives screen images, drawings or text you type.

| Keycaps | Mouse indicator |
|---|---|
| ![Keycaps showing Ctrl+Shift+P and Alt+Tab](docs/images/keycaps.png) | ![Mouse indicator next to the pointer and in three states](docs/images/mouse-indicator.png) |

![Keycap styles page with the Space Sapphire style selected and a live preview](docs/images/keycap-styles.png)

## Default look

A new installation uses the look of the Space family: Sapphire colours with the Liquid Glass surface style, light or dark as in
Windows, the Acrylic material with 45 % transparency, the Space Sapphire keycaps and mouse icon, and the active keyboard layout as
the second keycap label. Frames of the plugins are the same blue. The plugins from the creator come with hotkeys (Lens
Ctrl+Alt+Shift+X, Focus Ctrl+Alt+Shift+F, timer Ctrl+Alt+Shift+T, cursor magnifier Ctrl+Alt+Shift+Z, snapshot Ctrl+Alt+Shift+S).
“Reset section” returns these values. The former look, Backpack Neon Emerald, can still be chosen; an update replaces it only where
you never changed anything, and never touches the theme, fonts, styles or profiles you chose yourself.

![Appearance page with the default settings](docs/images/interface-theme.png)

## The seven plugins from the creator

They ship with Space.tools turned off (Plugins → turn on) and are also the SDK samples (`lab/samples`).

| Plugin | What it does |
|---|---|
| **Drawing** | temporary drawing over any app: smart pen that recognizes lines, rectangles, ellipses, polygons, **arcs** and **angles** (with the angle in degrees while you draw), shapes with Shift/Alt, arrows, text, numbered steps, select / resize / rotate, undo and screenshots |
| **Layout indicator** | shows the keyboard layout when it changes |
| **Lens** | a live magnifier of a chosen area that you can move and resize smoothly |
| **Focus** | dims everything except the area you choose |
| **Cursor magnifier** | magnifies the area around the pointer while a hotkey is held, following the pointer, or pinned |
| **Presentation timer** | a countdown panel for talks |
| **Snapshot overlay** | a still snapshot of a screen area in a floating window on top: move, resize, double-click or Space to expand it almost to full screen and back — e.g. a drawing next to your CAD model on one monitor ([details](docs/plugins/snapshot-overlay.md)) |

![Plugins page with the seven plugins from the creator](docs/images/plugins.png)

The illustrations are rendered from the program's own windows and overlay elements with demonstration data — no capture of
a desktop and no personal data. Window surfaces use Acrylic in the application; Windows does not hand the system material
to a rendered image, so a dark backdrop stands in for it.

## Languages

The interface is available in English, Ukrainian, German, French, Spanish, Italian, Portuguese, Dutch, Polish, Czech,
Hungarian, Romanian, Swedish, Danish, Norwegian Bokmål, Finnish, Lithuanian, Greek and Russian. The built-in help is in
English, Ukrainian and Russian; in the other languages it shows the English text with a notice.

## Privacy

Key presses are shown on screen and kept only in memory. Settings, profiles and diagnostics contain no typed text, key
codes, key sequences, pointer positions or screen content. Space.tools needs no administrator rights, does not inject input,
and never downloads or runs updates by itself. Plugins are programs: turn on only plugins you trust
([ADR-0001](docs/plugins/ADR-0001-plugin-trust.md)).

## Install

**Installer** (from 0.4.0-preview.8): download `Backpack-<version>-win-x64-setup.exe` from
[Releases](https://github.com/soobshoob/Backpack/releases) and run it. It installs for your user without administrator
rights (`%LOCALAPPDATA%\Programs\Backpack`), adds a Start menu entry and keeps your settings when you update or uninstall.
Compare its SHA-256 with the `.sha256` file next to it if you like.

**Portable**:

1. Download the newest `Backpack-<version>-win-x64.zip` from [Releases](https://github.com/soobshoob/Backpack/releases)
   and check its SHA-256 against `SHA256SUMS.txt` attached to the same release. Current versions are **prereleases**.
2. Unpack it anywhere and run `Backpack.exe`. The .NET runtime is included; nothing else needs to be installed.

Neither is **digitally signed**, so Windows SmartScreen may show a warning (“More info” → “Run anyway”).

Settings are kept in `%APPDATA%\Backpack`. For portable mode put an empty file `Backpack.portable` next to `Backpack.exe`.
Start without plugins: `Backpack.exe --no-plugins`. Settings of 0.4.0-preview.6 and earlier are not read by
0.4.0-preview.7 and later; see the [release notes](docs/release/RELEASE-NOTES-0.4.0-preview.8.md).

The program is still `Backpack.exe`, and its settings stay in `%APPDATA%\Backpack`: an update from Backpack keeps everything.

## Build from source

Requirements: Windows 10/11 x64 and the .NET 10 SDK (tested with 10.0.401). PowerShell 7 for the packaging scripts.

```powershell
dotnet build lab/Backpack.slnx -c Release
dotnet test  lab/Backpack.slnx -c Release
dotnet run --project lab/src/Backpack.App
```

Plugins build separately, for example
`dotnet build lab/samples/Drawing/Drawing.csproj -c Release`, and are packed by `tools/pack-plugin.ps1`.
`tools/package-release.ps1 -ReleaseDate <yyyy-mm-dd>` builds the portable package and `tools/verify-package.ps1 -Zip <zip>`
checks it. Releases are built by GitHub Actions: Actions → Release → Run workflow, or a version tag ([RELEASING](docs/release/RELEASING.md)).
`Backpack.exe --lab --render-readme-images=docs\images` renders the illustrations above.

## Documentation

- Built-in help: [English](docs/help/en/README.md), [Ukrainian](docs/help/uk/README.md), [Russian](docs/help/ru/README.md)
- Plugin SDK and manifest: [docs/plugins/README.md](docs/plugins/README.md), [manifest schema](docs/plugins/backpack-plugin-manifest.schema.json)
- Plugin catalog (submit your plugin by pull request): [registry/README.md](registry/README.md)
- Settings formats: [docs/settings](docs/settings); release notes and licenses: [docs/release](docs/release)
- Phase reports: [lab/docs](lab/docs)

## Contributing and security

See [CONTRIBUTING.md](CONTRIBUTING.md). Report vulnerabilities privately as described in [SECURITY.md](SECURITY.md).

## License

Space.tools (Backpack) is **source available**: free to use, copy, change and share, also at work; it must not be sold, and
only the author may offer paid installation, setup or support. The terms: **[LICENSE.md](LICENSE.md)** (English, prevails) ·
**[LICENSE.uk.md](LICENSE.uk.md)** (Ukrainian).

They cover the program, the plugin SDK and the plugins from the creator from version 0.5.0-preview.1; earlier versions keep the
terms they were published with ([LICENSING.md](LICENSING.md)). A plugin you write yourself can have any license. Third-party
components keep theirs: [THIRD-PARTY-NOTICES](docs/release/THIRD-PARTY-NOTICES.md).

## Українською

Space.tools (Backpack) показує на екрані натиснуті клавіші й кнопки миші, а плагіни додають малювання, лінзу, фокус, лупу біля
курсора, таймер і знімок поверх вікон. Це персональна програма: людина каже, що їй потрібно, а розробляє ШІ.

**Встановлення** (безкоштовно, без прав адміністратора; Windows 10 або 11, 64-біт):

1. Завантажте `Backpack-<версія>-win-x64-setup.exe` зі сторінки [Releases](https://github.com/soobshoob/Backpack/releases) і запустіть.
   Або візьміть `.zip`, розпакуйте в будь-яку папку й запустіть `Backpack.exe`. Окремо .NET ставити не треба.
2. Файли не мають цифрового підпису, тож Windows може попередити: «Докладніше» → «Усе одно запустити».

**Налаштування:**

1. Відкрийте програму зі значка в треї. Мову вибирають у налаштуваннях програми.
2. На сторінках клавіш і миші виберіть стиль, місце на екрані й монітор.
3. На сторінці «Плагіни» увімкніть потрібні: спочатку всі вимкнені.
4. Налаштування лежать у `%APPDATA%\Backpack`. Щоб вони були поруч із програмою, створіть біля `Backpack.exe` порожній файл
   `Backpack.portable`.

Докладніше — у [довідці](docs/help/uk/README.md).

**Ліцензія:** код відкритий для перегляду й змін (source available). Користуватися, змінювати й ділитися можна безкоштовно, також
на роботі; продавати не можна. Платне встановлення, налаштування чи підтримку може пропонувати лише автор. Умови: [LICENSE.uk.md](LICENSE.uk.md), головний текст — [LICENSE.md](LICENSE.md).

Author: [soobshoob](https://github.com/soobshoob)
