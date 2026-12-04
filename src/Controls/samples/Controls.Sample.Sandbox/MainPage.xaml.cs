using System.Diagnostics;
using System.IO.Compression;
using System.Text;

namespace Maui.Controls.Sample;

// Test matrix for Image.LoadingPlaceholder / ErrorPlaceholder / ImageLoaded / ImageLoadFailed (dotnet/maui#480).
// Every case creates a fresh Image, runs a scenario, then auto-checks the event counters / IsLoading after a delay.
// Colors must still be checked visually: GRAY = loading placeholder, RED = error placeholder, GREEN / BLUE = requested image.
public partial class MainPage : ContentPage
{
	internal static readonly byte[] GrayPng = Png(150, 150, 150), RedPng = Png(220, 40, 40), GreenPng = Png(40, 170, 70), BluePng = Png(40, 90, 220);
	static readonly byte[] WideGrayPng = Png(150, 150, 150, 64, 16), SmallGrayPng = Png(150, 150, 150, 24, 24), LargeGreenPng = Png(40, 170, 70, 96, 96);
	const string BadUrl = "https://invalid.invalid/missing.png";
	const string GifUrl = "https://upload.wikimedia.org/wikipedia/commons/2/2c/Rotating_earth_%28large%29.gif";

	readonly List<(TestCase Case, Func<TestCase, Task> Run)> _cases = new();
	readonly Label _summary = new() { FontAttributes = FontAttributes.Bold, AutomationId = "Summary" };

	public MainPage()
	{
		InitializeComponent();
		Title = "Image loading test matrix";

		var stack = new VerticalStackLayout { Padding = 12, Spacing = 12 };
		stack.Add(new Label
		{
			FontSize = 13,
			Text =
				"HOW TO USE: tap 'Run all' (or 'Run' on one case). Each case shows its own image, live status and an automatic verdict:\n" +
				"  ✅ PASS = events / IsLoading match 'Expected'.  ❌ FAIL = mismatch (reason shown).  👀 = manual/visual only.\n" +
				"A PASS checks counters only — ALSO confirm the colors: GRAY = loading placeholder, RED = error placeholder, " +
				"GREEN / BLUE = requested image, light frame = no image.\n" +
				"'Run all' runs the cases one at a time (about 1–2 minutes) so timings are not skewed. (network) cases need internet. " +
				"(manual) cases are excluded from 'Run all'.\n\n" +
				"PLATFORM NOTES: iOS / Mac Catalyst, Android and Windows each apply images through their own coordinator partial, so run the full " +
				"matrix on every platform. Android: watch GIF animation (B8) and detach/re-attach (E4). iOS / Mac Catalyst: moving the window to a " +
				"display with a different scale must reload FontImageSource (B4, C9). Windows: same expectations; it has its own coordinator file.",
		});

		var runAll = new Button { Text = "Run all", AutomationId = "RunAll" };
		// Sequential so each case's timing verdict is not skewed by other cases loading concurrently (E3 covers rapid changes).
		runAll.Clicked += async (s, e) =>
		{
			runAll.IsEnabled = false;
			try
			{
				foreach (var (testCase, run) in _cases)
					await testCase.RunAsync(run);
			}
			finally
			{
				runAll.IsEnabled = true;
			}
		};
		stack.Add(runAll);
		stack.Add(_summary);

		Section(stack, "A. Basics and API gating");
		Add(stack, "A1. Legacy path – no placeholders, no events",
			"groceries image appears exactly as before this feature. Nothing subscribed, so the old loading path is used. IsLoading ends False.",
			tc => tc.Image.Source = "groceries.png",
			tc => tc.Expect(0, 0), events: Events.None);
		Add(stack, "A2. ImageLoaded with a file source",
			"groceries image. Loaded=1, Failed=0, IsLoading=False, events on UI thread.",
			tc => tc.Image.Source = "groceries.png",
			tc => tc.Expect(1, 0));
		Add(stack, "A3. Only ImageLoadFailed subscribed",
			"Subscribing just the failure event also enables the feature. Light frame. Failed=1 (Loaded is not subscribed).",
			tc => tc.Image.Source = SlowFail(0),
			tc => tc.Expect(0, 1), events: Events.FailedOnly);
		Add(stack, "A4. Events raised on the UI thread",
			"Image bytes are produced on a background thread. GREEN. Loaded=1 and status shows 'UI thread: yes'.",
			tc => tc.Image.Source = new StreamImageSource { Stream = ct => Task.Run<Stream>(async () => { await Task.Delay(500, ct); return new MemoryStream(GreenPng); }, ct) },
			tc => tc.Expect(1, 0));
		Add(stack, "A5. Unsubscribe events → back to legacy path",
			"GREEN loads (Loaded=1). At 1 s events are unsubscribed and Source changes: BLUE appears, no crash, Loaded stays 1.",
			async tc =>
			{
				tc.Image.Source = Fast(GreenPng);
				await Task.Delay(1000);
				tc.Untrack();
				tc.Image.Source = Fast(BluePng);
			},
			tc => tc.Expect(1, 0), checkAfterMs: 2500);
		Add(stack, "A6. XAML: string placeholder + compiled bindings",
			"Image declared in XAML (XamlImageCase.xaml) with an invalid URL. groceries image (bound ErrorPlaceholder) appears. Failed=1, Loaded=0.",
			tc =>
			{
				var view = new XamlImageCase { BindingContext = new XamlImageCaseViewModel() };
				tc.Adopt(view.Image, view);
			},
			tc => tc.Expect(0, 1), checkAfterMs: 6000);

		Section(stack, "B. Source types");
		Add(stack, "B1. Stream source",
			"GREEN. Loaded=1, Failed=0.",
			tc => tc.Image.Source = Fast(GreenPng),
			tc => tc.Expect(1, 0));
		Add(stack, "B2. Remote URL + LoadingPlaceholder (network)",
			"GRAY briefly, then a photo. Loaded=1, Failed=0.",
			tc =>
			{
				tc.Image.LoadingPlaceholder = Fast(GrayPng);
				tc.Image.Source = new UriImageSource { Uri = new Uri($"https://picsum.photos/seed/{DateTime.Now.Ticks}/300/300"), CachingEnabled = false };
			},
			tc => tc.Expect(1, 0), checkAfterMs: 8000);
		Add(stack, "B3. Cached URL loaded twice (network)",
			"Photo loads, then a NEW UriImageSource with the same URL is set (served from cache). Photo stays. Loaded=2 (cache hits are reported too).",
			async tc =>
			{
				var uri = new Uri("https://picsum.photos/seed/maui480/300/300");
				tc.Image.Source = new UriImageSource { Uri = uri, CachingEnabled = true };
				await tc.WaitForEventsAsync(1, 8000);
				tc.Image.Source = new UriImageSource { Uri = uri, CachingEnabled = true };
			},
			tc => tc.Expect(2, 0), checkAfterMs: 11000);
		Add(stack, "B4. FontImageSource as Source",
			"Purple 'Ab' glyph. Loaded=1, Failed=0.",
			tc => tc.Image.Source = new FontImageSource { Glyph = "Ab", FontFamily = "Lobster Two", Color = Colors.Purple, Size = 60 },
			tc => tc.Expect(1, 0));
		Add(stack, "B5. Missing file + ErrorPlaceholder",
			"File 'does_not_exist.png' is not in the app. RED. Failed=1, Loaded=0.",
			tc => { tc.Image.ErrorPlaceholder = Fast(RedPng); tc.Image.Source = "does_not_exist.png"; },
			tc => tc.Expect(0, 1));
		Add(stack, "B6. Stream returns null + ErrorPlaceholder",
			"RED. Failed=1 with a 'no image' style message, Loaded=0. No crash.",
			tc => { tc.Image.ErrorPlaceholder = Fast(RedPng); tc.Image.Source = new StreamImageSource { Stream = ct => Task.FromResult<Stream>(null!) }; },
			tc => tc.Expect(0, 1));
		Add(stack, "B7. Empty source with both placeholders",
			"Source = \"\" counts as no image: light frame, NO gray or red placeholder, Loaded=0, Failed=0, IsLoading=False.",
			tc => { tc.Image.LoadingPlaceholder = Fast(GrayPng); tc.Image.ErrorPlaceholder = Fast(RedPng); tc.Image.Source = ""; },
			tc => tc.Expect(0, 0));
		var gif = Add(stack, "B8. Animated GIF + LoadingPlaceholder (network)",
			"GRAY, then a rotating earth that keeps animating (IsAnimationPlaying=True). 'Toggle animation' must stop/restart it. Loaded=1.",
			tc => { tc.Image.IsAnimationPlaying = true; tc.Image.LoadingPlaceholder = Fast(GrayPng); tc.Image.Source = new UriImageSource { Uri = new Uri(GifUrl) }; },
			tc => tc.Expect(1, 0), checkAfterMs: 10000);
		gif.AddButton("Toggle animation", () => gif.Image.IsAnimationPlaying = !gif.Image.IsAnimationPlaying);

		Section(stack, "C. Placeholders");
		Add(stack, "C1. Slow load (3 s) + LoadingPlaceholder",
			"GRAY with IsLoading=True for ~3 s, then GREEN. Loaded=1 @~3s, Failed=0.",
			tc => { tc.Image.LoadingPlaceholder = Fast(GrayPng); tc.Image.Source = Slow(GreenPng, 3000); },
			tc => tc.Expect(1, 0, sawLoading: true), checkAfterMs: 4000);
		Add(stack, "C2. Invalid URL + ErrorPlaceholder",
			"RED. Failed=1 with the error message. Source is NOT replaced (status still shows the invalid URL).",
			tc => { tc.Image.ErrorPlaceholder = Fast(RedPng); tc.Image.Source = BadUrl; },
			tc => tc.Expect(0, 1), checkAfterMs: 6000);
		Add(stack, "C3. Slow failure (2 s) + both placeholders",
			"GRAY for ~2 s, then RED. Failed=1 @~2s, Loaded=0.",
			tc => { tc.Image.LoadingPlaceholder = Fast(GrayPng); tc.Image.ErrorPlaceholder = Fast(RedPng); tc.Image.Source = SlowFail(2000); },
			tc => tc.Expect(0, 1, sawLoading: true), checkAfterMs: 3000);
		Add(stack, "C4. Failure without ErrorPlaceholder",
			"Light frame. Failed=1, Loaded=0. No crash.",
			tc => tc.Image.Source = SlowFail(0),
			tc => tc.Expect(0, 1));
		Add(stack, "C5. Broken ErrorPlaceholder",
			"Light frame. Failed=1 exactly — the placeholder's own failure is NOT reported. No crash.",
			tc => { tc.Image.ErrorPlaceholder = BadUrl; tc.Image.Source = SlowFail(0); },
			tc => tc.Expect(0, 1), checkAfterMs: 6000);
		Add(stack, "C6. Broken LoadingPlaceholder",
			"Light frame while loading, then GREEN at ~1.5 s. Loaded=1, Failed=0 (placeholder failure NOT reported, does not block the real image).",
			tc => { tc.Image.LoadingPlaceholder = BadUrl; tc.Image.Source = Slow(GreenPng, 1500); },
			tc => tc.Expect(1, 0), checkAfterMs: 6000);
		Add(stack, "C7. LoadingPlaceholder is the same instance as Source",
			"Placeholder is skipped: light frame (no early green) for ~1.5 s, then GREEN. Loaded=1.",
			tc => { var source = Slow(GreenPng, 1500); tc.Image.LoadingPlaceholder = source; tc.Image.Source = source; },
			tc => tc.Expect(1, 0), checkAfterMs: 2500);
		Add(stack, "C8. Empty LoadingPlaceholder (\"\")",
			"Empty placeholder is ignored: light frame for ~1.5 s, then GREEN. Loaded=1, Failed=0.",
			tc => { tc.Image.LoadingPlaceholder = ""; tc.Image.Source = Slow(GreenPng, 1500); },
			tc => tc.Expect(1, 0), checkAfterMs: 2500);
		Add(stack, "C9. FontImageSource as LoadingPlaceholder",
			"Purple 'Ab' glyph for ~2 s, then GREEN. Loaded=1.",
			tc => { tc.Image.LoadingPlaceholder = new FontImageSource { Glyph = "Ab", FontFamily = "Lobster Two", Color = Colors.Purple, Size = 60 }; tc.Image.Source = Slow(GreenPng, 2000); },
			tc => tc.Expect(1, 0, sawLoading: true), checkAfterMs: 3000);
		Add(stack, "C10. Aspect applies to placeholders",
			"Aspect=Fill with a wide 64x16 GRAY placeholder: GRAY stretches over the WHOLE frame for ~2 s (not a thin band), then GREEN fills it. Loaded=1.",
			tc => { tc.Image.Aspect = Aspect.Fill; tc.Image.LoadingPlaceholder = Fast(WideGrayPng); tc.Image.Source = Slow(GreenPng, 2000); },
			tc => tc.Expect(1, 0), checkAfterMs: 3000);
		Add(stack, "C11. Auto-sized image (no Width/HeightRequest)",
			"Small 24 px GRAY square for ~2 s, then the layout grows to a larger 96 px GREEN square. Loaded=1 and final width > loading width.",
			async tc =>
			{
				tc.Image.WidthRequest = tc.Image.HeightRequest = -1;
				tc.Image.HorizontalOptions = tc.Image.VerticalOptions = LayoutOptions.Start;
				tc.Image.LoadingPlaceholder = Fast(SmallGrayPng);
				tc.Image.Source = Slow(LargeGreenPng, 2000);
				await Task.Delay(1000);
				tc.Data = tc.Image.Width;
			},
			tc => tc.Expect(1, 0) ?? (tc.Image.Width > (double)tc.Data! ? null : $"width did not grow ({tc.Data:0} → {tc.Image.Width:0})"),
			checkAfterMs: 3000);

		Section(stack, "D. Runtime changes");
		Add(stack, "D1. ErrorPlaceholder added after failure",
			"Light frame + Failed=1, then at 1 s ErrorPlaceholder is set: the image reloads, fails again and shows RED. Failed=2.",
			async tc => { tc.Image.Source = SlowFail(0); await Task.Delay(1000); tc.Image.ErrorPlaceholder = Fast(RedPng); },
			tc => tc.Expect(0, 2), checkAfterMs: 2000);
		Add(stack, "D2. ErrorPlaceholder removed after failure",
			"RED + Failed=1, then at 1 s ErrorPlaceholder = null: the image reloads and shows the light frame. Failed=2.",
			async tc => { tc.Image.ErrorPlaceholder = Fast(RedPng); tc.Image.Source = SlowFail(0); await Task.Delay(1000); tc.Image.ErrorPlaceholder = null; },
			tc => tc.Expect(0, 2), checkAfterMs: 2000);
		Add(stack, "D3. LoadingPlaceholder changed after success",
			"GREEN + Loaded=1, then at 1 s LoadingPlaceholder changes: the source reloads (brief GRAY), GREEN again. Loaded=2.",
			async tc => { tc.Image.Source = Fast(GreenPng); await Task.Delay(1000); tc.Image.LoadingPlaceholder = Fast(GrayPng); },
			tc => tc.Expect(2, 0), checkAfterMs: 2500);
		Add(stack, "D4. New Source instance with the same file",
			"groceries, then a NEW FileImageSource for the same file at 1 s. groceries stays. Loaded=2.",
			async tc => { tc.Image.Source = "groceries.png"; await Task.Delay(1000); tc.Image.Source = "groceries.png"; },
			tc => tc.Expect(2, 0), checkAfterMs: 2500);
		Add(stack, "D5. Same Source instance assigned again",
			"GREEN, the SAME instance is re-assigned at 1 s → no reload. Loaded=1.",
			async tc => { var source = Fast(GreenPng); tc.Image.Source = source; await Task.Delay(1000); tc.Image.Source = source; },
			tc => tc.Expect(1, 0), checkAfterMs: 2500);
		Add(stack, "D6. Success → failure → success",
			"GREEN, RED at 1 s, then BLUE at 2 s (error placeholder gone). Loaded=2, Failed=1.",
			async tc =>
			{
				tc.Image.ErrorPlaceholder = Fast(RedPng);
				tc.Image.Source = Fast(GreenPng);
				await Task.Delay(1000);
				tc.Image.Source = SlowFail(0);
				await Task.Delay(1000);
				tc.Image.Source = Fast(BluePng);
			},
			tc => tc.Expect(2, 1), checkAfterMs: 3000);

		Section(stack, "E. Races and lifecycle");
		Add(stack, "E1. Replace Source while loading",
			"GRAY, then BLUE at ~1 s. Stays BLUE (never turns GREEN at ~4 s). Loaded=1, Failed=0 (canceled load not reported).",
			async tc => { tc.Image.LoadingPlaceholder = Fast(GrayPng); tc.Image.Source = Slow(GreenPng, 4000); await Task.Delay(1000); tc.Image.Source = Fast(BluePng); },
			tc => tc.Expect(1, 0), checkAfterMs: 5000);
		Add(stack, "E2. Clear Source while loading",
			"GRAY, then light frame at ~1 s and still empty after 3 s. IsLoading=False, Loaded=0, Failed=0.",
			async tc => { tc.Image.LoadingPlaceholder = Fast(GrayPng); tc.Image.Source = Slow(GreenPng, 3000); await Task.Delay(1000); tc.Image.Source = null; },
			tc => tc.Expect(0, 0), checkAfterMs: 4000);
		Add(stack, "E3. Rapid reloads (5 sources in 1 s)",
			"Only the last image (BLUE) stays; no GREEN flash after it. Loaded=1, Failed=0.",
			async tc =>
			{
				tc.Image.LoadingPlaceholder = Fast(GrayPng);
				for (int i = 0; i < 4; i++)
				{
					tc.Image.Source = Slow(GreenPng, 1500);
					await Task.Delay(250);
				}
				tc.Image.Source = Slow(BluePng, 1000);
			},
			tc => tc.Expect(1, 0), checkAfterMs: 3500);
		Add(stack, "E4. Detach and re-attach a loaded image",
			"GREEN, removed from the layout at 1 s, re-added at 1.5 s. Still GREEN, Loaded=1 (re-attaching must not reload or blank it).",
			async tc =>
			{
				tc.Image.LoadingPlaceholder = Fast(GrayPng);
				tc.Image.Source = Fast(GreenPng);
				await Task.Delay(1000);
				var host = (Layout)tc.Image.Parent;
				host.Remove(tc.Image);
				await Task.Delay(500);
				host.Add(tc.Image);
			},
			tc => tc.Expect(1, 0), checkAfterMs: 2500);
		Add(stack, "E5. Navigate away while loading (manual)",
			"A page with a 3 s image opens and closes after 1 s. Must not crash; after 4 s Loaded=0, Failed=0. " +
			"Watch for 'PlatformView cannot be null here' – seen once on iOS when the handler disconnected mid-load (not reproduced on re-run).",
			async tc =>
			{
				var image = new Image { WidthRequest = 100, HeightRequest = 100, LoadingPlaceholder = Fast(GrayPng) };
				tc.Track(image);
				image.Source = Slow(GreenPng, 3000);
				await Navigation.PushAsync(new ContentPage { Title = "Closing in 1 s", Content = image });
				await Task.Delay(1000);
				await Navigation.PopAsync();
			},
			tc => tc.Expect(0, 0), checkAfterMs: 4000, includeInRunAll: false);

		Section(stack, "F. Lists");
		Add(stack, "F1. CollectionView recycling (manual)",
			"Tap 'Run' and scroll fast up and down. Each row shows GRAY while loading, then the color named in its label. " +
			"After scrolling stops no row shows another row's color.",
			tc => Navigation.PushAsync(new RecyclingPage()), check: null, events: Events.None, includeInRunAll: false);

		Content = new ScrollView { Content = stack };
		UpdateSummary();
	}

	void UpdateSummary()
	{
		var all = _allCases;
		_summary.Text = $"Summary: ✅ {all.Count(c => c.State == VerdictState.Pass)} passed   ❌ {all.Count(c => c.State == VerdictState.Fail)} failed   " +
			$"⏳ {all.Count(c => c.State == VerdictState.Running)} running   of {all.Count} cases";
	}

	readonly List<TestCase> _allCases = new();

	static void Section(Layout stack, string text) =>
		stack.Add(new Label { Text = text, FontSize = 18, FontAttributes = FontAttributes.Bold, Margin = new Thickness(0, 8, 0, 0) });

	TestCase Add(Layout stack, string title, string expected, Action<TestCase> run, Func<TestCase, string?>? check,
		int checkAfterMs = 1500, Events events = Events.Both, bool includeInRunAll = true) =>
		Add(stack, title, expected, tc => { run(tc); return Task.CompletedTask; }, check, checkAfterMs, events, includeInRunAll);

	TestCase Add(Layout stack, string title, string expected, Func<TestCase, Task> run, Func<TestCase, string?>? check,
		int checkAfterMs = 1500, Events events = Events.Both, bool includeInRunAll = true)
	{
		var tc = new TestCase(title, expected, events, check, checkAfterMs);
		tc.StateChanged += UpdateSummary;
		tc.AddButton("Run", async () => await tc.RunAsync(run));
		if (includeInRunAll)
			_cases.Add((tc, run));
		_allCases.Add(tc);
		stack.Add(tc.View);
		return tc;
	}

	internal static ImageSource Fast(byte[] png) => ImageSource.FromStream(() => new MemoryStream(png));

	internal static ImageSource Slow(byte[] png, int delayMs) => new StreamImageSource
	{
		Stream = async ct =>
		{
			await Task.Delay(delayMs, ct);
			return new MemoryStream(png);
		}
	};

	static ImageSource SlowFail(int delayMs) => new StreamImageSource
	{
		Stream = async ct =>
		{
			await Task.Delay(delayMs, ct);
			throw new IOException("Simulated load failure");
		}
	};

	static byte[] Png(byte r, byte g, byte b, int width = 32, int height = 32)
	{
		var raw = new byte[height * (1 + width * 3)];
		for (int y = 0, o = 0; y < height; y++)
		{
			raw[o++] = 0;
			for (int x = 0; x < width; x++)
			{
				raw[o++] = r;
				raw[o++] = g;
				raw[o++] = b;
			}
		}

		using var compressed = new MemoryStream();
		using (var z = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
			z.Write(raw);

		using var png = new MemoryStream();
		png.Write([137, 80, 78, 71, 13, 10, 26, 10]);
		WriteChunk(png, "IHDR", [.. BigEndian(width), .. BigEndian(height), 8, 2, 0, 0, 0]);
		WriteChunk(png, "IDAT", compressed.ToArray());
		WriteChunk(png, "IEND", []);
		return png.ToArray();
	}

	static void WriteChunk(Stream stream, string type, byte[] data)
	{
		var typeBytes = Encoding.ASCII.GetBytes(type);
		uint crc = 0xFFFFFFFF;
		foreach (var value in typeBytes.Concat(data))
		{
			crc ^= value;
			for (int k = 0; k < 8; k++)
				crc = (crc & 1) != 0 ? 0xEDB88320 ^ (crc >> 1) : crc >> 1;
		}

		stream.Write(BigEndian(data.Length));
		stream.Write(typeBytes);
		stream.Write(data);
		stream.Write(BigEndian((int)~crc));
	}

	static byte[] BigEndian(int value) => [(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];
}

enum Events { None, Both, FailedOnly }

enum VerdictState { NotRun, Running, Pass, Fail, Manual }

sealed class TestCase
{
	readonly Label _status = new() { FontSize = 12 };
	readonly Label _verdict = new() { FontSize = 13, FontAttributes = FontAttributes.Bold };
	readonly HorizontalStackLayout _buttons = new() { Spacing = 8 };
	readonly Grid _imageHost = new();
	readonly Stopwatch _clock = new();
	readonly Events _events;
	readonly Func<TestCase, string?>? _check;
	readonly int _checkAfterMs;
	readonly List<Action> _untrack = new();
	int _loaded, _failed, _runId;
	bool _offMainThread, _sawLoading;
	string _lastEvent = "";

	public TestCase(string title, string expected, Events events, Func<TestCase, string?>? check, int checkAfterMs)
	{
		_events = events;
		_check = check;
		_checkAfterMs = checkAfterMs;
		Image = CreateImage();
		View = new Border
		{
			Padding = 10,
			Stroke = Colors.LightGray,
			Content = new VerticalStackLayout
			{
				Spacing = 6,
				Children =
				{
					new Label { Text = title, FontAttributes = FontAttributes.Bold },
					new Label { Text = "Expected: " + expected, FontSize = 12, TextColor = Colors.DarkSlateGray },
					new Grid
					{
						ColumnDefinitions = new ColumnDefinitionCollection(new ColumnDefinition(110), new ColumnDefinition(GridLength.Star)),
						Children = { _imageHost, _status }
					},
					_verdict,
					_buttons,
				}
			}
		};
		Grid.SetColumn(_status, 1);
		SetState(VerdictState.NotRun, "Not run");
		Update();
	}

	public event Action? StateChanged;

	public Image Image { get; private set; }
	public View View { get; }
	public VerdictState State { get; private set; }
	public object? Data { get; set; }

	public void AddButton(string text, Action action)
	{
		var button = new Button { Text = text, Padding = new Thickness(12, 4) };
		button.Clicked += (s, e) => action();
		_buttons.Add(button);
	}

	public async Task RunAsync(Func<TestCase, Task> run)
	{
		var runId = ++_runId;
		// A fresh Image per run keeps counters and placeholders independent between runs.
		Image = CreateImage();
		_loaded = _failed = 0;
		_offMainThread = _sawLoading = false;
		_lastEvent = "";
		Data = null;
		_clock.Restart();
		SetState(VerdictState.Running, _check is null ? "👀 Manual – follow 'Expected'" : $"⏳ Running… auto-check at {_checkAfterMs / 1000.0:0.#}s");
		Update();
		try
		{
			await run(this);
		}
		catch (Exception ex)
		{
			SetState(VerdictState.Fail, $"❌ FAIL: scenario threw {ex.GetType().Name}: {ex.Message}");
			return;
		}

		if (_check is null)
		{
			SetState(VerdictState.Manual, "👀 Manual – follow 'Expected'");
			return;
		}

		var remaining = _checkAfterMs - (int)_clock.ElapsedMilliseconds;
		if (remaining > 0)
			await Task.Delay(remaining);
		if (runId != _runId)
			return;

		Update();
		var failure = _check(this);
		SetState(failure is null ? VerdictState.Pass : VerdictState.Fail,
			failure is null ? "✅ PASS (counters) – also confirm the colors" : $"❌ FAIL: {failure}");
	}

	// Returns null when the observed state matches, otherwise a short reason.
	public string? Expect(int loaded, int failed, bool isLoading = false, bool sawLoading = false)
	{
		var problems = new List<string>();
		if (_loaded != loaded)
			problems.Add($"Loaded={_loaded} (want {loaded})");
		if (_failed != failed)
			problems.Add($"Failed={_failed} (want {failed})");
		if (Image.IsLoading != isLoading)
			problems.Add($"IsLoading={Image.IsLoading} (want {isLoading})");
		if (sawLoading && !_sawLoading)
			problems.Add("IsLoading never became True");
		if (_offMainThread)
			problems.Add("an event was raised off the UI thread");
		return problems.Count == 0 ? null : string.Join(", ", problems);
	}

	public async Task WaitForEventsAsync(int count, int timeoutMs)
	{
		var sw = Stopwatch.StartNew();
		while (_loaded + _failed < count && sw.ElapsedMilliseconds < timeoutMs)
			await Task.Delay(100);
	}

	public void Track(Image image)
	{
		EventHandler loaded = (s, e) => { Record(); _loaded++; _lastEvent = $"Loaded @{Elapsed}"; Update(); };
		EventHandler<ImageLoadFailedEventArgs> failed = (s, e) => { Record(); _failed++; _lastEvent = $"Failed @{Elapsed}: {e.Exception.GetType().Name}: {e.Exception.Message}"; Update(); };
		if (_events == Events.Both)
		{
			image.ImageLoaded += loaded;
			_untrack.Add(() => image.ImageLoaded -= loaded);
		}
		image.ImageLoadFailed += failed;
		_untrack.Add(() => image.ImageLoadFailed -= failed);
	}

	public void Untrack()
	{
		foreach (var action in _untrack)
			action();
		_untrack.Clear();
	}

	// Hosts an Image created elsewhere (e.g. from XAML) and tracks it like the built-in one.
	public void Adopt(Image image, View? container = null)
	{
		Untrack();
		Image = image;
		Observe(image);
		if (_events != Events.None)
			Track(image);
		_imageHost.Clear();
		_imageHost.Add(container ?? image);
	}

	void Record()
	{
		if (!MainThread.IsMainThread)
			_offMainThread = true;
	}

	Image CreateImage()
	{
		Untrack();
		var image = new Image { WidthRequest = 100, HeightRequest = 100, Aspect = Aspect.AspectFit, Background = Color.FromArgb("#F0F0F0") };
		Observe(image);
		if (_events != Events.None)
			Track(image);
		_imageHost.Clear();
		_imageHost.Add(image);
		return image;
	}

	void Observe(Image image) =>
		image.PropertyChanged += (s, e) =>
		{
			if (s != Image || e.PropertyName is not (nameof(Image.IsLoading) or nameof(Image.Source)))
				return;
			if (Image.IsLoading)
				_sawLoading = true;
			Update();
		};

	void SetState(VerdictState state, string text)
	{
		State = state;
		_verdict.Text = text;
		_verdict.TextColor = state switch
		{
			VerdictState.Pass => Colors.DarkGreen,
			VerdictState.Fail => Colors.DarkRed,
			_ => Colors.DimGray,
		};
		StateChanged?.Invoke();
	}

	string Elapsed => $"{_clock.Elapsed.TotalSeconds:0.0}s";

	void Update()
	{
		var events = _events switch
		{
			Events.None => "Events: not subscribed",
			Events.FailedOnly => $"Failed: {_failed} (only ImageLoadFailed subscribed)\n{_lastEvent}",
			_ => $"Loaded: {_loaded}   Failed: {_failed}\n{_lastEvent}",
		};
		var thread = _loaded + _failed == 0 ? "" : $"\nUI thread: {(_offMainThread ? "NO" : "yes")}";
		_status.Text = $"Source: {Describe(Image.Source)}\nIsLoading: {Image.IsLoading}\n{events}{thread}";
	}

	static string Describe(ImageSource? source) => source switch
	{
		null => "(null)",
		FileImageSource f => string.IsNullOrEmpty(f.File) ? "(empty file)" : f.File,
		UriImageSource u => u.Uri?.ToString() ?? "(uri)",
		_ => source.GetType().Name,
	};
}

sealed class RecyclingPage : ContentPage
{
	public RecyclingPage()
	{
		Title = "CollectionView recycling";
		var items = Enumerable.Range(0, 200).Select(i => new RecyclingItem(
			i,
			i % 2 == 0 ? "GREEN" : "BLUE",
			MainPage.Slow(i % 2 == 0 ? MainPage.GreenPng : MainPage.BluePng, 300 + (i % 5) * 300))).ToList();

		Content = new CollectionView
		{
			ItemsSource = items,
			ItemTemplate = new DataTemplate(() =>
			{
				var image = new Image { WidthRequest = 60, HeightRequest = 60, LoadingPlaceholder = MainPage.Fast(MainPage.GrayPng) };
				image.SetBinding(Image.SourceProperty, static (RecyclingItem item) => item.Source);
				var label = new Label { VerticalOptions = LayoutOptions.Center };
				label.SetBinding(Label.TextProperty, static (RecyclingItem item) => item.Text);
				return new HorizontalStackLayout { Padding = 6, Spacing = 12, Children = { image, label } };
			}),
		};
	}
}

sealed record RecyclingItem(int Index, string ColorName, ImageSource Source)
{
	public string Text => $"Row {Index}: expected {ColorName}";
}
