# Android live theme refresh (per-control)

Status: **Draft / prototype** — branch `feature/android-live-theme-refresh` (from `net11`)

## 1. Problem

On Android, when the app theme changes (system dark mode toggle, or
`Application.UserAppTheme` set at runtime) **native default colors of existing
controls do not update**. Text, tints, ripples, underlines, switch tracks, etc.
stay in the old theme until the Activity is recreated or the app is restarted.

Repro: default `maui` template, comment out the color entries in
`Resources/Styles/Styles.xaml`, run, toggle dark mode → controls keep their
initial native colors. Shell / TabbedPage partially update because they use
MAUI-computed colors (see §3.3).

## 2. Goals / non-goals

**Goals**

- Existing native views pick up the new theme's *native default* colors live,
  without Activity recreation, when the Activity handles `uiMode` itself.
- App-specified colors (`TextColor`, `Background`, `AppThemeBinding`, styles)
  continue to win over native defaults.
- No behavior change for apps that let Android recreate the Activity.
- No measurable cost when the theme does not change.

**Non-goals**

- Changing the template's `ConfigChanges`.
- Switching Material2 ↔ Material3 at runtime.
- Third-party handler support in the first iteration (internal contract only;
  public API is a follow-up on `main`, §9).

## 3. Background / root cause

### 3.1 Two Android paths

| `ConfigChanges.UiMode` on Activity | Android behavior | MAUI action |
|---|---|---|
| **Not declared** | System change → Activity recreated. `AppCompatDelegate.setDefaultNightMode` → `ActivityCompat.recreate` (AppCompat ≥ 1.1). | Expected: none — new handlers/views are created with the new theme. **Must be verified** (§10.5): PR #15449 reported partial updates in this mode (2023). |
| **Declared** (template, Sandbox, TestCases.HostApp) | `OnConfigurationChanged` is called; views are kept. | **Live refresh (this spec).** |

AppCompat (`AppCompatDelegateImpl.updateAppConfiguration`) only recreates when
`(~activityHandlingConfigChange & configChanges) != 0`; otherwise it calls
`updateResourcesConfiguration`, which updates `Resources`, re-applies the
Activity theme (`setTheme` + `applyStyle`), and — when the Activity handles
`uiMode` — calls `activity.onConfigurationChanged(conf)` **and
`decorView.dispatchConfigurationChanged(conf)`**, so every attached `View`
receives `View.onConfigurationChanged` for `UserAppTheme` changes too, not only
for system toggles. Therefore **receiving a configuration callback with a
changed night bit is itself proof the Activity handles `uiMode`** — no manifest
lookup is required.

### 3.2 Why native colors are stale

1. Android views resolve theme attributes (`textColorPrimary`,
   `colorControlActivated`, `colorPrimary`, …) **once, in their constructor**
   via `obtainStyledAttributes`, and store concrete `ColorStateList`s /
   drawables. A configuration change never re-runs that.
2. MAUI caches those constructor-time values to restore them when a property is
   cleared to `null`:

   | Location | Cache |
   |---|---|
   | `ButtonHandler.Android.cs:28` | `_defaultTextColors` |
   | `EntryHandler2.Android.cs:15` | `_defaultHintTextColors` |
   | `PickerHandler.Android.cs:17`, `PickerHandler2.Android.cs:14` | `_defaultHintTextColors` |
   | `TextViewExtensions.cs:18` | `defaultTextColors` (CWT) |
   | `SwitchExtensions.cs:16-17` | track / thumb tint (CWT) |
   | `CheckBoxExtensions.cs:17` | button tint (CWT) |

3. Material controls are created with a per-control
   `MauiMaterialContextThemeWrapper` (`ContextThemeWrapper`). It owns its **own
   `Resources.Theme`**; AppCompat only re-applies the Activity theme. Whether
   the framework rebases wrapper themes on config change is unverified (§10),
   so we rebase them explicitly.
4. `OnConfigurationChanged` (`AppHostBuilderExtensions.Android.cs:70`) only
   updates night mode, raises `IApplication.ThemeChanged`, status bar, density
   and frame. There is no native refresh step.

### 3.3 Why Shell/TabbedPage "work"

`ShellRenderer.DefaultBackgroundColor` etc. (`ShellRenderer.cs:97-111`) are
MAUI colors chosen from `Application.RequestedTheme`, re-applied by
`Shell.OnRequestedThemeChanged` → `AppearanceChanged`. `TabbedPageManager`
does the same. They never read native theme attributes, so they are not
affected by §3.2. `InputView`/`SearchBar` re-raise `TextColor` /
`PlaceholderColor` property changes on theme change but still restore the
stale cached defaults.

## 4. Design overview

The trigger is **Android's own per-view configuration dispatch**, not the
Activity type. MAUI's container views already override
`View.OnConfigurationChanged` (`LayoutViewGroup.cs:182`,
`ContentViewGroup.cs:165`, `MauiScrollView.cs:435`); Android/AppCompat call
it on every attached view when a handled `uiMode` change happens (§3.1). This
works for `MauiAppCompatActivity`, any other `AppCompatActivity`, and
embedding scenarios alike (review feedback on PR #24433, §12).

```
Android: decorView.dispatchConfigurationChanged(newConfig)
  └─ LayoutViewGroup / ContentViewGroup / MauiScrollView.OnConfigurationChanged   [EXISTING, extended]
       └─ PlatformThemeRefresher.OnContainerConfigurationChanged(this)            [NEW]
            └─ for each direct cross-platform child IView:
                 child.Handler is IPlatformThemeRefreshable r
                   → r.RefreshPlatformThemeIfNeeded()   (no-op if night bits unchanged)

MauiAppCompatActivity.OnConfigurationChanged (existing lifecycle handler)
  ├─ application.UpdateNightMode()
  ├─ PlatformThemeRefresher.RefreshWindowChrome(activity, window)                 [NEW]
  │     window background, toolbar, root navigation views
  ├─ application.ThemeChanged()          (AppThemeBinding / RequestedThemeChanged)
  └─ status bar / density / frame (unchanged)
```

Ordering: Android dispatches to the view tree from
`AppCompatDelegateImpl.updateActivityConfiguration` right after
`activity.onConfigurationChanged`, and for system changes from
`ViewRootImpl` after the Activity callback. `ThemeChanged()` therefore may run
**before** the native refresh. This is safe because the native refresh
re-runs the color mappers itself (§5.3 step 3), so app-specified values are
always applied last for each control.

## 5. Components

All new types are `internal` and Android-only (`*.Android.cs` or
`Platform/Android/`).

### 5.1 Change detection — no global tracker

Each refreshable handler stores the night bits it last applied:

```csharp
UiMode _appliedNightMode; // set in ConnectHandler from PlatformView.Context

bool IsThemeStale() =>
    PlatformView?.Context?.Resources?.Configuration is { } c &&
    (c.UiMode & UiMode.NightMask) != _appliedNightMode;
```

- Compares against the **control's own context**, so it is correct per
  Activity / per embedding host and needs no `MauiAppCompatActivity`.
- Only the night bits are compared: orientation, density, car/desk mode do not
  trigger a refresh.
- Idempotent: duplicate callbacks (multiple containers, lifecycle + view
  dispatch, lazy attach) are cheap no-ops.

### 5.2 Theme rebase for `MauiMaterialContextThemeWrapper`

```csharp
public class MauiMaterialContextThemeWrapper : ContextThemeWrapper
{
    readonly int _themeResId;
    UiMode _themeNightMode;

    internal void EnsureThemeUpToDate()
    {
        var night = (Resources?.Configuration?.UiMode ?? 0) & UiMode.NightMask;
        if (night == _themeNightMode)
            return;
        _themeNightMode = night;

        if (OperatingSystem.IsAndroidVersionAtLeast(29))
            Theme?.Rebase();
        else
            Theme?.ApplyStyle(_themeResId, force: true);
    }
}
```

- Night-bit stamping makes it idempotent; many controls share one wrapper via
  `Create(context)`.
- `ContextThemeWrapper.Resources` delegates to the Activity, whose
  configuration is already updated, so a rebase resolves against the new
  `values-night` resources.
- `MauiMaterialContextThemeWrapper.Create` also calls `EnsureThemeUpToDate()`
  so controls created *after* the change but reusing an old wrapper are
  correct.

### 5.3 Handler contract

```csharp
// Core, Android only
internal interface IPlatformThemeRefreshable
{
    // UI thread. No-op when the platform view's night bits are unchanged.
    void RefreshPlatformThemeIfNeeded();
}
```

Implemented by handlers that rely on native theme defaults. Template for every
implementation:

1. Return if `!IsThemeStale()`.
2. `(PlatformView.Context as MauiMaterialContextThemeWrapper)?.EnsureThemeUpToDate()`.
3. Re-resolve native defaults for the new theme (§5.4), replace the cached
   defaults (§5.5), then re-invoke the relevant mappers
   (`UpdateValue(nameof(ITextStyle.TextColor))`, `Background`, …). Mappers
   already implement “null → restore default, non-null → app value”, so
   app-specified colors still win.
4. Store the new `_appliedNightMode`.

A shared internal base helper implements steps 1, 2 and 4 so each handler only
supplies step 3.

### 5.4 Re-resolving native defaults: `ThemeDefaults`

Hand-resolving the attribute chain each widget uses (style → default style
attr → `ColorStateList` XML with `?attr` references) is fragile and differs
between Material2/Material3 and API levels. Instead, harvest defaults from a
**throw-away prototype view** built with the refreshed context:

```csharp
internal static class ThemeDefaults
{
    // Keyed by (Theme instance, night bits, view type). One prototype per
    // control type per theme change — not per control instance.
    internal static ButtonDefaults GetButton(Context context);   // TextColors, BackgroundTintList, StrokeColor, RippleColor, IconTint
    internal static TextViewDefaults GetTextView(Context context); // TextColors, HintTextColors, LinkTextColors
    internal static SwitchDefaults GetMaterialSwitch(Context context); // Track/Thumb tint
    ...
}
```

- Prototype views are never attached; they are dropped after reading.
- Cost: one allocation per control *type* per theme change.
- Guarantees parity with what a freshly inflated control would show (the
  "recreate" behavior we are emulating).
- Where only one attribute is needed and cheap, `GetThemeAttrColor` may be used
  instead (existing pattern in `SwitchExtensions.GetDefaultThumbColorStateList`).

### 5.5 Caches

- Handler fields (`_defaultTextColors`, `_defaultHintTextColors`): overwritten
  in step 3.
- Extension CWTs (`TextViewExtensions`, `SwitchExtensions`,
  `CheckBoxExtensions`): add internal `ResetDefault…(view, newValue)` helpers
  that replace the entry (`AddOrUpdate`). Values stay keyed per view instance.

### 5.6 Reaching every control

**Eager (attached views).** `LayoutViewGroup`, `ContentViewGroup` and
`MauiScrollView` receive `OnConfigurationChanged` from Android. Each refreshes
the handlers of its **direct cross-platform children** (`ILayout` children /
`IContentView.PresentedContent` / scroll content). Every attached MAUI view
sits under one of these containers, so the whole tree is covered in O(n)
with no visual-tree walk and no window lookup.

Platform views that are not children of a MAUI container (navigation/Shell
fragments, toolbar, flyout, CollectionView item holders) are handled by their
owning handler or by `RefreshWindowChrome` (§5.7); CollectionView item
containers can override `OnConfigurationChanged` the same way.

**Lazy (detached views).** Views not attached at that moment (navigation back
stack, unrealized tabs/flyout, recycled CollectionView holders, cached pages)
never get the dispatch. Refreshable handlers subscribe to
`View.ViewAttachedToWindow` in `ConnectHandler` and call
`RefreshPlatformThemeIfNeeded()` there. The base `ViewHandler` does not
subscribe today (only some handlers do, e.g. Entry, DatePicker, Toolbar,
Image), so the shared helper adds/removes this subscription only for
`IPlatformThemeRefreshable` handlers. The check is one enum compare.

### 5.7 Window / chrome

| Item | Handling |
|---|---|
| Decor/window background | `Window.SetBackgroundDrawable` from resolved `android:windowBackground`. Only from the `MauiAppCompatActivity` lifecycle handler — embedding hosts own their window. |
| Status/navigation bar | Already handled by `UpdateStatusBarThemeOnConfigurationChange`. |
| Toolbar (`MaterialToolbar` in navigation root) | `IPlatformThemeRefreshable` on Toolbar handler: title/subtitle text, nav icon tint, overflow tint. |
| Alert/action sheet/prompt dialogs, picker dialogs | Created on demand from the Activity theme → correct automatically once §5.2 is done. Already-open dialogs are out of scope (dismissed by most apps). |
| Shell / TabbedPage | Already MAUI-color driven. Only refresh pieces that use native defaults (e.g. ripple). |

## 6. Per-control inventory

P1 = first prototype milestone.

| Control (handler) | Native view | Theme-derived defaults to refresh | Priority |
|---|---|---|---|
| Label | `MauiTextView` / `MauiMaterialTextView` | text color, link color | P1 |
| Button | `MauiMaterialButton` | text color, background tint, stroke, ripple, icon tint | P1 |
| Entry (1/2) | `MauiAppCompatEditText` / `TextInputLayout` | text, hint, background tint (underline), cursor/handles (API 29+), box stroke | P1 |
| Editor (1/2) | same as Entry | same as Entry | P1 |
| Switch (1/2) | `SwitchCompat` / `MaterialSwitch` | thumb/track tint | P1 |
| CheckBox | `MaterialCheckBox` | button tint | P1 |
| RadioButton (1/2) | `MaterialRadioButton` | button tint, text color | P2 |
| Slider (1/2) | `SeekBar` / Material `Slider` | progress, thumb, track tint | P2 |
| ProgressBar (1/2) | `ProgressBar` / `LinearProgressIndicator` | progress/track tint | P2 |
| ActivityIndicator | `ProgressBar` / `MaterialActivityIndicator` | indicator tint | P2 |
| Picker / DatePicker / TimePicker (1/2) | `MauiPicker` / Material pickers | text, hint, underline (#15524) | P1 |
| SearchBar | `SearchView` | query text/hint, icon tints, underline (#15524) | P1 |
| ImageButton | `ShapeableImageView` | ripple, stroke | P3 |
| Stepper | `MaterialButton` x2 | as Button | P3 |
| RefreshView | `SwipeRefreshLayout` | spinner/background color | P3 |
| Toolbar | `MaterialToolbar` | §5.7 | P2 |
| Compat renderers (Frame, ListView cells, TableView) | various | text/separator colors | P3 |

## 7. Edge cases

- **App color set**: mapper re-run keeps app value (§5.3 step 3).
- **`AppThemeBinding` colors**: whichever runs last, the mapper re-run reads
  the current virtual-view value, so the app value wins.
- **Visual state `TextColor` unapplied later**: restores refreshed default
  because the cache was replaced.
- **Multiple activities / windows**: detection is per control context; each
  Activity's tree gets its own dispatch. Stopped activities receive the
  callback when resumed.
- **Embedding (host Activity not `MauiAppCompatActivity`)**: per-view
  dispatch + lazy attach still work. Window chrome (§5.7) is owned by the host
  and is not touched.
- **Rapid toggling**: night-bit stamping makes repeated callbacks no-ops; each
  real change is one pass on the UI thread.
- **Handler disconnected during refresh**: skip when `PlatformView` /
  `VirtualView` is null.
- **Activity recreated (`UiMode` not declared)**: no config callback; new
  handlers stamp the current night bits in `ConnectHandler`.
- **Material2 vs Material3**: wrapper keeps its own `_themeResId`;
  `ThemeDefaults` cache key includes the theme instance.
- **API < 29**: `ApplyStyle(force: true)` fallback (no `Theme.Rebase`).

## 8. Performance

- Zero cost unless night bits change; detection is an enum compare.
- Per change: one refresh per attached refreshable handler (O(n), driven by
  Android's existing dispatch) + one prototype view per control type. Mapper
  re-runs are limited to color/background properties.
- One enum field + one attach subscription per refreshable handler.

## 9. API

Prototype is fully internal (fits `net11` servicing constraints). Follow-up on
`main`: consider exposing the contract for third-party handlers, e.g.

```csharp
// candidate, not in prototype
public partial class ViewHandler<TVirtualView, TPlatformView>
{
    protected virtual void OnPlatformThemeChanged() { }
}
```

## 10. Open questions / to verify on device

1. Does the framework rebase `ContextThemeWrapper` themes on a handled `uiMode`
   change (via `Resources.setImpl` theme rebasing)? §5.2 is defensive either
   way; measure if it can be dropped on API 29+.
2. For system dark-mode toggle (not `UserAppTheme`), confirm the Activity
   theme itself reflects night resources without AppCompat's
   `applyStyle` (platform path).
3. Confirm `View.OnConfigurationChanged` reaches MAUI containers for
   `UserAppTheme` changes with the AppCompat version MAUI ships
   (`updateActivityConfiguration` → `decorView.dispatchConfigurationChanged`).
   PR #24433 review (2024) stated `UserAppTheme` does not reach controls; this
   may predate that AppCompat behavior. If it does not, add a fallback: a
   MAUI-raised refresh from `ApplicationHandler.MapAppTheme` walking each
   window's visual tree.
4. `TextInputLayout` box/stroke colors in Material3 — confirm prototype-view
   harvesting returns the right `ColorStateList`s.
5. Non-declared `UiMode` path: verify that Activity recreation fully restyles
   MAUI controls (PR #15449 reported partial updates in 2023). If not, the
   cause is handler/platform-view reuse across Activities and is a separate
   fix.

## 11. Testing

- **Device tests** (`src/Core/tests/DeviceTests`): per handler, create view
  with a context whose configuration has toggled night bits
  (`CreateConfigurationContext`), call `RefreshPlatformThemeIfNeeded()`,
  assert native color equals a freshly created control's default, and that an
  app-set color is preserved.
- **UI tests** (`TestCases.HostApp` declares `UiMode`): page with default
  (unstyled) controls + button toggling `UserAppTheme`; screenshot
  light → dark → light. Reuse the #15524 scenario (Entry, Editor, Picker,
  DatePicker, TimePicker, SearchBar underline) from PR #24433, with fixed
  `Date`/`Time` values for culture-stable snapshots.
- **Manual**: Sandbox app (declares `UiMode`), system dark-mode toggle and
  `UserAppTheme`; also an embedding sample.

## 12. Prior art

### PR #24433 (closed, Aug 2025) — Entry/Editor/Picker underline, issue #15524

- Added `internal event ThemeChanged` on `MauiAppCompatActivity` raised from
  `OnConfigurationChanged` when night bits change; Entry, Editor, Picker,
  DatePicker, TimePicker handlers subscribed via
  `platformView.Context is MauiAppCompatActivity` and called
  `UpdateBackground`.
- Review feedback that shapes this design:
  - *PureWeen*: cannot depend on the Activity being `MauiAppCompatActivity`
    (embedding) → §4/§5.1 use per-view dispatch + per-context detection.
  - *PureWeen*: use `View.OnConfigurationChanged` instead of wiring through
    the Activity → §5.6 uses the existing container overrides.
  - *PureWeen*: the real problem is broader — an unstyled app does not update
    any native colors at runtime; fixing one control's underline is not
    enough. Suggested an application-level message reaching every control →
    §5.3 contract + §6 inventory.
  - *Ahamed-Ali*: moved to draft because all controls need the behavior.
  - *jsuarezruiz*: also check SearchBar; snapshots must be culture-stable.
- Closed by maintainers pointing at the broader-scope review comment.
- Note: the PR stored a `currentNightMode` initialized to `NightUndefined`, so
  the first config change of any kind (e.g. rotation) fired `ThemeChanged`;
  §5.1 avoids this by seeding from the control's context.

### PR #15449 (closed, May 2024) — recreate Activity on dark-mode change

- Called `Recreate()` on every night-mode change.
- Rejected by *mattleibow*: "Recreating the activity when the theme changes is
  not what we want … We need a different way to pass configuration changes to
  components that are not responding." Confirms live per-control refresh is
  the intended direction.

## 13. Implementation plan

1. Infrastructure: `IPlatformThemeRefreshable` + shared helper, wrapper
   rebase, container `OnConfigurationChanged` dispatch, lazy attach check,
   window chrome refresh. (no visible change alone)
2. P1 controls: Label, Button, Entry/Editor, Switch, CheckBox, **plus the
   #15524 set (Picker, DatePicker, TimePicker, SearchBar underline)** + device
   tests.
3. Sandbox repro + UI test (#15524 scenario) with screenshots.
4. Remaining P2, then P3 controls.
5. Public API proposal on `main`.

## Implementation status (prototype)

Done (uncommitted, `feature/android-live-theme-refresh`):
- Infrastructure: `src/Core/src/Platform/Android/PlatformThemeRefresh.cs` (`IPlatformThemeRefreshable`, `PlatformThemeTracker`, helpers incl. `RefreshTextInputLayout` and `GetThemeColorStateList`, window chrome refresh).
- `MauiMaterialContextThemeWrapper.EnsureThemeUpToDate()` (theme rebase on reuse).
- Container dispatch from `OnConfigurationChanged` in `LayoutViewGroup`, `ContentViewGroup`, `MauiScrollView`; lazy refresh on re-attach.
- Window background refresh from the Activity `OnConfigurationChanged` lifecycle hook.
- P1 handlers: Label, Button, CheckBox, Switch, Entry, Editor, Picker, DatePicker, TimePicker, SearchBar.
- Material3 handlers: `EntryHandler2`, `EditorHandler2`, `PickerHandler2`, `DatePickerHandler2`, `TimePickerHandler2` (via `MauiMaterialDateTimePickerBase.RefreshPlatformTheme`), `SearchBarHandler2`.
- P2 handlers:
  - Slider (SeekBar: progress/thumb drawables from a prototype; Material `Slider`: tint lists from a prototype).
  - ProgressBar (framework: progress drawable from a prototype; `LinearProgressIndicator`: track color).
  - ActivityIndicator (framework: `IndeterminateTintList` from `colorControlActivated`, keeps the animation; `CircularProgressIndicator`: indicator/track colors).
  - RadioButton (native `AppCompatRadioButton`/`MaterialRadioButton` only; text colors and button tint). Content-based radio buttons are skipped.
  - Stepper (+/- button text colors and default backgrounds).
- Sandbox repro: `MainPage.xaml` (unstyled controls incl. P2, Light/Dark/System buttons, push page for detached refresh).

Finding from runtime testing: a `UserAppTheme` change does not reach `View.OnConfigurationChanged`. Setting `UserAppTheme` sets `AppCompatDelegate.DefaultNightMode`. When the Activity declares `ConfigChanges.UiMode`, AppCompat updates the Activity resources, rebases its theme and calls only `Activity.OnConfigurationChanged`. It never dispatches the change to the view hierarchy. Real system changes are dispatched to views by `ViewRootImpl`.
- Fix: the Activity `OnConfigurationChanged` lifecycle hook now calls `PlatformThemeRefresh.RefreshViewTree(activity.Window.DecorView)`. It walks every `LayoutViewGroup`, `ContentViewGroup` and `MauiScrollView` and refreshes their children. Handlers stamp the night mode they were styled for, so the duplicate pass after a system change is a no-op.

Deferred:
- P3: Toolbar/navigation bar, ImageButton, RefreshView, CollectionView/ListView item templates, Shell/TabbedPage chrome.
- Modal pages are hosted in separate dialog windows, so they are not reached by the Activity decor-view walk. They refresh only on a real system change or when they are re-attached.
- Runtime verification is still needed. In particular:
  - That the Activity theme is rebased after the configuration change, so prototypes resolve the new theme.
  - That adopting drawables from throwaway prototypes is safe (state, bounds, level).
  - The behaviour of the AppCompat tint cache.
