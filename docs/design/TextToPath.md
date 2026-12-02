# Native text-to-path prototype

`ITextPathService` creates a `PathF` from native glyph outlines without adding
a Skia dependency. The platform implementation is
`Microsoft.Maui.Graphics.Platform.PlatformTextPathService`; the standalone
Win2D backend exposes `Microsoft.Maui.Graphics.Win2D.W2DTextPathService`.

```csharp
var service = new Microsoft.Maui.Graphics.Platform.PlatformTextPathService();
var path = service.GetTextPath("MAUI\nText Path", Font.DefaultBold, 72);
path.Move(12, 12);
canvas.ClipPath(path, WindingMode.NonZero);
canvas.FillRectangle(0, 0, 600, 300);
```

The result is independent of the service and can be filled, stroked, transformed,
or used for clipping. Use `NonZero` winding to preserve glyph counters (holes).
Existing text drawing and measurement APIs are unchanged.

## Contract

- Coordinates use the top-left origin of the native text layout, not the
  baseline. Glyph ink can overhang that box.
- Explicit line breaks start new lines; lines are left-aligned and not wrapped.
- Null or empty text and finite non-positive sizes return an empty path.
- NaN and infinite sizes throw `ArgumentOutOfRangeException`.
- A null font selects the native default. Font names use each Graphics backend's
  existing font resolver, not necessarily a MAUI registered font alias.
- Glyphs without vector outlines contribute no geometry.

## Native backends and limits

| Backend | Conversion |
| --- | --- |
| Android API 34+ | `Paint.GetTextPath` and `PathIterator`; lines, quadratics and cubics are preserved, conics are approximated by cubics |
| Older Android | `Paint.GetTextPath` and `PathMeasure`; sampled polylines instead of curves |
| iOS, Mac Catalyst, macOS | CoreText layout, per-run fallback fonts and `CTFont.GetPathForGlyph`; CoreGraphics curves are copied into `PathF` |
| Windows / Win2D | `CanvasTextLayout`, `CanvasGeometry.CreateText`, and geometry simplified to cubics and lines |

This is not a pixel-identical replacement for Skia's text API. Native shaping,
font fallback, metrics and hinting differ. Apple and Android resolve numeric
weights through regular/bold face selection; intermediate or variable font
weights are not supported precisely. Apple oblique requests select an italic
face when available. A font without the requested face can fall back.

Tabs, attributed text, wrapping, alignment options, variable font axes and
color glyph layers are outside this prototype. In particular, Android extracts
whole lines with `Paint.GetTextPath` rather than replaying the layout's bidi
runs; mixed-direction and RTL text require additional work before claiming
equivalence to native text rendering. Bitmap/color emoji may be absent or
represented by monochrome outlines.

`IStringSizeService` provides a useful comparison box, not a guarantee that all
glyph ink is contained in it. Apple path face selection can differ from the
existing measurement and `DrawString` helpers, which do not apply weight/style
traits. The Skia backend is intentionally unchanged.

## Sandbox and manual validation

The [Sandbox page](../../src/Controls/samples/Controls.Sample.Sandbox/MainPage.xaml)
offers multiline input, a size slider, regular/bold/italic selection, and
clipped-gradient, fill and outline modes. The top rendering uses the new path;
the bottom rendering uses existing native text drawing. Status text and
`SANDBOX: TextPath` logs show contour counts, points, bounds and measured size.

Manual checks still required:

1. Start the Sandbox on Android below and above API 34, iOS, Mac Catalyst and
   Windows. Check that `MAUI` produces visible contours and the gradient/stripes
   remain inside the glyphs.
2. Enter `O8B`, verify holes stay clear in fill/clip modes, and inspect curves
   at large sizes, especially the older Android polyline approximation.
3. Try empty input, spaces, multiple lines, blank lines, CRLF input, and sizes
   from 8 to 160. Compare positioning with the native reference.
4. Compare regular/bold/italic and native font names; verify Apple face
   selection separately from its unchanged native reference.
5. Try accented characters, ligatures, CJK, emoji and mixed-direction text.
   Record missing outlines and the documented Android bidi limitation.
6. Exercise the standalone Win2D service and the macOS/AppKit target separately.

Focused device tests were added but not executed. Compilation is not behavioral
verification; clipping, shaping, platform fallback and device rendering remain
pending manual validation.
