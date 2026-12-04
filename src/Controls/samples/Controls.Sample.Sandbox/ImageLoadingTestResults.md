# Image loading test results

Results for the [image loading matrix](MainPage.xaml.cs) on the
`feature/image-loading-coordinator` branch. Update the Windows section after testing.

The **Run all** verdicts check event counts, loading state, and event thread;
they do not verify the displayed images. E5 and F1 are separate manual cases.

## iOS

**Environment:** iPhone 18 Pro Max simulator, iOS 27.0.

**Automatic results:** 35 passed, 0 failed on the sequential run.

### Navigation away during loading

- **Status:** Unresolved, intermittent.
- **Reproduce:** Run E5: a page with a loading placeholder and a delayed image
  opens, then closes while the image is still loading.
- **Expected:** Navigation completes without an exception or stale completion events.
- **Observed:** An earlier version of the navigation-away scenario threw
  `InvalidOperationException: PlatformView cannot be null here` and crashed.
  The later E5 attempt did not reproduce it.
- The earlier stack led through handler disconnect and
  [`ResetCoordinatedLoad`](../../../Core/src/Platform/ImageSourcePartLoader.Coordinator.cs)
  to `Setter.SetImageSource(null)`. No fix was applied.

### Testing limitations

- VS Code launch and MauiDevFlow connectivity did not work during testing;
  command-line simulator deployment and temporary test instrumentation were used.
- F1 recycling, GIF animation, display-scale changes, and full placeholder visual
  verification remain unverified.

## Android

**Environment:** Android 16, API 36, arm64 emulator.

**Automatic results:** 35 passed, 0 failed. After E5 was run separately, the
sample summary showed 35 passed and 1 failed; F1 remained manual.

### Navigation away during loading (E5)

- **Status:** Failed on this run.
- **Reproduce:** Run E5 and wait for the page to close while its image loads.
- **Expected:** Navigation completes without an exception or stale completion events.
- **Observed:** `FAIL: scenario threw InvalidOperationException: PlatformView cannot be null here`.
  The sample caught the exception and the Android app remained alive.
- The message matches the iOS exception, but an Android stack was not captured;
  the exact Android call path has not been confirmed.

### Recycling observation (F1)

- **Status:** Needs follow-up; not a confirmed persistent defect.
- After quickly scrolling down, down, and up, row 10 was blank after a
  three-second wait, despite its GREEN label. On a repeat with a seven-second
  wait, row 10 and the other visible rows displayed the expected colors.
- Only a quick spot-check was performed; all 200 rows were not verified.

### Build and testing issues

- Building with an explicit `android-arm64` runtime identifier initially failed
  with `APT2260` because `drawable/splash` was missing. A standard build and
  deployment without the explicit runtime identifier succeeded; the cause of
  the first failure was not investigated.
- The successful build reported five `XA4301` duplicate native debugger-library
  warnings.
- The first UI hierarchy dump returned `null root node`; waking and unlocking
  the emulator resolved it.
- The F1 list appeared beneath the Android status bar. This is a sample
  presentation issue, not an established image-loading feature defect.
- Full placeholder visual verification and GIF animation remain unverified.

## Windows

**Status:** Not tested yet.

- **Environment:** _Add Windows version and device._
- **Automatic results:** _Add passed/failed counts._
- **E5 navigation away:** _Add result and any exception._
- **F1 recycling:** _Add visual result after scrolling._
- **Other issues and unverified cases:** _Add findings._

## Build commands used

From the repository root:

- iOS: `dotnet build src/Controls/samples/Controls.Sample.Sandbox/Maui.Controls.Sample.Sandbox.csproj -f net11.0-ios -p:RuntimeIdentifier=iossimulator-arm64` — **passed**.
- Android, explicit RID: `dotnet build src/Controls/samples/Controls.Sample.Sandbox/Maui.Controls.Sample.Sandbox.csproj -f net11.0-android -p:RuntimeIdentifier=android-arm64` — **failed**, missing splash resource.
- Android, build and deploy: `dotnet build src/Controls/samples/Controls.Sample.Sandbox/Maui.Controls.Sample.Sandbox.csproj -f net11.0-android -t:Run -p:AdbTarget="-s emulator-5554"` — **passed** with five warnings.

Mac Catalyst has not been tested.
