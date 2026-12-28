# Space.tools 0.5.0-preview.1

Prerelease. Windows 10/11 x64, self-contained. **Not digitally signed**: Windows SmartScreen may warn; check the SHA-256 checksums.

## Backpack is now Space.tools

The program joins the Space family (Space.explore, Space.desk, Space.pdf) and is called **Space.tools (Backpack)**. The backpack icon
stays, in the family's colours. `Backpack.exe`, `%APPDATA%\Backpack`, the file formats, the autostart entry and the plugin SDK keep
their names, so an update keeps your settings, profiles and plugins. The installer replaces the old Start menu and desktop shortcuts.

## New license

From this version the program, the plugin SDK and the plugins from the creator are under the author's own license, `LICENSE.md` and
`LICENSE.uk.md`: free to use, copy, change and share, also at work; not for sale; only the author may offer paid
installation, setup or support. It replaces the Mozilla Public License 2.0 of the core and
PolyForm Strict of the SDK and plugins. Versions published before keep their terms.

## The look of the family by default

- Sapphire colours on a neutral dark or light base, Liquid Glass surfaces, Acrylic with 45 % transparency, no glow, the standard font.
- New keycap and mouse style **Space Sapphire**; blue frames for Lens, Focus, cursor magnifier and Snapshot Overlay; blue as the
  first drawing colour.
- App settings → Appearance → **App icon** → Black and white turns the colour of the icon off, on the program's shortcuts too.
- **When you update:** a default look you never changed is replaced once. Anything you changed yourself stays. The old look is still
  there: colours “Backpack Emerald”, surface style “Backpack Neon”, style “Backpack Neon Emerald”, font Spectral.

## Fixed

- **Lens frame was cut by rectangular edges.** The ring and its glow are now free geometry around the image and follow the rounded corners.
- **The ring slipped under the image while the lens was moved or released.** The magnifier window is always placed directly below the frame.
- **Black lens on a monitor whose scaling differs from the main one** (for example 125 % next to 150 %). On such monitors the
  program draws the lens itself from a copy of the source area. While the source lies under the lens, the lens window is excluded
  from screen capture there, so screen recordings of that monitor then do not show the lens.

## Also new

- Default hotkeys for the plugins from the creator: Lens Ctrl+Alt+Shift+X, Focus Ctrl+Alt+Shift+F, timer Ctrl+Alt+Shift+T, cursor
  magnifier while held Ctrl+Alt+Shift+Z. A hotkey works once its plugin is turned on.
- The active keyboard layout is the second keycap label of a new installation.
- Releases can be started by a button: Actions → Release → Run workflow.

## Known limitations

- The installer and the package are unsigned.
- This version was checked by automated tests and a silent install on GitHub Actions, not by hand on a Windows desktop.
- The help is not translated into the 16 newer interface languages (English text with a notice).
- Pictures in the help are rendered with demonstration data.
