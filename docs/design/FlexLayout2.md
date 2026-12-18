# FlexLayout2 Opt-In Layout Engine and RowGap / ColumnGap Support

**Status:** Ready for design review; not an approved API contract or implementation sign-off.

**Feature:** [dotnet/maui#20837](https://github.com/dotnet/maui/issues/20837) (and related FlexLayout sizing/wrapping issues)

**Comparison:** [FlexLayout2Comparison.md](FlexLayout2Comparison.md)

**Implementation:** [feature/flexlayout2-row-column-gaps](https://github.com/dotnet/maui/tree/feature/flexlayout2-row-column-gaps), reviewed at [`a52be82`](https://github.com/dotnet/maui/commit/a52be82923f3e62782992a23db13c3860cc55604).

## 1. Purpose, Scope, and Necessity

`FlexLayout` lays out children along a **main axis** (horizontal in a row, vertical in a column), optionally wrapping onto lines along the **cross axis**. The proposal keeps the same `<FlexLayout>` control and adds a second built-in algorithm behind an opt-in. `FlexLayout2` names the engine, not a public control.

The [legacy algorithm](../../src/Core/src/Layouts/Flex.cs) is a C-to-C# port that works on a mutable parallel tree of `Flex.Item` objects. It has no row or column gap input. A gap-only patch could extend line packing, per-line size accounting, and placement. It would not by itself address the other changes in this proposal: separating desired size from aligned frames, distinguishing a zero constraint from an unbounded one, accounting for the whole line before shrink, distributing around min/max clamps, and remeasuring content at its allocation. These are coupled in legacy `layout_item` and `layout_items`. Changing them in place without a gate would change observable geometry; for example, in the same six-child overflow case the last child's right edge is `684` in legacy and `300` with opt-in.

The separate manager lets the new path own its measurements and placement without changing `Flex.cs` or `FlexLayoutManager.cs`. A gated patch within the existing engine is possible in principle; it was not implemented or benchmarked against this proposal. The evidence supports separating the compatibility behaviors, not a claim that a second engine was the only possible implementation.

**In scope:** The app-wide build/runtime switch, gap properties on `FlexLayout`, the cross-platform managed manager, mixed-engine nesting, and coverage through unit, XAML, and device tests and managed benchmarks. Existing XAML and C# keep `FlexLayout`, the attached properties `Grow`, `Shrink`, `Basis`, `Order`, and `AlignSelf`, and the existing instance property `Position`.

**Out of scope:** Native view or handler changes (including `LayoutViewGroup` and `LayoutHandler`), enabling the switch by default, new attached properties, changing the `IFlexLayout` interface, and claiming complete CSS Flexbox conformance.

## 2. Existing (`Legacy`) FlexLayout Specification

### Shadow tree and child state

- For the default path, [`FlexLayout.OnParentSet`](../../src/Controls/src/Core/Layout/FlexLayout.cs) calls `PopulateLayout()` when attached without a root and `ClearLayout()` on detachment. `_root` is a `Flex.Item`; its child nodes mirror the view list. `AddFlexItem` creates a node and initializes its state, or reuses the `_root` of a nested legacy `FlexLayout`. Leaf nodes get a `SelfSizing` callback. A nested legacy tree is laid out recursively from the outer root rather than performing a separate layout calculation on the nested root.
- `_viewInfo` is the [dotnet/maui#41550](https://github.com/dotnet/maui/pull/41550) lazy `Dictionary<IView, FlexInfo>` for non-`BindableObject` children only. It stores `Order`, `Grow`, `Shrink`, `AlignSelf`, `Basis`, and the optional `FlexItem`. Bindable children instead store attached values on the child and have an internal `FlexItemProperty` association.
- For bindable children, `MarkFlexItemPropertiesDirty` marks the node on both the changing and changed callbacks so a reentrant layout or `ClearValue` cannot leave the old value marked clean. `EnsureFlexItemPropertiesUpdated` refreshes the flex values when dirty (on every pass for direct non-bindable children), updates geometry such as margins, requested dimensions and visibility, and refreshes dirty attached values on nested legacy nodes.

### Measure and arrange

1. `FlexLayout.CrossPlatformMeasure` returns zero if there is no legacy root; otherwise it sets `InMeasureMode`, calls the manager, then clears the flag. [`FlexLayoutManager.Measure`](../../src/Core/src/Layouts/FlexLayoutManager.cs) subtracts padding from its offers and calls `FlexLayout.Layout`. **`FlexLayout.Layout`**, not `Flex.Item.Layout`, converts `double.PositiveInfinity` to `0` and casts other dimensions to `float` before invoking the root.
2. The legacy engine computes child frames during measure. `SelfSizing` converts a zero returned from `GetConstraints()` back to infinity in measure mode, calls `IView.Measure`, and gives Controls `Image` an unconstrained initial offer. The existing [dotnet/maui#27520](https://github.com/dotnet/maui/issues/27520) path accounts for margins and can tighten a known cross-axis size, without clamping the main-axis offer to the pre-flex basis. The engine then applies basis, flex distribution, and alignment. The manager scans the maximum `Right` and `Bottom` of non-collapsed child frames from zero, adds padding, and resolves the layout's explicit size, min/max, and external constraints for the final desired size.
3. `FlexLayoutManager.ArrangeChildren` recalculates frames at the actual bounds minus padding, rejects NaN frame components, and calls `Arrange` with the bounds origin and padding added. The legacy `SelfSizing` callback uses `DesiredSize` rather than calling `Measure` during arrange. It returns NaN on an axis with an explicit size so a newly changed size request is not overwritten by an older desired size.

### Limits of the legacy contract

There is no gap input. `layout_items` already preserves the measured base size and adds a proportional share of positive free space ([dotnet/maui#34464](https://github.com/dotnet/maui/issues/34464)); it does not freeze min/max-clamped items and redistribute the remainder. For shrink, `layout_item` stops subtracting child sizes once `flex_dim` is nonpositive, and `layout_items` distributes that deficit with `Shrink` alone, not `Shrink * base size` ([dotnet/maui#20064](https://github.com/dotnet/maui/issues/20064)). The zero/infinity conversion loses the original constraint distinction ([dotnet/maui#6796](https://github.com/dotnet/maui/issues/6796)). Because desired size is read from positioned frames, cross-axis sizing can depend on alignment and wrapping ([dotnet/maui#23956](https://github.com/dotnet/maui/issues/23956), [dotnet/maui#5697](https://github.com/dotnet/maui/issues/5697)). A new non-bindable child has legacy `FlexInfo.Shrink = 0`, despite the bindable default of `1` ([dotnet/maui#8240](https://github.com/dotnet/maui/issues/8240)). Child measure precedes the final flex allocation, so legacy arrange has no general remeasure-at-final-size path for width-sensitive content ([dotnet/maui#22371](https://github.com/dotnet/maui/issues/22371)); that is distinct from the existing targeted margin fix for dotnet/maui#27520.

## 3. Proposed New Implementation (`FlexLayout2` / `FlexLayoutManager2`) Specification

### Opt-in and construction

The switch follows the Windows CollectionView2 **wiring pattern**, not its current default or handler selection. Standard `FlexLayout` uses the same native handlers in both modes.

| Layer | Current behavior |
| --- | --- |
| MSBuild property `UseFlexLayout2` | [Controls targets](../../src/Controls/src/Build.Tasks/nuget/buildTransitive/netstandard2.0/Microsoft.Maui.Controls.targets) initialize an empty property to `false`. The app can set it in its project or pass `-p:UseFlexLayout2=true`. |
| `RuntimeHostConfigurationOption` | For a nonempty property, the targets emit `Microsoft.Maui.RuntimeFeature.IsFlexLayout2Enabled` with `Value="$(UseFlexLayout2)"` and `Trim="true"`. This is a runtime configuration value and a trimmer input, not a C# preprocessor symbol. |
| `RuntimeFeature.IsFlexLayout2Enabled` | The [internal getter](../../src/Core/src/RuntimeFeature.cs) uses `[FeatureSwitchDefinition]` and `AppContext.TryGetSwitch`, falling back to `IsFlexLayout2EnabledByDefault = false` when no switch is set. No public builder API is added. |
| `FlexLayout()` and `CreateLayoutManager()` | The constructor stores a `FlexLayoutManager2` in the readonly `_independentManager` field only when enabled. `CreateLayoutManager()` returns that instance if present or creates `FlexLayoutManager` otherwise. Later switch changes do not replace an existing instance's built-in engine. |

On an untrimmed runtime, `AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.IsFlexLayout2Enabled", true)` before construction is an alternative to the project property. The local Sandbox toggle changes the flag and recreates the preview, not the engine of an existing instance. Set the MSBuild property before publishing with full trimming or Native AOT; a runtime override is not a supported way to recover a path the trimmer removed. See [FeatureSwitches.md](FeatureSwitches.md).

In the Sandbox Debug build, open **Sections 3-5: Line controls**, **Sections 1-2: Gap and Flex shorthand**, or **Section 6: Baseline alignment** from the home page. Each page shows the legacy and opt-in engines together, regardless of the switch used for the issue demos. The legacy previews omit APIs that require opt-in.

The opted-in `CrossPlatformMeasure` delegates to the base implementation and restores the previous `InMeasureMode` in `finally`. The base [`Layout`](../../src/Controls/src/Core/Layout/Layout.cs) resolves a registered `ILayoutManagerFactory` before using `CreateLayoutManager()` and caches the result. The switch does not override that customization or force a custom manager to honor gaps. The legacy `FlexLayout.CrossPlatformMeasure` retains its existing direct manager initialization. Custom implementations of [`IFlexLayout`](../../src/Core/src/Core/IFlexLayout.cs) are not automatically switched.

### Public API and gap validation

| Member on `FlexLayout` | Type | Default / role |
| --- | --- | --- |
| `RowGap` | `double` | `0d`; minimum vertical spacing between items in column directions or between wrapped lines in row directions. |
| `ColumnGap` | `double` | `0d`; minimum horizontal spacing between items in row directions or between wrapped lines in column directions. |
| `RowGapProperty` | `static readonly BindableProperty` | Backing property of type `double`, default `0d`; uses `IsValidGap` and `OnGapChanged`. |
| `ColumnGapProperty` | `static readonly BindableProperty` | Backing property of type `double`, default `0d`; uses the same callbacks. |

Both use device-independent units and accept `gap >= 0 && gap <= float.MaxValue && !double.IsNaN(gap)`, including both endpoints. A negative value, `double.NaN`, `double.PositiveInfinity`, or a finite value greater than `float.MaxValue` is rejected. [`BindableObject.SetValueCore`](../../src/Controls/src/Core/BindableObject.cs) logs a validation warning and returns before storing the value or calling the change callback. An attempted assignment does not throw or coerce the value; the previous effective value (or default) remains.

A valid change on an opted-in layout copies both gaps into the built-in manager and invalidates measure. On a legacy instance the same validation applies, and valid values can be stored, bound, and read back, but `OnGapChanged` returns when `IndependentManager` is null. The gap does not affect measure or placement, request a new measure, or emit an opt-out-specific warning. Zero means no added gap, not a request to disable alignment spacing.

### Child lifecycle, invalidation, and nested interoperability

- The opted-in `OnParentSet` calls `base.OnParentSet()` and then skips legacy shadow-tree initialization. `AddFlexItem` records only non-bindable children in `_viewInfo` (initializing `Shrink = 1` and `Basis = FlexBasis.Auto`). Remove and clear use `_viewInfo?.Remove` and `_viewInfo?.Clear`, so a Controls-only child list needs no dictionary. Add, remove, and clear call `ChildrenChanged()` to increment `_childrenVersion` and invalidate cached frame/measurement counts and pending placement. `OnUpdate` goes through remove and add.
- The `Order`, `Grow`, `Shrink`, `AlignSelf`, and `Basis` changed callbacks keep the legacy dirty-node route when `MarkFlexItemPropertiesDirty` succeeds. Otherwise `InvalidateIndependentFlexParent` invalidates the direct parent if the child is a `VisualElement` and its parent is an opted-in `FlexLayout`. Non-bindable children use the parent-owned `Set*` helpers instead; changed values on an opted-in parent invalidate that layout. Container flex property changes invalidate the opted-in instance without a `_root` to update.
- **Legacy parent, opted-in child:** The parent needs a legacy item to allocate a slot. It creates an outer `Flex.Item` with a `SelfSizing` callback to measure the child, rather than borrowing a subtree the child does not have. The child owns layout of its own children. The parent item gets the child's `Position`; an opted-in child mirrors later changes to that legacy item. The callback still follows the parent's legacy constraints and arrange rules.
- **Opted-in parent, nested layout:** The parent works through `IView.Measure` (`MeasureChild`) and `IView.Arrange`, subject to normal measurement reuse and visibility/position rules. The nested layout runs its own selected path. Tests directly cover opted-in-inside-opted-in and opted-in-inside-legacy sizing; the inverse follows from the dispatch but does not have a dedicated mixed-engine regression assertion on this revision.

### Layout pipeline

1. **Resolve the container constraints.** `Measure` calls [`ResolveConstraints`](../../src/Core/src/Layouts/LayoutManager.cs) on each axis before subtracting `Padding`: use an explicit request if present, apply layout max then min, and cap by the external constraint. `Calculate` floors the inner dimensions at zero, preserving positive infinity. Desired content size gets padding added back and is resolved again against the original constraints. `ArrangeChildren` instead uses the supplied bounds minus padding, without re-resolving layout size requests; it adds the bounds origin and padding when arranging, and returns `bounds.Size`.
2. **Prepare the pass.** An outer `Calculate` reuses arrays from `_completedPass` for `Items`, `Lines`, `Measurements`, and `Frames`. Buffers grow geometrically as needed and are retained for reuse. A reentrant call gets a fresh `Pass` so its buffers do not overwrite the outer pass's working order or frames. `_childrenVersion` prevents publishing a pass after a structural change and stops the final arrange loop if a child callback changes the list. This is a publication guard, not a child-list snapshot or a general mutation/thread-safety guarantee. Reusing the buffers is not a claim that a complete steady-state layout allocates 0 bytes.
3. **Collect participation and order.** `CollectItems` does not pack or measure `Visibility.Collapsed` children; their frame is zero and arrange skips them. An `IFlexLayout` child with `Position == FlexPosition.Absolute` is excluded from line sizing and gaps, receives a frame at `(0, 0)` with each explicitly requested dimension or zero, and is still arranged as a non-collapsed child. A leaf without `IFlexLayout.Position` is not eligible. The pass reads `Order`, `Grow`, `Shrink`, `Basis` and alignment from the layout. `AlignSelf.Auto` uses the container's `AlignItems`. It sorts only on an order inversion, comparing `(Order, original index)` so equal values keep list order.
4. **Measure and resolve basis.** `MeasureItems` makes the initial main and cross offers from the available dimensions less child margins, floors them at zero, and caps the cross offer by an explicit cross request. An `IImage` instead receives an initial unconstrained offer in both axes. The main-axis start size comes from an explicit request or the natural result, overridden by a fixed `FlexBasis` or by a percentage of a bounded main limit, less the item's main-axis margins. Percentage basis does not override the starting size on an unbounded axis. The result is clamped to the main-axis min (at least zero) and max (unset means infinity; max is raised to min if necessary) and saved as `BaseMain`. `NeedsNewBasis` checks whether a direction or offer change can affect the cached natural measurement during arrange. An arrange-only pass with no valid measurement starts with the current requests or `DesiredSize`.
5. **Pack lines and account for gaps.** `Calculate` attempts to wrap only when wrapping is enabled and `mainLimit` is bounded. An item starts a new line when `i > first` and `line.Main + mainGap + outerMain > mainLimit + wrapTolerance`, where `outerMain` includes both main-axis margins. The tolerance is `0.1` on Android and Windows, `0` elsewhere. Row directions use `ColumnGap` on the main axis and `RowGap` on the cross axis; column directions swap these. Reversing a direction does not swap the gap properties. Gaps are charged only between participating items or lines, not at the edges. Desired main size is the largest finished line extent; desired cross size is the sum of line heights or widths plus `(lineCount - 1)` cross gaps when at least one line exists.
6. **Distribute and selectively remeasure.** `FinishLine` computes free space as `mainLimit - line.Main` (the line already includes margins and inner gaps). `DistributeFlex` uses `Grow` for positive free space and `Shrink * BaseMain` for a deficit, using the original clamped basis for weights in subsequent rounds. Items that reach a limit leave the eligible set, and the remaining space or deficit is shared among eligible items. It stops when there is no remaining space, no positive total eligible weight, or a round clamps nothing. Space can remain unused if all growth is capped, and a line can still overflow if its items cannot shrink further. `FinishLine` remeasures when an allocation is in use and the previous main-axis offer differs from the final allocation, or when the cross offer changes materially for an allocated item or eligible non-wrapped stretch item. `sameCross` treats equal offers as reusable and also avoids remeasurement in a row when the cross offer tightens exactly to the last measured cross size. An updated measurement can change the line's cross size; placement does not remeasure every item at the final `AlignContent.Stretch` line size.
7. **Place on demand or arrange.** During measure, no child is arranged. The manager records `PendingPlacement` so a measure-only `GetFlexFrame` can materialize aligned frames with `GetFrame`; unknown children or an invalidated pass return `Rect.Zero`. During arrange the manager recalculates the line plan for actual bounds, reusing measurements where valid, and calls `PlaceItems` before arranging. `PlaceItems` implements `AlignContent` across lines, `JustifyContent` within a line, and `AlignItems`/`AlignSelf` within each line, with main-axis reversal for `RowReverse`/`ColumnReverse` and cross-axis reversal for `FlexWrap.Reverse`. Justification operates on space left after gaps and can add spacing at the edges (e.g., `SpaceEvenly`); the gaps themselves never do. Cached frames are content-local slots before padding/origin and platform handling. The manager does not mirror them for RTL; existing platform layout behavior handles visual mirroring.

## 4. Comparison with the Legacy Engine

The side-by-side comparison of architecture, flexbox behavior, issue coverage, performance, and trade-offs is maintained separately in [FlexLayout2Comparison.md](FlexLayout2Comparison.md).

## 5. Code Changes

The table lists the 14 files in the implementation commit, excluding this design document and the local Sandbox sample.

| File | Responsibility |
| --- | --- |
| [Microsoft.Maui.Controls.targets](../../src/Controls/src/Build.Tasks/nuget/buildTransitive/netstandard2.0/Microsoft.Maui.Controls.targets) | Defaults `UseFlexLayout2` to `false` and emits the trim-aware runtime option. |
| [RuntimeFeature.cs](../../src/Core/src/RuntimeFeature.cs) | Adds the internal runtime switch definition, getter, and false fallback. |
| [FlexLayout.cs](../../src/Controls/src/Core/Layout/FlexLayout.cs) | Adds gap properties, constructor selection, property and child invalidation, manager/frame routing, and the legacy-parent bridge for opted-in children. |
| [FlexLayoutManager2.cs](../../src/Core/src/Layouts/FlexLayoutManager2.cs) | Adds the internal managed engine, reusable/reentrant passes, line measurement and placement, gap-aware wrapping, clamping, and measurement reuse. |
| [PublicAPI.Unshipped.txt (net)](../../src/Controls/src/Core/PublicAPI/net/PublicAPI.Unshipped.txt) | Records the new gap, line-control, and flex-sizing APIs. |
| [Android](../../src/Controls/src/Core/PublicAPI/net-android/PublicAPI.Unshipped.txt), [iOS](../../src/Controls/src/Core/PublicAPI/net-ios/PublicAPI.Unshipped.txt), [Mac Catalyst](../../src/Controls/src/Core/PublicAPI/net-maccatalyst/PublicAPI.Unshipped.txt), [Windows](../../src/Controls/src/Core/PublicAPI/net-windows/PublicAPI.Unshipped.txt) | Record the same Controls APIs for the platform targets. |
| [FlexLayoutTests.cs](../../src/Controls/tests/Core.UnitTests/Layouts/FlexLayoutTests.cs) | Exercises shared cases in both modes and adds targeted opt-in, legacy, sizing, gap, reentrancy, and child-lifecycle assertions. |
| [LayoutTests.cs](../../src/Controls/tests/DeviceTests/Elements/Layout/LayoutTests.cs) | Adds on-screen gap/wrap/RTL and runtime update cases, padded scroll content, and mixed-engine hosting; runs selected layout-cycle cases with both engines. |
| [Maui20837.xaml](../../src/Controls/tests/Xaml.UnitTests/Issues/Maui20837.xaml) | Declares `<FlexLayout>` with bound gaps and a child with `FlexLayout.Grow`. |
| [Maui20837.xaml.cs](../../src/Controls/tests/Xaml.UnitTests/Issues/Maui20837.xaml.cs) | Enables/restores the runtime switch for the XAML theory; verifies initial and updated binding values and the attached `Grow` value. |
| [FlexLayoutBenchmarker.cs](../../src/Core/tests/Benchmarks/Benchmarks/FlexLayoutBenchmarker.cs) | Adds the paired engine comparison for three child counts and three workloads. |

## 6. Design Decisions Requiring Confirmation

| Question for TL review | Current implementation | Decision needed |
| --- | --- | --- |
| FlexLayout2-only options on a legacy layout | Using `Gap`, `RowGap`, `ColumnGap`, `FlexLayout.Flex`, `FlexLayout.WrapBefore`, `JustifyLastLine`, or `MaxItemsPerLine` throws `InvalidOperationException` with the project opt-in instructions. A legacy layout also rejects children carrying the FlexLayout2-only attached properties. | Existing FlexLayout properties and the default engine remain unchanged. |
| Scope of `FlexPosition.Absolute` | `CollectItems` recognizes absolute children via `IFlexLayout.Position`. `Position` is a `FlexLayout` instance property, not an attached positioning API for `Label` or `BoxView`. | Keep that scope or design an explicit leaf positioning contract, with a way to set and read it, define sizing/origin, and invalidate the owning layout. Changing the type check alone does not provide that contract. |
| Default enablement | The MSBuild default and `IsFlexLayout2EnabledByDefault` are both `false`. | Agree on parity, regression, native-platform, trimming/AOT, and performance criteria and a release timeline before considering a coordinated default change. No default flip is proposed here. |

## 7. Overall Use Cases and Acceptance Criteria

| Use case | Expected behavior with the opted-in built-in manager |
| --- | --- |
| Wrapping toolbar with both gaps | In row direction `ColumnGap` separates neighboring commands and contributes to the wrap threshold; `RowGap` separates adjacent wrapped rows. |
| Equal grow with `MaximumWidthRequest` | At width `111`, three `10`-unit bases, two `3`-unit gaps, equal grow, and caps of `20` and `40` produce flex slots of `20`, `40`, and `45`. Unused share goes to children that can still grow. |
| Weighted shrink with `MinimumWidthRequest` | At width `75`, bases `40` and `80`, equal shrink factors, no gap, and a minimum of `30` on the first child produce slots of `30` and `45` (assuming no other limits). The first freezes and the rest of the deficit goes to the second. |
| Multiline text in flex items | A changed final width can trigger a new child measurement and update line height, rather than keeping the height measured at a wider offer. Native text and clipping still need platform checks. |
| RTL wrapping | Logical slots retain normal gap spacing; screen order and geometry must be checked through the native platform path. `RowReverse` and `FlexWrap.Reverse` remain separate layout choices. |
| Nested legacy/v2 layouts | Each instance keeps its own selection. The new layout's gap-inclusive desired size can contribute to a legacy parent's slot through the self-sizing bridge. Ordinary project opt-in selects the same built-in path for newly constructed layouts. |

In the app's `.csproj`:

```xml
<PropertyGroup>
    <UseFlexLayout2>true</UseFlexLayout2>
</PropertyGroup>
```

In XAML, keep using `<FlexLayout>`:

```xml
<FlexLayout Direction="Row"
            Wrap="Wrap"
            AlignContent="Start"
            Gap="12"
            RowGap="8">
    <Button Text="New" FlexLayout.Flex="1 1 Auto" />
    <Button Text="Open" />
    <Button Text="Export" />
</FlexLayout>
```

`Gap` supplies both axis gaps unless an individual axis is set, even to zero.
`FlexLayout.Flex` takes `grow shrink basis`; each explicitly set `Grow`, `Shrink`,
or `Basis` overrides only that component. Clearing a specific value restores
the shorthand, independent of XAML attribute order. The existing individual
properties do not have to be rewritten to use the shorthand.

**Proposed merge gates**

1. Confirm with TL that the existing XAML tag and existing attached properties remain intact, that the new API entries match on each target, and that the reviewed opt-out and absolute-positioning behavior is intentional.
2. Confirm default and explicit `false` select legacy behavior; verify `true` via the project property in actual launched apps, including the emitted option and layout geometry. Prove that changing the runtime flag affects new instances only and preserves manager-factory dispatch.
3. Pass the targeted managed and XAML suites on the PR head, with geometry assertions for wrap, gaps, runtime updates, reverse directions, zero vs. unbounded offers, clamping, shrink/grow measurement reuse, nesting, and established legacy regressions.
4. Pass targeted native `LayoutTests` on Android, iOS, Mac Catalyst, and Windows. Record actual screen placement, gap updates, RTL, scroll containment, mixed nesting, and layout-cycle checks. Reproduce the original issue scenarios separately before claiming platform issue closure.
5. Verify the supported Release, full-trim, and Native AOT configurations with the switch both off and on. Record publish/build diagnostics and launched geometry rather than inferring success from runtime configuration alone.
6. Run comparable Release measurements on the PR head and the intended baseline, record the SDK/target/code-generation mode and results, and review any regression before making a performance or default-enable recommendation.

## 8. Validation Status and Follow-Up Items

| Check | Result and scope |
| --- | --- |
| `FlexLayoutTests` + `FlexLayout2Tests` | **104/104 passed** on the updated `main` base used for `a52be82` (.NET 12, macOS Arm64, Debug, API validation enabled). The test classes save and restore the effective switch value per test, and the suite includes `ManagedChildrenCanBeRemovedAndClearedWithoutCoreBookkeeping`. |
| `Maui20837` XAML | **2/2 passed** before the rebase and **2/2 passed again** on the updated base used for `a52be82` (same managed target/configuration). The saved result confirms the total, not a separate guarantee for every XAML inflator or native layout. |
| Android Sandbox (`emulator-5554`) | **Before rebase:** Build with `-p:UseFlexLayout2=true` reported the switch as `true` in `runtimeconfig.json`; the Gaps preset measured `gapX=12` without touching the runtime toggle after launch. A separate live-toggle smoke check covered all ten presets. Not rerun on `a52be82`. |
| iOS Sandbox (`iPhone 18 Pro Max` simulator) | **Before rebase:** Live switching exercised both engines across ten presets, with the Gaps preset measuring `0` off and `12` on. No current-branch device run or iOS build-property runtime check is recorded. |
| `Controls.DeviceTests` `LayoutTests` | **Not run on `a52be82`.** An earlier .NET 11 Android class run had 35 passes and 2 skips, including passing flex gap/wrap in LTR and RTL. That is historical evidence for the earlier implementation only. |
| Mac Catalyst and Windows (WinUI) | No native test or Sandbox run recorded for this revision. |
| Release, full trimming, and Native AOT app validation | No completed app publish-and-launch validation for this revision. The trim metadata is present; its effect is not established by the Debug results. |
| Post-refactor performance | No completed benchmark measurements on `a52be82`; the earlier managed ShortRun in [FlexLayout2Comparison.md](FlexLayout2Comparison.md) is not current-branch evidence. |

The saved `newbranch-unit.log` and `newbranch-xaml.log` are from these targeted commands (run from the repository root before creating the implementation commit, with the same implementation staged):

```sh
export MSBUILDDISABLENODEREUSE=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
flags="-f net12.0 -p:IncludeAndroidTargetFrameworks=false -p:IncludeIosTargetFrameworks=false -p:IncludeMacCatalystTargetFrameworks=false -p:IncludeMacOSTargetFrameworks=false -p:PublicApiType=Validate --no-progress"

# Passed: 104 tests, 0 failed, 0 skipped.
./.dotnet/dotnet test --project src/Controls/tests/Core.UnitTests/Controls.Core.UnitTests.csproj $flags -- --filter 'FullyQualifiedName~.Layouts.FlexLayoutTests|FullyQualifiedName~.Layouts.FlexLayout2Tests'

# Passed: 2 tests, 0 failed, 0 skipped.
./.dotnet/dotnet test --project src/Controls/tests/Xaml.UnitTests/Controls.Xaml.UnitTests.csproj $flags -- --filter 'FullyQualifiedName~.Maui20837'
```

**Follow-up for PR readiness**

- [ ] Resolve the design questions in section 6 and update the public contract and matching tests if the decisions change behavior.
- [ ] Run the targeted native matrix following [LocalBuildAndTest.md](../testing/LocalBuildAndTest.md). Record the commit, target, executed test counts/results, and any unverified original reproductions. Check both directions of mixed-engine nesting and isolate a gap-only change from a simultaneous resize in the device coverage.
- [ ] Verify unset, explicit `false`, and `true` build settings across the native app targets, then publish the supported trimmed/AOT cases and verify launch behavior and geometry on both paths.
- [ ] Run `FlexLayoutComparisonBenchmarker` in a matched Release comparison. Record timings and allocations at 10/100/1,000 children for all three workloads; separately exercise nonzero gaps, clamping, and width-sensitive content before extrapolating beyond the zero-gap benchmark.
- [ ] Attach the exact test/build/benchmark commands and results to the PR, separating verified behavior from untested platforms and open issues. No full-suite or device rerun was performed for this documentation update.
