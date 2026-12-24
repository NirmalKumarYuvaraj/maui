# .NET MAUI net11 chunk tracker

Current baseline: `fd090873defe1e13dff6b2181cc4a15282157c4b` from `https://github.com/dotnet/maui.git`, branch `net11`.

Carry this tracker forward from the latest dated `maui-audit-net11-*` worktree into the next daily worktree. Keep prior dated reports in their original worktrees and preserve links to them. When the baseline changes, retain previous rows in a history section, including their SHA and report links; their chunks require revalidation before they can be `Completed` on the new baseline. Inspect `In Progress` and `Blocked` entries before resuming; do not silently skip blocked work.

For a `Blocked` row, the SHA identifies the checkout where setup failed, not a tested commit.

| Chunk | Source path | Status | Audit date | Upstream SHA | Confirmed issues | Report |
| ---: | --- | --- | --- | --- | ---: | --- |
| 0 | `src/Graphics/src/Graphics/Text` | Not Started | - | - | 0 | - |
| 1 | `src/Graphics/src/Graphics` (PathF, PathBuilder, Point, Rect, Size, Matrix) | Not Started | - | - | 0 | - |
| 2 | `src/Graphics/src/Graphics` (Color, Paint, gradients, canvas state) | Not Started | - | - | 0 | - |
| 3 | `src/Graphics/src/Text.Markdig`, `src/Graphics/src/Graphics.Skia` (non-platform logic) | Not Started | - | - | 0 | - |
| 4 | `src/Core/src/Converters`, `src/Core/src/Primitives` | Not Started | - | - | 0 | - |
| 5 | `src/Core/src/Layouts` | Not Started | - | - | 0 | - |
| 6 | `src/Core/src/Graphics`, `src/Core/src/Transforms`, `src/Core/src/Animations` | Not Started | - | - | 0 | - |
| 7 | `src/Core/src/Fonts`, `src/Core/src/ImageSources` (non-platform logic) | Not Started | - | - | 0 | - |
| 8 | `src/Core/src` (WeakEventManager, WeakList, StringExtensions, PropertyMapper, CommandMapper, Extensions) | Not Started | - | - | 0 | - |
| 9 | `src/Controls/src/Core` (`*TypeConverter.cs`, `*Converter.cs`) | Not Started | - | - | 0 | - |
| 10 | `src/Controls/src/Core` (Shapes, Brushes, Geometry) | Not Started | - | - | 0 | - |
| 11 | `src/Controls/src/Core` (Binding, TypedBinding, BindingExpression, MultiBinding, StringFormat) | Not Started | - | - | 0 | - |
| 12 | `src/Controls/src/Core` (Grid, StackLayout, FlexLayout engine, ColumnDefinition/RowDefinition parsing) | Not Started | - | - | 0 | - |
| 13 | `src/Controls/src/Xaml` | Not Started | - | - | 0 | - |
| 14 | `src/Controls/src/SourceGen` | Not Started | - | - | 0 | - |
| 15 | `src/Controls/src/BindingSourceGen` | Not Started | - | - | 0 | - |
| 16 | `src/Controls/src/Core/Shell`, `src/Controls/src/Core/Routing.cs` (routing and URI/route parsing) | Completed | 2026-12-24 | `fd090873defe1e13dff6b2181cc4a15282157c4b` | 5 | [Daily report](../../maui-audit-net11-2026-12-24/audit-reports/2026-12-24/README.md) |
| 17 | `src/Essentials/src/UnitConverters`, `src/Essentials/src/Types/Location.shared.cs`, `src/Essentials/src/Types/LocationTypeConverter.shared.cs`, `src/Essentials/src/VersionTracking`, `src/Essentials/src/Types/Shared/WebUtils.shared.cs` (pure logic only) | Completed | 2026-12-24 | `fd090873defe1e13dff6b2181cc4a15282157c4b` | 5 | [Daily report](../../maui-audit-net11-2026-12-24/audit-reports/2026-12-24/README.md) |
