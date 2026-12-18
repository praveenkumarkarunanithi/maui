# FlexLayout2 vs. Legacy FlexLayout: Comparison

**Feature:** [dotnet/maui#20837](https://github.com/dotnet/maui/issues/20837) (and related FlexLayout sizing/wrapping issues)

**Implementation:** [feature/flexlayout2-row-column-gaps](https://github.com/dotnet/maui/tree/feature/flexlayout2-row-column-gaps), reviewed at [`a52be82`](https://github.com/dotnet/maui/commit/a52be82923f3e62782992a23db13c3860cc55604).

**Design specification:** [FlexLayout2.md](FlexLayout2.md) describes both engines, the switch, the API contract, open decisions, and validation status. This document only compares them.

## 1. Context

Apps keep `<FlexLayout>` and its attached properties. The legacy engine ([`Flex.cs`](../../src/Core/src/Layouts/Flex.cs) through [`FlexLayoutManager`](../../src/Core/src/Layouts/FlexLayoutManager.cs)) remains the default. An app opts in to the second built-in engine ([`FlexLayoutManager2`](../../src/Core/src/Layouts/FlexLayoutManager2.cs)) with:

```xml
<PropertyGroup>
    <UseFlexLayout2>true</UseFlexLayout2>
</PropertyGroup>
```

The property defaults to `false`. It emits the runtime option `Microsoft.Maui.RuntimeFeature.IsFlexLayout2Enabled` (`Trim="true"`), read by the internal `RuntimeFeature.IsFlexLayout2Enabled`. Each `FlexLayout` reads the switch once in its constructor. `FlexLayout2` names the engine, not a public control. The only public API added is `RowGap`/`ColumnGap` (and their bindable properties) on `FlexLayout`.

## 2. Necessity: Why a Separate Engine Instead of Patching `Flex.cs`

### Why not change `Flex.cs` in place

- `Flex.cs` is a C-to-C# port that operates on a mutable parallel tree of `Flex.Item` nodes mirroring the children. Basis, flex distribution, and positioning run together in `layout_item` and `layout_items`. The proposed behaviors are not independent fields; they change the same calculation:
  - **Gaps** would need new inputs in line packing, the wrap threshold, per-line extent, free space, and placement.
  - **Shrink accounting**: `layout_item` stops subtracting child sizes once `flex_dim` is nonpositive, and `layout_items` shares that partial deficit by `Shrink` alone.
  - **Clamp redistribution** requires freezing clamped items and redistributing in further rounds; the legacy loop applies one share per item.
  - **Zero vs. infinity**: `FlexLayout.Layout` converts `double.PositiveInfinity` to `0` before the engine runs, so the engine cannot tell the two apart.
  - **Desired size** is derived from the right/bottom extents of positioned frames, so alignment and wrapping affect cross-axis size.
- Changing any of these in place changes observable geometry for existing apps, even with both gaps at zero. Example from the managed tests: six `128 x 20` children in a `300`-wide, non-wrapping row. The sixth child's right edge is **`684`** in legacy (`LegacyLayoutKeepsItsExistingShrinkBehavior`) and **`300`** with opt-in (`AllOverflowingChildrenContributeToShrink_Issue20064`). An app tuned to the legacy overflow would see a different layout after an unconditional fix.
- A gated patch within `Flex.cs` is possible in principle, but was not implemented or benchmarked. The evidence supports keeping the legacy behavior untouched by default; it does not prove a second engine is the only possible implementation.

### Why a construction-time opt-in

- When the switch is unset or `false`, the constructor leaves `_independentManager` null. `CreateLayoutManager()` then returns `FlexLayoutManager`, and the legacy shadow tree, measure, and arrange code paths run as before. The managed regression tests for legacy behavior (for example the `684` case and the shared `Issue27520`/`Issue34464` cases) run in this mode. This is a code-path argument plus targeted tests, not a full-suite or native proof of identical behavior.
- With the switch on, new instances store a readonly `FlexLayoutManager2`, so an instance never changes engine during its lifetime. Apps gain `RowGap`/`ColumnGap` and the revised sizing without changing XAML tags or attached properties.
- `Trim="true"` with `[FeatureSwitchDefinition]` lets trimming treat the switch as a constant. Its actual effect on published apps has not been verified on this branch.

## 3. Architecture, Memory, and Lifecycle

| Concern | Legacy (default) | FlexLayout2 (opt-in) |
| --- | --- | --- |
| State ownership | `_root` `Flex.Item` shadow tree, created by `PopulateLayout()` in `OnParentSet` and cleared on detach. Each item holds a persistent `float[4]` frame. A nested legacy `FlexLayout` shares its `_root` with the parent tree. | No shadow tree; `OnParentSet` skips its creation. The manager reads children and flex values through `IFlexLayout` and works in reusable arrays of value-type item, line, measurement, and frame data (`Pass`). Each layout owns its own pass state. |
| Engine selection | No independent manager; `CreateLayoutManager()` returns `FlexLayoutManager`. | Selected once in `FlexLayout()` and stored in readonly `_independentManager`. A registered `ILayoutManagerFactory` still takes precedence in the base `Layout`. |
| Child bookkeeping | Lazy `_viewInfo` for non-bindable children only ([dotnet/maui#41550](https://github.com/dotnet/maui/pull/41550)), with `Shrink = 0` for new entries. Bindable children store attached values and are linked to their `Flex.Item`; changes mark it dirty. | Same lazy `_viewInfo`, with `Shrink = 1` for new non-bindable entries and null-safe `_viewInfo?.Remove`/`Clear`. Add, remove, and clear increment `_childrenVersion`. Attached-property changes with no `Flex.Item` invalidate the opted-in parent (`InvalidateIndependentFlexParent`). |
| Measure | Calculates full child frames, then derives desired size from maximum `Right`/`Bottom`. | Measures children and line extents. Records `PendingPlacement` instead of computing aligned frames. `GetFlexFrame` during measure materializes frames on demand. |
| Arrange | Recalculates frames using each child's cached `DesiredSize`; no remeasure at the final allocation. | Rebuilds the line plan for the actual bounds, reuses measurements whose offers still apply, and remeasures only when the final main-axis allocation or relevant cross offer differs. |
| Reentrancy | Shared shadow tree. | An outer pass reuses retained buffers; a reentrant pass allocates its own `Pass`. `_childrenVersion` stops publication and arrange after a structural change. Not a general thread-safety guarantee. |
| Nested layouts | Legacy-in-legacy share one tree. A legacy parent with an opted-in child creates an outer `Flex.Item` with a `SelfSizing` callback that measures the child. | Nested layouts are measured and arranged through `IView`, each running its own engine. Opted-in-in-opted-in and opted-in-in-legacy have direct size tests; legacy-in-opted-in has no dedicated mixed-engine assertion. |
| Trimming | Default value `false` keeps the legacy path. | Selection eligible for trimming via `Trim="true"` and `[FeatureSwitchDefinition]`; published-app retention and behavior unverified. |

## 4. Feature and CSS Flexbox Behavior

Examples are taken from [FlexLayoutTests.cs](../../src/Controls/tests/Core.UnitTests/Layouts/FlexLayoutTests.cs) and from section 7 of [FlexLayout2.md](FlexLayout2.md). Coordinates are content-local frames (before padding and the layout origin).

| Behavior | Legacy | FlexLayout2 | Concrete example |
| --- | --- | --- | --- |
| `RowGap` / `ColumnGap` | Valid values are stored and bindable but do not affect layout or invalidate measure. | `ColumnGap` is horizontal and `RowGap` vertical in every direction. Gaps count only between participating items or lines, never at the edges. They affect desired size, wrapping, free space, and placement. | Row, wrap, `RowGap=7`, `ColumnGap=5`, three `20 x 10` children, width `45`: desired size `45 x 27`; frames `(0,0)`, `(25,0)`, `(0,17)`. Column direction mirrors this: `(0,0)`, `(0,17)`, `(25,0)` (`GapsAffectWrapMeasurementAndPlacement`). |
| Invalid gaps | Same validation; not applicable to layout. | Accepts `0 <= gap <= float.MaxValue`, not NaN. Negative values, NaN, positive infinity, and values above `float.MaxValue` are logged and rejected; the previous value remains. | `-1`, `NaN`, `+Infinity`, `1e40` rejected (`InvalidGapsAreRejected`). |
| Main-axis min/max | One grow/shrink share per item; no freeze-and-redistribute step. | Repeated rounds freeze items at their min/max request and redistribute the remainder. Not a claim of full CSS automatic minimum sizing or cross-axis clamping. | Width `111`, three `10` bases, two `3` gaps, equal grow, caps `20` and `40` → slots `20`, `40`, `45`. Covered for grow and shrink on both axes by `ClampedItemsRedistributeSpaceAcrossMultipleRounds`. |
| Grow | Adds a proportional share of positive free space to the measured base (existing [dotnet/maui#34464](https://github.com/dotnet/maui/issues/34464) fix). | Same natural-base behavior, with the full line (margins, gaps) subtracted and clamp redistribution. | Both engines produce `125` and `175` (`GrowItemsPreserveNaturalSizeAndDistributeFreeSpaceEqually_Issue34464`). |
| Shrink | Stops counting children once remaining space is nonpositive; distributes that deficit by `Shrink` only. | Uses the whole line deficit; weights by `Shrink * BaseMain`, with clamps. | Six `128`-wide children, width `300`: sixth right edge `684` (legacy) vs. `300` (v2). Width `75`, bases `40`/`80`, min `30` on the first: v2 slots `30` and `45`. |
| `0` vs. `double.PositiveInfinity` | `FlexLayout.Layout` converts infinity to `0`; `SelfSizing` converts zero back to infinity in measure mode, so a true zero offer is indistinguishable. | Zero is a finite limit; infinity means unbounded: no wrapping and no flex distribution on that axis, but gaps still count. | Wrap with gaps, two `20 x 10` children: main limit `0` → `0 x 27` (one child per line, plus the row gap); unbounded → `45 x 10` (`ZeroMainConstraintIsNotTreatedAsUnconstrained`). |
| `Order` ties | Sort keys preserve insertion order for equal values. | Same result; sorts only when an inversion exists, comparing `(Order, original index)`. | `EqualOrderValuesKeepInsertionOrder` in both modes. |
| Reverse directions | Handled by the engine. | Main-axis reversal for `RowReverse`/`ColumnReverse`; cross-axis reversal for `FlexWrap.Reverse`; gaps are unchanged. | `RowReverse` + `FlexWrap.Reverse`, same gaps and children as above: frames `(25,17)`, `(0,17)`, `(25,0)` in measure and arrange (`GapsFollowReversedDirections`). |
| RTL | Platform layout performs visual mirroring. | Frames stay in logical slots; mirroring stays with the existing platform path. Native screen-coordinate checks are pending for this revision. | `InheritedRightToLeftLeavesWrappedSlotsLogicalForPlatformArrange` checks logical slots only. |
| `FlexPosition.Absolute` | Handled by the internal `Flex.Item` absolute branch. | Recognized only for `IFlexLayout` children (`Position` is a `FlexLayout` instance property). They do not join lines or consume gaps, and get an origin slot sized by explicit requests or zero. No leaf positioning API (open question in [FlexLayout2.md](FlexLayout2.md) section 6). | `ColumnGap=5`, `20`-wide child, absolute nested layout, `20`-wide child: desired `45 x 10`; third child at `X=25` (`AbsoluteNestedLayoutDoesNotCreateAGap`). |
| Remeasure at final allocation | No general path; arrange reuses `DesiredSize`. | Remeasures when the final main allocation or relevant cross offer changes. | Width-sensitive grow child resizes from `250 x 20` to `150 x 40` (`GrowingChildrenAreMeasuredAtTheirFinalWidth_Issue22371`). |
| Non-bindable child default `Shrink` | `0`. | `1`, matching the bindable default. | `CoreViewUsesDefaultShrink_Issue8240`. |

## 5. Issue Resolution Matrix

"Covered" means a managed test asserts the described FlexLayout2 behavior. It does not mean the original native reproduction has been verified on every platform. Tests are in [FlexLayoutTests.cs](../../src/Controls/tests/Core.UnitTests/Layouts/FlexLayoutTests.cs) unless noted.

| Issue | Legacy behavior | FlexLayout2 behavior | Test coverage | Native reproduction status |
| --- | --- | --- | --- | --- |
| [dotnet/maui#20837](https://github.com/dotnet/maui/issues/20837): gaps | No gap input; gap properties require opting in. | Physical row/column gaps in wrapping, sizing, distribution, and placement; edge spacing excluded. `Gap` supplies the spacing for either unset axis. | `GapsAffectWrapMeasurementAndPlacement`, `GapsFollowReversedDirections`, `GapUpdatesInvalidateAndExcludeCollapsedChildrenAndOuterEdges`, `InvalidGapsAreRejected`, `AbsoluteNestedLayoutDoesNotCreateAGap`; XAML `Maui20837`. | Android/iOS Sandbox before rebase; not rerun on `a52be82`. |
| [dotnet/maui#22371](https://github.com/dotnet/maui/issues/22371): width-sensitive grow | Child measured before final allocation; arrange keeps old height. | Remeasures at the final width; line height updates. | `GrowingChildrenAreMeasuredAtTheirFinalWidth_Issue22371` (`250 x 20` → `150 x 40`), `ArrangeRemeasuresWhenWidthTightensToThePreviouslyMeasuredWidth`. | Not confirmed. |
| [dotnet/maui#27520](https://github.com/dotnet/maui/issues/27520): margins, measure/arrange agreement | Existing targeted fix retained. | Margins included in line extents; stretch and grow not clamped to basis. | Shared `Issue27520` cases run in both modes. | Not a native text sweep. |
| [dotnet/maui#34464](https://github.com/dotnet/maui/issues/34464): grow from natural size | Already fixed. | Same result plus clamp redistribution. | `GrowItemsPreserveNaturalSizeAndDistributeFreeSpaceEqually_Issue34464` (both, `125`/`175`); `ClampedItemsRedistributeSpaceAcrossMultipleRounds` (v2). | Not applicable (managed). |
| [dotnet/maui#20064](https://github.com/dotnet/maui/issues/20064): overflowing row | Partial deficit; sixth right edge `684`. | Full deficit, weighted shrink; right edge `300`. | `AllOverflowingChildrenContributeToShrink_Issue20064`, `LegacyLayoutKeepsItsExistingShrinkBehavior`. | Not confirmed. |
| [dotnet/maui#23956](https://github.com/dotnet/maui/issues/23956): centered child height | Desired size derived from aligned frames. | Desired size from line extents; height `40`. | `CenteredChildContributesFullUnconstrainedHeight_Issue23956`; adapted device scroll-content case. | Original WinUI report not reproduced. |
| [dotnet/maui#5697](https://github.com/dotnet/maui/issues/5697): centered wrapped content | Desired size and frames come from positioned legacy frames; no legacy assertion on this branch. | Measure-only frame height `40`. | `CenteredWrappedContentRetainsMeasuredHeight_Issue5697`. | Not confirmed. |
| [dotnet/maui#6796](https://github.com/dotnet/maui/issues/6796): unconstrained measure | Infinity becomes `0`. | Infinity is unbounded: two `50 x 20` children measure `100 x 20` without wrapping. | `UnconstrainedMainAxisDoesNotWrap_Issue6796`, `ZeroMainConstraintIsNotTreatedAsUnconstrained`. | Not confirmed. |
| [dotnet/maui#8240](https://github.com/dotnet/maui/issues/8240): measure workarounds | Non-bindable child `Shrink = 0`; measure mode depends on frame extents. | Default `Shrink = 1`; size derived without changing child settings. | `CoreViewUsesDefaultShrink_Issue8240`. | Does not cover every related legacy measure-mode scenario. |

Not covered: the WinUI maximize/add-child freeze in [dotnet/maui#13133](https://github.com/dotnet/maui/issues/13133) was not reproduced and has no targeted fix. [dotnet/maui#6798](https://github.com/dotnet/maui/issues/6798) motivates deferred placement, but no native performance outcome is verified.

## 6. Performance and Allocation Comparison

[`FlexLayoutComparisonBenchmarker`](../../src/Core/tests/Benchmarks/Benchmarks/FlexLayoutBenchmarker.cs) sets the construction-time switch per case and runs three workloads at **10, 100, and 1,000** children. Each uses a `320`-unit-wide wrapping layout, both gaps at zero, and an unbounded height offer:

| Workload | Operation |
| --- | --- |
| `MeasureAndArrange` | Measure and arrange the populated layout. |
| `UpdateChildAndLayout` | Toggle the middle child's width between `18` and `22`, then lay out. |
| `AddRemoveChildAndLayout` | Add one child, lay out, then remove it. |

This is a managed timing and allocation comparison, not a native rendering benchmark.

**Historical results (not current-branch evidence).** .NET 11 base, macOS Arm64, BenchmarkDotNet `ShortRun` (one launch, three measured iterations per case). Each cell is **legacy → v2**, mean µs / bytes allocated per operation (not retained memory):

| Children | Measure + arrange | Update child width + layout | Add, lay out, remove |
| ---: | --- | --- | --- |
| 10 | 6.59 / 1,448 → 2.71 / 640 | 7.22 / 1,952 → 3.57 / 1,144 | 7.11 / 3,080 → 3.92 / 1,944 |
| 100 | 45.50 / 12,968 → 33.30 / 6,400 | 53.15 / 17,792 → 43.25 / 11,224 | 48.31 / 14,600 → 36.21 / 7,704 |
| 1,000 | 597.16 / 128,168 → 379.97 / 64,000 | 667.03 / 176,192 → 465.34 / 112,024 | 565.31 / 129,800 → 413.17 / 65,304 |

Qualifications:

- Some timings were noisy. The run predates the final switch-based implementation and the newer legacy baseline that includes dotnet/maui#41550.
- It does not establish 0-byte steady-state allocation, performance parity, or a speedup on `a52be82`. Retained pass buffers and reentrant scratch passes still allocate, and remeasuring at the final allocation can legitimately add child measure calls.
- Zero-gap workloads do not exercise nonzero gaps, clamping, or width-sensitive content.
- **Next step:** a matched Release run of all three workloads at all three counts on `a52be82` and its legacy baseline, recording SDK, target, and code-generation mode.

Measurement-count evidence (managed, functional rather than timing): `ShrinkAndGrowReuseAllocatedMeasureWhenArrangedAtDesiredHeight` asserts **two** `MeasureOverride` calls per child after a shrink measure/arrange and **four cumulative** per child after a subsequent grow measure/arrange. It proves reuse for those constraints, not a general call limit.

## 7. Advantages, Trade-Offs, and Migration

### Advantages

| For | Advantage |
| --- | --- |
| App developers | `RowGap`/`ColumnGap` on the existing `<FlexLayout>`, with no new control, tag, or attached property. |
| App developers | Overflowing rows shrink to fit, min/max caps redistribute space, zero and unbounded offers stay distinct, and width-sensitive children are remeasured at their final width. |
| App developers | Default apps keep legacy geometry; opting in is one project property. |
| Maintainers | New behavior lives in a separate internal manager; `Flex.cs` and `FlexLayoutManager.cs` are unchanged. |
| Maintainers | No shadow tree for opted-in layouts; measure-only work skips placement unless a frame is requested. |
| Maintainers | No platform handler or native view changes. |

### Trade-offs

| Trade-off | Detail |
| --- | --- |
| Two engines | Shared tests must run in both modes; fixes may need to be made twice or deliberately scoped to one engine. |
| Geometry differences | Opting in can change layout even with both gaps at zero (e.g. the `684` → `300` overflow). Apps must verify their screens. |
| Mixed nesting | Engines meet through a measurement boundary (`SelfSizing` or `IView.Measure`) rather than one shared tree. Legacy-in-opted-in lacks a dedicated assertion. |
| Custom code | Custom `ILayoutManagerFactory` managers and custom `IFlexLayout` implementations are not switched or made gap-aware. |
| Silent gaps on legacy | Valid gap values on an opted-out layout have no effect and no diagnostic (open decision). |
| Verification debt | Native `LayoutTests`, Mac Catalyst/Windows runs, trimmed/AOT publish, and current benchmarks are pending. |

### Migration

1. Set `<UseFlexLayout2>true</UseFlexLayout2>` in the app project (preferred for trimmed or Native AOT publishing). Untrimmed apps can instead call `AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.IsFlexLayout2Enabled", true)` before any `FlexLayout` is constructed.
2. Review layouts that overflow, use min/max requests, or contain wrapping text, since these are where the engines differ.
3. Replace spacing workarounds (margins or spacer views) with `RowGap`/`ColumnGap` where appropriate.
4. Any future default enablement depends on the criteria in [FlexLayout2.md](FlexLayout2.md) sections 6 and 7; none is proposed here.
