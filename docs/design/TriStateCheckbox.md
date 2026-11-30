# TriStateCheckbox design proposal

**Status:** Implemented (initial). Contract, Controls control, handler for Android/iOS/Mac Catalyst/Windows, API entries, Controls unit tests and native CheckColor rendering tests are in place. Broader appearance, accessibility and device coverage remain open (see *Open items*).
**Target:** `main`, as a new control/API for .NET 12.

## Summary

Add a standalone `Microsoft.Maui.Controls.TriStateCheckbox` whose nullable
`IsChecked` property always supports checked (`true`), indeterminate (`null`),
and unchecked (`false`). With `TriState` enabled (the default), user activation
and a public `Toggle()` method follow the same cycle:

```text
true -> null -> false -> true
```

Default to `false`, consistent with `CheckBox`. The first activation therefore
checks the control; initialization to `true` is not required.

Set `TriState = false` to cycle only between checked and unchecked. An existing
indeterminate state advances to unchecked. The flag controls cycling, not valid
values: direct `IsChecked = null` assignments remain supported in either mode.

Keep the existing `CheckBox`, `ICheckBox`, `CheckedChangedEventArgs`, and their
Boolean contracts unchanged. Reuse native checkbox infrastructure and focused
handler helpers, not a Boolean compatibility projection.

The requested spelling `TriStateCheckbox` is used throughout this proposal.
Before API approval, confirm whether the public name should instead be
`TriStateCheckBox` to follow MAUI's existing `CheckBox` capitalization.

## Goals and non-goals

Goals:

- The same three observable states and activation order on Android, iOS,
  Mac Catalyst, and Windows.
- Direct assignment, TwoWay binding, styles, XAML, and programmatic cycling.
- One effective state property, with no initialization-order dependency.
- Reuse checkbox sizing, colors, theme handling, rendering infrastructure,
  native interaction, and lifecycle code wherever their contracts fit.
- A real mixed visual and accessible state, not an unchecked approximation.

Non-goals:

- Adding `IsThreeState` to either control or changing existing Boolean APIs.
- Deriving the public control from `CheckBox` and hiding its `IsChecked`.
- Automatic parent/child aggregation, a label/content property, or custom cycle
  ordering.
- Changing existing checkbox animations, shape, or binary behavior.
- New external platform backends or new drag/drop behavior in this feature.

## Public control API

The key surface is shown below; usual XML documentation and target-specific
PublicAPI entries must accompany implementation.

```csharp
namespace Microsoft.Maui.Controls;

public partial class TriStateCheckbox : View
{
    public TriStateCheckbox();

    public static readonly BindableProperty IsCheckedProperty;
    public static readonly BindableProperty TriStateProperty;
    public static readonly BindableProperty ColorProperty;
    public static readonly BindableProperty CheckColorProperty;
    public static readonly BindableProperty CommandProperty;
    public static readonly BindableProperty CommandParameterProperty;

    public const string IsCheckedVisualState = "IsChecked";
    public const string IsIndeterminateVisualState = "IsIndeterminate";

    public bool? IsChecked { get; set; }
    public bool TriState { get; set; }
    public Color? Color { get; set; }
    public Color? CheckColor { get; set; }
    public ICommand? Command { get; set; }
    public object? CommandParameter { get; set; }

    public event EventHandler<TriStateCheckedChangedEventArgs>? CheckedChanged;

    public void Toggle();
}

public class TriStateCheckedChangedEventArgs : EventArgs
{
    public TriStateCheckedChangedEventArgs(bool? value);
    public bool? Value { get; }
}
```

`IsChecked` defaults to `false` and uses `BindingMode.TwoWay`. `null` is always
valid: it means indeterminate, not unset, loading, disabled, or binding failure.
`ClearValue(IsCheckedProperty)` follows normal bindable-property precedence,
revealing the next effective value or the default; it does not mean indeterminate.

Reuse `ColorElement` and `CommandElement` where applicable, including weak
command subscriptions, the command-parameter dependency, and effective
`IsEnabled` calculation. Do not copy their infrastructure into the new control.
Do not modify `CheckedChangedEventArgs`, which also serves Boolean controls.

### Usage

```xml
<TriStateCheckbox IsChecked="{Binding SelectionState, Mode=TwoWay}"
                  SemanticProperties.Description="Select all items" />

<TriStateCheckbox IsChecked="{x:Null}" Color="Purple" CheckColor="White" />
```

```csharp
var checkbox = new TriStateCheckbox { IsChecked = true };

checkbox.Toggle(); // null
checkbox.Toggle(); // false
checkbox.Toggle(); // true

checkbox.IsChecked = null; // Direct assignment, not a request to cycle.
checkbox.CheckedChanged += (_, args) =>
{
    bool? state = args.Value;
};
```

The bound view-model member should be `bool?`. A `bool` source cannot represent
the full contract; do not silently coerce `null` to `false` in the control.
Application-specific projections belong in an explicit converter.

## Behavioral contract

| Current effective value | `TriState = true` | `TriState = false` |
|---|---|---|
| `true` | `null` | `false` |
| `null` | `false` | `false` |
| `false` | `true` | `true` |

`TriState` defaults to `true` and is a bindable Boolean property on the control
and a read/write property on `ITriStateCheckbox`. Changing it preserves the current
`IsChecked` value without raising `CheckedChanged` or executing the command.
Both public and handler-originated `Toggle()` calls read its current value;
native handlers still route activation through the managed state machine.

Retain `bool? IsChecked` rather than introducing a `CheckedState` enum: state and
cycle policy are separate concerns, and nullable Boolean bindings need no converter.

Direct assignment selects exactly the supplied state, regardless of the previous
state. Setting the same effective value does not raise `CheckedChanged` or execute
`Command`. A complete cycle produces three changes, including `true -> null`.

Touch, pointer, supported keyboard activation, and accessibility toggle actions
advance once. Do not add a competing tap recognizer or cycle again in a native
state-change callback. Preserve native click dispatch and feedback.

User activation respects effective `IsEnabled`, including `Command.CanExecute`.
Programmatic assignment and `Toggle()` remain possible while disabled, just as
application code can set an existing checkbox while disabled. Commands execute
only when their current `CanExecute` returns true.

For each effective change, publish one `CheckedChanged` carrying the new nullable
value, then evaluate and execute `Command` once if permitted. This matches the
existing checkbox's event-before-command convention, including changes originating
from application code or binding. `CommandParameter` is passed unchanged.

Handler mapping, native echo events, initial attachment, and reconnection must
not add notifications or command executions. Event handlers may change state,
disable, detach, or replace the control's handler. Each actual effective change
is a separate notification; after callbacks settle, native state must reflect the
current effective value. Do not perform stale writes through a detached handler.

## Handler architecture and reuse

### Separate nullable contract

```csharp
namespace Microsoft.Maui;

public interface ITriStateCheckbox : IView
{
    bool? IsChecked { get; set; }
    bool TriState { get; set; }
    Paint? Foreground { get; }
    Color? CheckColor { get; }
    void Toggle();
}
```

Implement native write-back using normal Controls handler setter specificity so
user interaction does not replace bindings. `Toggle()` must use the same
binding-preserving transition path.

Add `TriStateCheckboxHandler` and the corresponding typed handler interface,
registered for the new control only. Chain its mapper from `ViewHandler.ViewMapper`
and expose state/foreground mappings through the standard handler customization
pattern. Property updates must go through `Handler.UpdateValue`, not direct calls
to mapper functions.

Do **not** make this interface extend `ICheckBox`, implement an extra Boolean
state on the control, or inherit `CheckBoxHandler` merely to reuse its mapper.
The existing handler is `ViewHandler<ICheckBox, ...>` and its callbacks write
Boolean values. A `null -> false` projection would make distinct states
indistinguishable and introduces a second writable state contract.

### Reuse boundary

| Existing infrastructure | Reuse approach |
|---|---|
| View mapping, layout, enabled state, semantics, clipping, focus | Existing `ViewHandler` chain and platform view infrastructure. |
| Platform creation and sizing | Extract narrowly scoped internal helpers where both handlers need the same setup; retain current public types/signatures. |
| Foreground and theme reset | Share internal helpers accepting the required paint/value rather than an `ICheckBox` adapter. Keep existing public extensions delegating to them. |
| Android background and cached theme tint | Preserve current behavior and per-native-view cache; reuse the implementation without duplicating cache state. |
| Apple glyph rendering and sizing | Reuse `MauiCheckBox` facilities through a small internal refactor and a tri-state native specialization. |
| Windows no-text setup and resource tinting | Share setup and resource-update helpers, including the new control's mixed-state fill keys. |
| State storage, activation, native write-back | New nullable path, isolated from the existing Boolean callbacks. |

Prefer a few small handler methods over a generic checkbox framework, a forwarding
`ICheckBox` adapter, or changes to `BindableObject`/`BindableProperty`. Reuse does
not mean every line of the existing handler can remain in one class.

### State flow

Application assignment updates the bindable value, which maps the exact nullable
state to the native view. User activation requests `ITriStateCheckbox.Toggle()`,
which applies the single managed transition rule and uses that same mapping path.

Native state setters and accessibility set-value operations can also raise
state-change events. Translate those events to exact nullable assignments, never
to another toggle. Suppress mapper-originated echoes with a scoped guard restored
in `finally`; equality checks avoid unchanged assignments. Do not suppress a
legitimate reentrant managed state change.

Subscribe once on connection and unsubscribe on disconnection. Call base lifecycle
methods, validate callback ownership, and avoid retaining disconnected virtual
views. Reconnection maps the existing state without advancing it.

## Platform plan

| Platform | Proposed implementation |
|---|---|
| Android | A `MaterialCheckBox` specialization using native checked-state constants for all three values. Override the native toggle entry point to request the managed transition, preserving inherited click dispatch. Observe full checked-state events, not only Boolean `CheckedChange`. Reuse MAUI context/theming, sizing, background, and tint helpers. |
| iOS / Mac Catalyst | A tri-state specialization sharing `MauiCheckBox` sizing, rendering primitives, and tint handling. Add a narrow internal activation/rendering seam if needed; retain the existing public Boolean `MauiCheckBox.IsChecked` API. Render a dash for mixed state, including disabled/tinted appearances. Touch and accessibility activation request the same managed transition exactly once. |
| Windows | Use the native nullable `CheckBox.IsChecked` and enable native three-state semantics. Prefer the native toggle sequence if verified to match; otherwise use a small native toggle override routing to the managed transition. Observe checked, unchecked, and indeterminate events. Preserve native keyboard, UI Automation, sizing, and gesture-bubbling behavior. |

The exact native activation seams must be proved with small platform spikes
before committing to public native subclass APIs. Internal seams/helpers are
preferred; protected additions also require API review.

### Android Material 2 is a release gate

The alternate PR documents that its legacy Material 2 drawable does not render
indeterminate and limits native mixed rendering to Material 3. This new control
must not accept `null` while silently displaying unchecked.

Recommended requirement: support a mixed glyph under both supported MAUI Material
themes. Reuse native Material 3 rendering and supply the smallest theme-consistent
Material 2 drawable fallback if necessary. Verify tint, disabled state, theme reset,
and configuration changes. If this requires a substantial custom rendering path,
bring that cost back for design approval rather than quietly requiring an
application-wide theme switch.

### Accessibility

Expose one named, focusable checkbox-like element with checked, unchecked, and
mixed state, plus its disabled state. A dash alone is insufficient.

Android and Windows should use their native mixed-state accessibility support.
Apple's current backing view reports only Boolean accessibility values and uses
switch-derived traits; the new specialization must provide a truthful mixed
representation and a working activation action. Verify VoiceOver behavior rather
than assuming the existing traits plus an English `"Mixed"` string are adequate.
Localize any framework-provided spoken state text through existing mechanisms.

## Visual states and appearance

Reuse checkbox geometry, hit-target sizing, color semantics, and theme defaults.
Checked uses a checkmark, indeterminate a dash, and unchecked an empty mark.
An unset or cleared `Color` restores native/theme defaults.

`CheckColor` independently colors the checkmark and indeterminate dash, including
disabled states. It is a nullable `Color`, exposed as a bindable property on the
control and a getter on `ITriStateCheckbox`. The default `null` retains the native
glyph appearance; clearing it restores the original tint/resources. It does not
affect the box fill or outline, the state, or checked-change notifications.
Updates pass through the handler's `CheckColor` mapping.

Android uses Material's separate button and icon layers, including on legacy
themes whose combined drawable cannot tint the glyph independently. iOS and
Mac Catalyst overlay a tinted glyph on the existing transparent cutout so box
tint and disabled rendering remain unchanged. Windows overrides only the
checked/indeterminate glyph theme resources and preserves pre-existing local values.

For enabled controls, use `IsChecked` or `IsIndeterminate` in `CommonStates` when
declared, falling back to normal/base behavior when absent. Unchecked follows
base visual-state behavior. Disabled takes precedence over either state.
The native state glyph must remain correct even without custom visual states.

## Comparison with the alternate PR

Compared after establishing the independent design:
[dotnet/maui#40383](https://github.com/dotnet/maui/pull/40383),
head `fa2cd21a1fe365929c104ee9bb783ae2a1018b57` when inspected.
This is a design comparison, not a full correctness or merge-readiness review.

| Area | Alternate PR | This proposal |
|---|---|---|
| Public control | Existing `CheckBox` becomes nullable with an opt-in flag. | New nullable-state control with configurable cycling; old control stays Boolean. |
| Existing consumers | Boolean-only callers need migration. | Existing callers require no migration. |
| Configuration | `IsThreeState` controls null assignment and user cycling. | `TriState` controls cycling only; null remains assignable, without normalization or property-order requirements. |
| Core contract | Adds `ICheckBox2`, retaining a legacy Boolean projection. | Separate nullable interface; no Boolean bridge. |
| Event payload | Extends shared event data with a nullable property. | New nullable event-args type; shared Boolean event data is unchanged. |
| Binding complexity | Normalizes queued and lower-priority null values when disabling three-state support; also changes binding infrastructure files. | Normal property precedence; no mode transition to normalize. |
| Native reuse | Extends the existing handler and backing controls. | Shares focused internals, but isolates nullable state and activation. |

Reusable ideas include native Android checked-state mapping and toggle entry
points, Apple mixed glyphs, Windows indeterminate events/resource keys, and
exactly-once notification tests. Re-evaluate those ideas against this isolated
control design rather than importing compatibility and mode-switching machinery.
Do not copy unrelated animation or binding-engine changes.

The tradeoff is a second public control/handler surface and some small parallel
state-mapping code. That is preferable to breaking `CheckBox.IsChecked`, but it
does create long-term maintenance obligations. Share rendering/theming helpers
where useful and keep behavioral tests for both controls.

## Verification and acceptance criteria

These are planned checks, not claims of completed platform validation.

| Layer | Required evidence |
|---|---|
| Controls unit tests | All three initial/assigned states; all nine assignment pairs; unchanged assignments; complete cycles in both modes; mode changes preserve state; null assignment in two-state mode; exact nullable event payloads and counts. |
| Binding | TwoWay nullable propagation in both directions; bindings survive activation/`Toggle()`; explicit null, style precedence, clearing values, and binding-context changes. |
| Command and lifecycle | Event-before-command order; command parameter and `CanExecute`; disabled user activation versus programmatic changes; reentrant changes, disable/detach/replacement from notifications. |
| XAML | `True`, `False`, `{x:Null}`, and compiled nullable bindings through the repository's runtime, XamlC, and source-generation test paths. |
| Native/device tests | Exact native/managed nullable agreement on initialization and assignment; activation cycle from every state; one event/command per change; no notification on attach/reconnect; no callback after disconnect. |
| Appearance | Check/dash/empty glyphs; explicit color and reset; enabled/disabled; light/dark; Material 2/3; visual-state fallback and sizing parity. |
| Input/accessibility | Real pointer/touch, platform-supported keyboard activation, TalkBack, VoiceOver, Narrator/UI Automation; mixed announcement, single activation, native listener dispatch, and disabled behavior. |
| Compatibility | Existing checkbox unit/device coverage remains green; Boolean public API baselines and legacy custom handler signatures are unchanged; new target-specific API entries pass analyzers. |

Use the existing test projects and runners; prefer unit tests for state/binding
logic and device tests for native behavior. Add a focused sample/feature page for
manual appearance and accessibility checks. Synthetic events alone do not prove
screen-reader speech or real keyboard behavior.

## Implementation sequence after approval

1. Prove native activation, mixed accessibility, and Material 2 rendering seams.
   Resolve any platform limitation before final API approval.
2. Add the nullable contract, sibling control, event data, handler registration,
   API entries, and focused state/binding/command tests.
3. Implement native mapping and minimal shared helper extraction, preserving
   existing checkbox behavior and extension points.
4. Add platform-backed coverage, XAML coverage, and a sample; complete the
   appearance/input/accessibility acceptance matrix before declaring support.

### Open items

- Steps 1 and 4 are not complete: CheckColor device tests cover rendering, updates,
  reset, disabled glyphs and state changes; broader lifecycle/input coverage,
  XAML tests and a sample page remain open.
- Android uses Material's split glyph drawables for legacy themes as well; device
  coverage should include both Material 2 and Material 3 themes.
- iOS reports `"mixed"` as the accessibility value; it is not localized and VoiceOver output is unverified.
- Android, iOS, Mac Catalyst and Windows targets must be compiled and validated in CI.
- Naming: `TriStateCheckbox` follows the request; `TriStateCheckBox` would match `CheckBox` casing.

## Source anchors

- [Controls CheckBox](../../src/Controls/src/Core/CheckBox/CheckBox.cs):
  Boolean property, command/event behavior, visual states, handler specificity.
- [ICheckBox](../../src/Core/src/Core/ICheckBox.cs) and
  [CheckBoxHandler](../../src/Core/src/Handlers/CheckBox/CheckBoxHandler.cs):
  existing Boolean contract and mapper types.
- [Android handler](../../src/Core/src/Handlers/CheckBox/CheckBoxHandler.Android.cs)
  and [extensions](../../src/Core/src/Platform/Android/CheckBoxExtensions.cs):
  native creation, Boolean events, tint caching, and theme reset.
- [Apple backing view](../../src/Core/src/Platform/iOS/MauiCheckBox.cs):
  activation, glyph rendering, sizing, and binary accessibility.
- [Windows handler](../../src/Core/src/Handlers/CheckBox/CheckBoxHandler.Windows.cs)
  and [extensions](../../src/Core/src/Platform/Windows/CheckBoxExtensions.cs):
  no-text sizing, events, and tint resources.
