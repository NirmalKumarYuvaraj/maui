# Grid shared sizing: design for review

Status: **prototype implementation in progress; manual validation pending**.

Issue: [dotnet/maui#37832](https://github.com/dotnet/maui/issues/37832).
Scope: the current `Microsoft.Maui.Controls.Grid` and
`Microsoft.Maui.Layouts.GridLayoutManager`, not `LegacyLayouts`.

This document records the source investigation and implementation contract. The
prototype adds the opt-in Controls API, an internal Core measurement bridge, a
scope coordinator, focused Controls tests and a live Sandbox gallery. The
Controls.Core builds for `netstandard2.1` with PublicAPI validation using
`dotnet build ./src/Controls/src/Core/Controls.Core.csproj -f netstandard2.1 --no-restore /p:PublicApiType=Validate`.
The API records were generated with
`dotnet build ./src/Controls/src/Core/Controls.Core.csproj -f netstandard2.1 /p:PublicApiType=Generate`.
Other target frameworks are unbuilt. No tests, deployment or sample execution
have been performed, as requested. Manual gallery validation is pending.

## 1. Goal and boundaries

Let independent Grids in a common subtree align selected column widths or row
heights without application-side text measurement, fixed widths, or changing the
view hierarchy into one large Grid. The issue's primary case is an Auto caption
column next to an unshared Star value column, repeated across sections/templates.

The feature is opt-in. A group name without a scope changes nothing, including
Star behavior. Ungrouped definitions retain today's behavior.

Include: columns and rows; dynamic content/font changes; membership removal and
shrink; nested scope isolation; scopes on pages, layouts, content views and
ScrollViews; logical template children; finite and infinite layout constraints.

Exclude: legacy Grid engines; synchronizing all unrealized data items; VM string
metrics; native WinUI/WPF Grid substitution; a new public definition base class;
public ActualWidth/ActualHeight APIs; changing CollectionView sizing strategies;
guaranteed pixel-coordinate alignment across containers with different origins.

This is prototype work on the existing `fix-37832` branch. A future feature PR
belongs against `main` under `eng/release-rollover.json`; this proposal does not
retarget, rebase or change the current branch.

## 2. Existing architecture and insertion points

Paths below are relative to the repository root.

| Layer | Source evidence | Implication |
| --- | --- | --- |
| Controls layout entry | `src/Controls/src/Core/Layout/Layout.cs:23-40,378-385` | The manager is selected once, with `ILayoutManagerFactory` taking precedence. CrossPlatformMeasure/Arrange delegate to it. |
| Current Grid | `src/Controls/src/Core/Layout/Grid.cs:10,144-147,373` | Implements `IGridLayout`, projects definition collections through casting lists, and normally creates `GridLayoutManager`. |
| Definition changes | `Grid.cs:376-445`; `src/Controls/src/Core/DefinitionCollection.cs:28-120` | SizeChanged becomes ItemSizeChanged, clears projected lists and invalidates measure. Group changes must use the same path. Collection changes also need membership reconciliation. |
| Definitions | `src/Controls/src/Core/ColumnDefinition.cs:7-40`; `RowDefinition.cs:7-42` | BindableObjects, not Elements: they have no Parent for scope discovery. A definition can be referenced by multiple collections; ownership cannot be stored as one Grid field on it. |
| Core contracts | `src/Core/src/Core/IGridLayout.cs`; `IGridColumnDefinition.cs`; `IGridRowDefinition.cs` | Core receives dimensions and placement only. It has no Controls tree or shared group information. |
| Measurement snapshot | `src/Core/src/Layouts/GridLayoutManager.cs:22-54,86-144` | Every Measure builds a new private GridStructure; Arrange reuses it, or constructs one when no Measure occurred. No cross-Grid state exists. |
| Measure ordering | `GridLayoutManager.cs:153-243,355-412,421-650` | Definitions are copied; cells get type flags/constraints; first/deferred passes resolve Auto/Stars and spans, then minimize Stars. Shared dimensions must influence these steps, not just final cell bounds. |
| Arrange | `GridLayoutManager.cs:843-889` | PrepareForArrange expands only Stars. Shared Stars must already have been normalized out of Star accounting. |
| Invalidation | `src/Controls/src/Core/VisualElement/VisualElement.cs:1498-1565,2215-2246` | InvalidateMeasure reaches the handler; MeasureInvalidated can propagate through ancestors. Arrange invalidation is currently a no-op on IView. Do not rely on arrange-only notifications or a scope-root event alone. |
| Assembly boundary | `src/Core/src/Properties/AssemblyInfo.cs:6`; `src/Controls/src/Core/Controls.Core.csproj:45` | Controls references Core and is already its friend assembly: an internal bridge is possible without changing public Core interfaces. |

Important details:

- GridStructure's `Definition.Update` only grows sizes within one structure.
  That is valid locally because structures are recreated; it is not a suitable
  cross-pass group cache because shared groups must also shrink.
- Core copies only Width/Height, not the definition's Controls identity.
  Existing internal ActualWidth/MinimumWidth and row equivalents are not a
  communication channel for this manager. Do not reuse legacy calculated fields.
- Auto dimensions are initially measured with infinity on their axis.
  Star resolution depends on Auto sizes, finite constraints, and deferred
  cross-axis dependencies. Assigning a shared width after MeasureCells would
  leave value-column constraints and wrapped row heights stale.
- Spans distribute demand across local definitions. A spanning child's entire
  desired width must not be published to every group it touches.
- Collapsed children are omitted, but definition spacing remains. Grid padding
  and spacing are not part of a shared track size. Child margins already
  participate in child measurement and must not be added a second time.

## 3. Proposed public API

```csharp
// Microsoft.Maui.Controls.Grid
public static readonly BindableProperty IsSharedSizeScopeProperty;
public static bool GetIsSharedSizeScope(BindableObject bindable);
public static void SetIsSharedSizeScope(BindableObject bindable, bool value);

// Microsoft.Maui.Controls.ColumnDefinition and RowDefinition, separately
public static readonly BindableProperty SharedSizeGroupProperty;
public string? SharedSizeGroup { get; set; }
```

IsSharedSizeScope defaults to false. Scope hosts must be VisualElements; reject
other targets through bindable-property validation. Its bool is a local boundary
declaration, not an inherited "true" value. Internally resolve a scope *identity*.
A Grid declaring a scope participates in that scope itself.

SharedSizeGroup defaults to null, meaning no membership. Non-null names must be
nonempty, contain only letters/digits/underscore, and not start with a digit.
Use ordinal, case-sensitive equality; reject invalid names instead of trimming
or silently mapping them to another group. Setting null removes membership.
Group changes raise SizeChanged. Properties support binding, styles where
applicable, and dynamic changes without changing Width/Height values.

Add XML documentation and analyzer-correct entries to the appropriate Controls
`PublicAPI.Unshipped.txt` files during implementation. Prototype status permits
unshipped API iteration; it does not justify disabling API analyzers. There are
no proposed additions to IGridLayout or the definition interfaces.

Intended usage, **not available in this branch yet**:

```xml
<ScrollView Grid.IsSharedSizeScope="True">
    <VerticalStackLayout>
        <Grid ColumnSpacing="12">
            <Grid.ColumnDefinitions>
                <ColumnDefinition Width="Auto" SharedSizeGroup="DescriptionColumn" />
                <ColumnDefinition Width="*" />
            </Grid.ColumnDefinitions>
            <Label Text="Name" />
            <Label Grid.Column="1" Text="Ada" />
        </Grid>
        <Grid ColumnSpacing="12">
            <Grid.ColumnDefinitions>
                <ColumnDefinition Width="Auto" SharedSizeGroup="DescriptionColumn" />
                <ColumnDefinition Width="*" />
            </Grid.ColumnDefinitions>
            <Label Text="Very Long Description Field" />
            <Label Grid.Column="1" Text="Value" />
        </Grid>
    </VerticalStackLayout>
</ScrollView>
```

Definition collection shorthand remains unchanged; it cannot express group
names. Use explicit definition objects for grouped tracks.

## 4. Compatibility contract

WPF is a behavioral reference, not an engine to port. Its
[scope documentation](https://learn.microsoft.com/dotnet/api/system.windows.controls.grid.issharedsizescope)
and [group documentation](https://learn.microsoft.com/dotnet/api/system.windows.controls.definitionbase.sharedsizegroup)
specify Star-as-Auto and group-name restrictions.
[DefinitionBase's shared-state implementation](https://github.com/dotnet/wpf/blob/main/src/Microsoft.DotNet.Wpf/src/PresentationFramework/System/Windows/Controls/DefinitionBase.cs)
also uses one name registry for both axes and resolves declared pixel lengths
before its deferred minimum-size validation.

| Situation | Proposed behavior |
| --- | --- |
| No group or no scope | Existing Grid behavior, including default/weighted Stars. |
| Auto-only group | Every member uses the maximum independent content demand. |
| Grouped Star, including default Star and `2*` | Treat as Auto while participating. Exclude its weight from CountStars, precomputation, minimum-Star and arrange expansion paths. Preserve the declared GridLength. |
| Absolute members | WPF-style shared declared size: the largest declared absolute length supplies the group's effective absolute GridLength. Auto/Star peers are measured under that fixed track size, not infinity; ordinary child size-request/overflow behavior remains. This is not a content-max group once an absolute member exists. |
| Same name on rows and columns | One group, same scalar length, for WPF compatibility. Recommend distinct names for unrelated axes. This coupling needs explicit approval and coverage. |
| Nested scope | Nearest self/ancestor marked true wins; identical names in different scope instances are unrelated. |
| Local false inside an outer scope | Does not opt out; it declares no new boundary. |
| Templates | Each instantiated Grid resolves through its logical ancestry. A scope inside each item template isolates each instance. An outer scope aligns instances. No WPF dependency-property inheritance mechanism is assumed. |
| Hidden Grid/ancestor | Remove its contribution and mark descendants inactive; IsVisible=false is collapsed, not merely transparent. Visible empty grouped Auto tracks contribute zero but still receive the peer size. |
| Different available sizes | Share the track length, not a fraction of each container. Preserve normal Grid overflow/clipping behavior; do not independently clamp shared tracks and silently lose equality. An unshared Star gets the remaining nonnegative space. |
| RTL, margins, padding | Share lengths, not physical coordinates. Equal content origins, spacing and padding are prerequisites for aligned value edges. Keep existing platform flow-direction handling. |
| Changed font/text/scale | Replace local demand, recompute maximum, and remeasure dependents. Both growth and shrink are required. |

MAUI has no definition-level MinWidth/MaxWidth or MinHeight/MaxHeight API in
these contracts. Do not add them in this feature or claim full WPF parity.
WPF-specific resource/template inheritance rules do not automatically apply to
MAUI; nearest logical scope is the proposed MAUI contract.

## 5. Ownership and Core/Controls bridge

Use an internal Controls coordinator per scope host, held by a private attached
property. Do not use a process-global name dictionary or a native visual-tree
search. Keep public behavior in Controls and numeric layout in Core.

Add an internal Core participant/session contract, passed through an internal
GridLayoutManager constructor overload. Preserve the existing public constructor
and its behavior for custom IGridLayout implementations. Controls can implement
the internal bridge using the existing friend-assembly relationship.

The bridge exchanges:

- A stable membership/version token and immutable group snapshot for a Measure.
- Per-axis/per-index participation metadata, effective group GridLength and
  committed shared size, without Controls BindableObjects crossing into Core.
- Separate locally measured demand reports and the snapshot version used.
- A completion notification that stages reports for later coordinator work;
  never direct peer invalidation from inside Core measurement.

A registration key is `(Grid instance, axis, definition reference, occurrence)`.
The registry's group key is the name alone within a scope, not `(axis, name)`.
Track definition-collection replacement, index shifts, duplicate occurrences and
definition reuse across Grids. Do not mutate definition Width/Height to inject
effective lengths: that would overwrite bindings and raise recursive events.

Create participant state lazily when a grouped definition resolves a scope.
Retain the original GridStructure path for nonparticipants. No new per-cell
allocations, LINQ, captured delegates, tree walks or string construction in
Measure/Arrange. Participant buffers are reusable; membership changes can
allocate outside the hot path.

Custom ILayoutManagerFactory implementations still win. The built-in manager
provides this feature; replacing it with an unrelated manager does not
automatically implement sharing. Document this extension boundary rather than
bypassing the factory or adding Controls casts to Core.

## 6. Measurement and synchronization protocol

### 6.1 Independent demand versus applied size

Maintain these separately for each registration:

1. Declared GridLength and current group identity.
2. Natural content demand, measured without a shared floor on the probed axis.
3. Committed shared size/version applied to the final measure snapshot.

Never report an already-expanded peer size as new natural demand. For example,
natural widths 40 and 120 produce 120; after the second becomes 60, the result
must become 60, not stay at 120 because the first member was expanded earlier.

### 6.2 Participating Grid measure

Refactor the existing solver to accept effective definition inputs; do not
introduce a second, simplified sizing algorithm alongside it.

For content-sized groups:

1. Capture the coordinator's immutable snapshot at entry. Normalize grouped
   Stars to Auto before initializing cells or calculating Star counts.
2. Obtain independent column demand with shared floors removed from *all*
   content-grouped columns in that Grid, while using the snapshot's effective
   cross-axis constraints. Use the existing first/deferred passes and span
   distribution. Read each track's local demand after span resolution.
3. Obtain independent row demand with shared column widths applied, removing
   shared floors from content-grouped rows. Thus wrapped value text contributes
   height at the width it will actually receive, not the preliminary probe width.
4. Run the final measure using committed shared track sizes as fixed inputs,
   with all unshared Auto/Star/absolute tracks handled by the existing solver.
   Initial unknown groups use zero committed content size and request a later
   synchronization, rather than inventing a persistent hardcoded width.
5. Cache that final GridStructure for Arrange and stage demand reports tagged
   with membership/input/snapshot versions. Probes must not remain as children's
   final DesiredSize: the final pass measures them with effective constraints.

Groups with declared absolute members use the shared absolute input in probes
as well. Do not take unbounded Auto content demand from such members.

Probe only participating axes. Where both axes participate, their independent
demands may require separate scratch solver state; do not overwrite final
definition or child measurement state with probe results. Reuse buffers where
possible, and record the extra measurement cost rather than claiming this is
free or always a two-pass algorithm.

Mixed spans retain the existing distribution rules under the probe's effective
types. Publish per-track contributions after distribution, not the whole span.
Repeated group occurrences each occupy a full shared track; spacing remains
local. Add explicit cases for spans mixing shared/unshared Auto, Star and fixed
tracks before accepting this solver change.

### 6.3 Deferred commit, growth and shrink

There is no global MAUI measure transaction or WPF LayoutUpdated equivalent in
this design. Use one coalesced scope callback on the host's dispatcher, posted
after reports and executed after the current synchronous layout call stack.
The callback must not execute a measure traversal itself.

The UI-thread coordinator:

1. Applies staged replacements/removals only if registration/input tokens still
   match. Retains the latest valid natural report for unchanged members;
   "not measured in this batch" is not removal and must not force zero.
2. Recomputes affected group maxima from independent demands, including
   downward changes. Groups with absolute declarations first resolve their
   common effective declared GridLength.
3. Commits changed group sizes together and increments their version.
4. Invalidates affected member Grids through Controls' normal measure path.
   Coalesce by Grid and suppress only the coordinator's own invalidation from
   being mistaken for an external content change.
5. Requests another deferred synchronization only when new reports or
   membership changes require it. Unchanged reports/versions schedule no work.

Invalidate cached natural reports on external input changes (text, binding,
font, constraint, definition, padding, spacing, visibility or tree membership).
Keep the previous committed snapshot until replacement reports arrive, so one
callback does not temporarily collapse every unchanged peer. A dirty longest
member must be remeasured even if peer invalidation would otherwise reuse its
constraints. Remove detached/hidden members immediately from the next commit.

Group changes must trigger measure, not just arrange: the remaining Star width,
wrapping, row heights and ancestor desired sizes may all change.

### 6.4 Arrange and convergence

Arrange consumes only the final measured snapshot. Do not look up a newer
shared width and stretch a child that was measured at the old width. If a
version changes between Measure and Arrange, preserve the old coherent
snapshot and schedule remeasure. If Arrange occurs without Measure, use the
same participating measure path with bounds as constraints before arranging.

A scope may need additional native layout turns as later siblings/items report.
The contract is eventual alignment after layout settles, not a synchronous
all-siblings result from the first Grid.Measure call.

**Review gate:** bidirectional row/column groups, width-dependent heights,
aspect-ratio children and cross-Grid spans can produce cyclic constraints.
The phased probe proposal is not a proven general fixed-point solver.
Implementation must track dirty inputs separately from internal synchronization,
compare sizes with the repository's existing floating-point tolerance, and
detect repeated group-state vectors during a stable external-input generation.
A detected cycle must produce an explicit layout diagnostic, not silently clamp,
spin indefinitely, or claim convergence. The exact cycle policy and a bound for
non-repeating divergence require review before implementing generalized coupled
groups. Shipping cannot proceed on an unbounded dispatcher retry loop.

## 7. Tree lifetime and virtualization

Definitions cannot resolve scope themselves. Resolve from the owning Grid via
Element.Parent, including self. Cache the result outside measure. Listen for
ancestor ParentChanged, visibility and scope-boundary changes; the Grid's own
ParentChanged alone misses moving a whole containing subtree. Rebuild only the
affected subscription chain, unsubscribe old chains, and re-register old/new
scopes atomically for the next commit.

Scope declaration changes must find affected existing descendant Grids and stop
at nested true boundaries. Use logical descendant addition/removal to handle new
subtrees; do not perform a full descendant scan on every measurement. A disabled
scope releases its registry/listeners and reconnects descendants to the nearest
outer scope. No scope host or pending callback should retain removed Grids:
weak participant references plus deterministic unregistration are required.

Do not rely only on ancestor MeasureInvalidated bubbling: the current
SkipMeasureInvalidatedPropagation feature can suppress it. Membership/input
invalidation must reach the participant directly. Part of implementation is
providing an internal Grid notification for descendant measure-input changes
that works with that switch, without global event subscriptions.

Source-backed template compatibility:

| Host | Evidence and assessment |
| --- | --- |
| BindableLayout | `src/Controls/src/Core/BindableLayout/BindableLayout.cs:294-324,374` creates children on its host layout and observes collection changes. All materialized descendants can participate through normal logical parenting. |
| Android CollectionView | `src/Controls/src/Core/Handlers/Items/Android/TemplatedItemViewHolder.cs:35-87` removes logical children on recycle and adds them on bind, updating BindingContext. Remove contributions on detach and refresh on reuse. |
| iOS/MacCatalyst CollectionView | Current `src/Controls/src/Core/Handlers/Items2/iOS/TemplatedCell2.cs:319-374` binds/reparents logical children. Registering only on handler creation would miss reuse. |
| Windows CollectionView | Current `src/Controls/src/Core/Handlers/Items2/Windows/ItemFactory.cs:115-126,281,321-322` binds/adds and removes logical children. Invalidation must reach item sizing, not only the Grid's native view. |
| ListView | Requested by the issue but not certified by this investigation. ViewCell parenting, recycling and item-size invalidation need a separate focused implementation audit; no legacy Grid modifications are planned. |

Only attached, measured view instances contribute; native realization/cache
windows may include items outside the visible viewport. Uncreated data cannot
contribute an intrinsic size. Removing the widest realized member may shrink the
group, so scrolling can change widths/heights. Do not enumerate ItemsSource or
disable virtualization to hide this limitation. MeasureFirstItem can also avoid
measuring other realized content; use MeasureAllItems for the gallery, without
claiming it measures the whole data set.

CollectionView/ListView compatibility is therefore **conditional**, not
automatic proof from logical ancestry. Each current handler must propagate
changed shared sizes to its native item-size cache. Any required handler changes
belong in a later implementation phase, with no full collection refresh as the
default solution.

## 8. Implementation map

| Area | Planned work |
| --- | --- |
| Controls Grid/definitions | Implemented: attached scope accessors, nullable group properties, identifier validation, group-change notifications and definition reconciliation. |
| Internal Controls coordinator | Implemented: per-host scope state, nearest-scope lookup, logical-tree membership, staged reports, deferred updates, visibility/reparent pruning and bounded cycle detection. |
| Core GridLayoutManager | Implemented: internal participant bridge, grouped Star normalization, intrinsic column/row probes, final shared-size measure and arrange snapshot reuse. |
| Controls invalidation | Implemented: subscribed participant Grids to descendant MeasureInvalidated notifications so their demand refresh does not depend only on ancestor propagation. |
| Public API records | Added the new Controls API entries to each target-specific `PublicAPI.Unshipped.txt`; Core bridge remains internal. |
| XAML | Uses ordinary bindable properties and Grid attached-property accessors; runtime XAML/XamlC/source generation remain unverified. |
| Item hosts | Logical attachment/detachment is used; native item-size cache propagation has not been verified. ListView remains unaudited. |
| Sandbox | Wired the approved API into grouped details, BindableLayout, nested scopes, shared rows and CollectionView scenarios. |

The current Core implementation creates additional GridStructure instances for
intrinsic probes. This is intentionally correctness-first; layout overhead is
not yet measured or optimized.

## 9. Gallery and future acceptance plan

The current MainPage is a navigation gallery using the implemented APIs. Blue
identifies shared tracks; yellow identifies value/content cells. It is not a
substitute for direct bounds inspection or platform integration testing.

| Gallery page | Interaction after implementation | Expected contract |
| --- | --- | --- |
| Grouped details | Hide/show longest row; change caption/font; toggle RTL | Value edges align across sections; size grows and shrinks; RTL changes position, not shared length. |
| BindableLayout | Add/remove widest item | All instantiated template Grids share; removal permits shrink without stale registrations. |
| Nested scopes | Compare outer and inset rows | Same names align within each scope, not between scopes. |
| Row heights | Compare blue headers/yellow content | HeaderRow height equalizes; content starts at equal relative Y. |
| CollectionView | Scroll to item 46 and away | Realized membership updates sizing and native item bounds without stale recycled demands; no promise about unseen items. |

Before framework implementation is considered complete, plan focused Core unit
coverage in `src/Core/tests/UnitTests/Layouts/GridLayoutManagerTests.cs` and
Controls coverage beside
`src/Controls/tests/Core.UnitTests/Layouts/GridLayoutTests.cs` for:

- Default/no-scope behavior and custom IGridLayout compatibility.
- Auto maxima, shrink, fixed precedence, shared Star-as-Auto and unshared weights.
- Independent row/column groups and intentional same-name cross-axis coupling.
- Span distribution, padding/spacing/margins, empty tracks and implicit tracks.
- Finite/infinite constraints, wrapped text, size requests and narrower parents.
- Definition replacement/reuse, group rename/null, nested scope enable/disable,
  hidden ancestors, subtree reparenting and disposed/detached members.
- Staged report version rejection, measure/arrange coherence, stable no-op
  commits, input invalidation with propagation disabled, and cycle diagnostics.

Later platform coverage must inspect actual child bounds, native item size
refresh, recycling and memory release on Android, iOS/MacCatalyst and Windows.
Include runtime XAML, XamlC and source-generated XAML API consumption. Measure
participating versus nonparticipating overhead; there is no performance claim
from this investigation.

**Nothing in this acceptance plan has been run.** No Appium test file was
created, because execution/validation is explicitly deferred.

## 10. Remaining implementation and validation notes

- The coordinator caps changing commits at 32 and detects repeated committed
  size vectors. It retains the last stable sizes and logs a warning until a
  descendant measure-input change or membership change resets convergence
  tracking.
- Only participating Grid descendants are directly observed. Item-host-native
  invalidation and ListView recycling behavior need manual/platform verification
  before claiming complete CollectionView/ListView support.
- Coupled row/column groups, mixed spans, external sizing constraints, and
  input-generation races need the focused automated coverage listed above.
- Public API analyzer output, XAML loading, source generation, platform builds,
  tests, actual child bounds, recycled item refresh, and performance remain
  unverified. The requested next step is manual validation of the live gallery.
