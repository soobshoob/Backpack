# Backpack 0.4.0-preview.8

Prerelease. Windows 10/11 x64, portable, self-contained. **Not digitally signed** — Windows SmartScreen may warn; check
the SHA-256 in `SHA256SUMS.txt`.

## Default look of a new installation

A new installation, “Reset section” and “Reset all” now use the look tuned in preview.7:

- Backpack Emerald colours with the Backpack Neon surface style, light or dark as in Windows;
- the **Acrylic** window material with **25 %** transparency (preview.7: Mica, 44 %);
- the built-in Spectral font for headings and keycap labels; Neon Emerald keycaps and mouse icon;
- the **active keyboard layout** as the second keycap label;
- emerald frames for the Lens (5 px, glow) and Focus plugins;
- hotkeys for the plugins from the creator: Lens Ctrl+Alt+Shift+X, Focus Ctrl+Alt+Shift+F, timer start / pause
  Ctrl+Alt+Shift+T, cursor magnifier while held Ctrl+Alt+Shift+Z. A hotkey works once its plugin is turned on.

Settings you saved are not changed by the update; commands you have not bound simply get these hotkeys.

## Fixed

- **Lens frame was cut by rectangular edges.** The emerald ring and its glow were laid out in an element exactly the size of
  the image, so WPF clipped the outer half of the ring and the glow to a rectangle (square corners). The ring and the glow
  are now free geometry around the image: the ring follows the rounded corners, the glow goes outward only and no longer
  hazes the magnified image.
- **The ring slipped under the image while the lens was moved or released.** The magnifier window could end up above the
  frame window; it is now always placed directly below the frame, so the ring is the real border on every side.
- **Black lens on a monitor whose scaling differs from the main one** (for example 125 % next to 150 %). The Windows
  magnifier control does not draw there (no magnification at first, a black picture after the window moves); on such
  monitors Backpack now draws the lens itself from a copy of the source area. While the source lies under the lens, the
  lens window is excluded from screen capture there to avoid an image of itself — screen recordings of that monitor then
  do not show the lens.

## Known limitations

- The package is unsigned.
- In the self-drawn mode a hover handle of the lens that lies over the source can appear in the magnified image.
- The help is not translated into the 16 newer interface languages (English text with a notice).
