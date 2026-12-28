# Space.tools (Backpack) license status

The program, the plugin SDK (`Backpack.Sdk.dll`) and the seven plugins from the creator are under the author's own license:
`LICENSE.md` (English, prevails) and `LICENSE.uk.md` (Ukrainian), both next to the program and in the root of the
[repository](https://github.com/soobshoob/Backpack). The program is source available.

Orientation only, the text of the license applies: free to use, copy, change and share for any purpose, including work inside
a company; not for sale; only the author may offer paid installation, setup or support; the name and the author stay; modified versions are marked and shared
under the same terms. A plugin you write yourself without code of this program can be under any license.

`tools/verify-package.ps1` checks that the package carries both texts unchanged.

## Since when

- **0.5.0-preview.1** is the first version under the author's own license.
- 0.4.0-preview.6, preview.7 and preview.8 were published with the core under the
  [Mozilla Public License 2.0](https://www.mozilla.org/MPL/2.0/) and the SDK and plugins from the creator under PolyForm
  Strict 1.0.0. The same goes for the source code of this repository before the change.
- 0.3.0-preview.1 … 0.4.0-preview.5 were published under the
  [PolyForm Strict License 1.0.0](https://polyformproject.org/licenses/strict/1.0.0).

Copies people already received keep the terms they came with: those packages, their checksums and tags are left as they were.

## Third-party components

Third-party components keep their own licenses and are not relicensed: see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
The package ships their license texts in `Licenses\`.

| Component | License | Distributed | Compatible with shipping inside Backpack |
|---|---|---|---|
| Inter 4.1 (font) | SIL OFL 1.1 | yes, embedded | yes: OFL allows bundling with software; the license text is included |
| Spectral (font) | SIL OFL 1.1 | yes, embedded | yes: license text included |
| Lucide 1.59.0 icons, including the `backpack` icon used as the Backpack mark (from lucide-react 0.468.0, same geometry), some derived from Feather | ISC; Feather icons — MIT | yes, path data compiled in | yes: permissive; both notices are included (THIRD-PARTY-NOTICES.md, Licenses/Lucide-LICENSE.txt) |
| .NET 10 runtime, WPF, Windows Forms | MIT (+ .NET third-party notices) | yes, self-contained | yes: license and notices are included |
| xunit, Microsoft.NET.Test.Sdk, JsonSchema.Net | Apache-2.0 / MIT | no (tests only) | not shipped |
| Keyviz | GPL-3.0 | no | no code, data or images are copied |

These licenses allow shipping the components with a program that must not be sold: they are permissive (OFL for the fonts),
and LICENSE.md does not restrict the rights they give (term 8). There is no GPL or AGPL code. Keycap and mouse renderers, help images and review sheets are rendered by Backpack's own code.

## Still to be decided by the owner

1. **Copyright holder name.** `soobshoob` is used in `NOTICE` and the assembly metadata. If the legal holder is a different
   person or entity, replace it there; the license texts stay unchanged.
2. **Repository for releases and updates** (`owner/repository`), **support addresses**, the published plugin registry URL —
   see `docs/release/GITHUB-SETUP.md`.
3. **Code signing**: packages are unsigned; Windows may warn about them.
