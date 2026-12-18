using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using Microsoft.Maui.Controls.Xaml;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Layouts;
using Microsoft.Maui.Primitives;
using static System.FormattableString;

namespace Maui.Controls.Sample;

public partial class MainPage : ContentPage
{
	const string FlexLayout2Switch = "Microsoft.Maui.RuntimeFeature.IsFlexLayout2Enabled";
	internal static bool _useFlexLayout2 = AppContext.TryGetSwitch(FlexLayout2Switch, out var enabled) && enabled;

	public MainPage()
	{
		Title = "FlexLayout issues";
		IssuePages.Clear();
		var menu = new VerticalStackLayout { Padding = 16, Spacing = 8 };
		var matrix = new Button { Text = "Open FlexLayout test matrix", AutomationId = "OpenFlexMatrix" };
		matrix.Clicked += async (_, _) => await Navigation.PushAsync(FlexMatrixPage());
		menu.Add(matrix);
		AddPageButton(menu, "FLEX2TEST scenarios (logged)", "OpenFlex2Tests", () => new Flex2TestPage());
		menu.Add(new Label { Text = "Compare Legacy FlexLayout and FlexLayout2", FontAttributes = FontAttributes.Bold });
		AddPageButton(menu, "Sections 3-5: Line controls", "OpenFlexLineControls", FlexLineControlsPage);
		AddPageButton(menu, "Sections 1-2: Gap and Flex shorthand", "OpenFlexShorthands", FlexShorthandsPage);
		AddPageButton(menu, "Section 6: Baseline alignment", "OpenFlexBaseline", FlexBaselinePage);

		var selection = new Microsoft.Maui.Controls.Switch { IsToggled = _useFlexLayout2, AutomationId = "UseFlexLayout2" };
		selection.Toggled += (_, args) => SelectFlexEngine(args.Value);
		Appearing += (_, _) => selection.IsToggled = _useFlexLayout2;
		menu.Add(new HorizontalStackLayout { Spacing = 8, Children = { new Label { Text = "Use FlexLayout2 in issue demos" }, selection } });
		AddScenario(menu, "20837 - gaps", GapPage);
		AddScenario(menu, "23956 - centered child height", CenteredChildPage);
		AddScenario(menu, "22371 - growing wrapping text (Windows)", GrowingTextPage);
		AddScenario(menu, "20064 - image buttons in a grid", ImageButtonsPage);
		AddScenario(menu, "13133 - resize and add children (Windows)", ResizePage);
		AddScenario(menu, "8240 - Core IView defaults", CoreViewPage);
		AddScenario(menu, "6798 - repeated measurement", MeasurementPage);
		AddScenario(menu, "6796 - unconstrained wrapping", UnconstrainedPage);
		AddScenario(menu, "5697 - centered wrapped content", CenteredContentPage);
		Content = new ScrollView { Content = menu };
	}

	void AddScenario(VerticalStackLayout menu, string title, Func<Page> createPage)
	{
		string id = $"Issue{title.Split(' ')[0]}";
		IssuePages.Add((id, createPage));
		AddPageButton(menu, title, id, () => InstrumentIssuePage(id, createPage()));
	}

	internal static readonly List<(string Id, Func<Page> Create)> IssuePages = new();

	internal static Page InstrumentIssuePage(string id, Page page)
	{
		page.ToolbarItems.Add(new ToolbarItem("Log frames", null, () => Flex2Log.Page(id, page, "manual")) { AutomationId = $"{id}LogFrames" });
		return page;
	}

	void AddPageButton(VerticalStackLayout menu, string title, string automationId, Func<Page> createPage)
	{
		var button = new Button { Text = title, AutomationId = automationId };
		button.Clicked += async (_, _) => await Navigation.PushAsync(createPage());
		menu.Add(button);
	}

	static void SelectFlexEngine(bool enabled)
	{
		_useFlexLayout2 = enabled;
		AppContext.SetSwitch(FlexLayout2Switch, enabled);
	}

	static FlexLayout CreateFlexLayout() => new FlexLayout();

	enum MatrixScenario { Baseline, Grow, Shrink, Basis, Order, Collapsed, Nested, Gaps, MaximumClamp, MinimumClamp }

	static Page FlexMatrixPage()
	{
		var direction = MatrixPicker("Direction", "MatrixDirection", Enum.GetValues<FlexDirection>(), FlexDirection.Row);
		var wrap = MatrixPicker("Wrap", "MatrixWrap", new[] { FlexWrap.NoWrap, FlexWrap.Wrap }, FlexWrap.NoWrap);
		var justify = MatrixPicker("JustifyContent", "MatrixJustify", Enum.GetValues<FlexJustify>(), FlexJustify.Start);
		var align = MatrixPicker("AlignItems", "MatrixAlign", new[]
		{
			FlexAlignItems.Start, FlexAlignItems.Center, FlexAlignItems.End, FlexAlignItems.Stretch
		}, FlexAlignItems.Start);
		var alignSelf = MatrixPicker("AlignSelf (B)", "MatrixAlignSelf", new[]
		{
			FlexAlignSelf.Auto, FlexAlignSelf.Start, FlexAlignSelf.Center, FlexAlignSelf.End, FlexAlignSelf.Stretch
		}, FlexAlignSelf.Auto);
		var scenario = MatrixPicker("Scenario", "MatrixScenario", Enum.GetValues<MatrixScenario>(), MatrixScenario.Baseline);
		var next = new Button { Text = "Next scenario", AutomationId = "NextFlexScenario" };
		next.Clicked += (_, _) => scenario.SelectedIndex = (scenario.SelectedIndex + 1) % scenario.ItemsSource.Count;
		var selection = new Microsoft.Maui.Controls.Switch { IsToggled = _useFlexLayout2, AutomationId = "MatrixUseFlexLayout2" };
		var previews = new VerticalStackLayout { Spacing = 4 };
		var stack = new VerticalStackLayout
		{
			Padding = 12,
			Spacing = 4,
			Children =
			{
				new HorizontalStackLayout { Children = { new Label { Text = "Use FlexLayout2 engine" }, selection } },
				new Label { Text = "The app-wide switch selects the engine for new layouts. Toggling recreates this preview." },
				next
			}
		};

		void Refresh()
		{
			var selectedDirection = (FlexDirection)direction.SelectedItem;
			var selectedWrap = (FlexWrap)wrap.SelectedItem;
			var selectedJustify = (FlexJustify)justify.SelectedItem;
			var selectedAlign = (FlexAlignItems)align.SelectedItem;
			var selectedSelf = (FlexAlignSelf)alignSelf.SelectedItem;
			var selectedScenario = (MatrixScenario)scenario.SelectedItem;
			string engine = _useFlexLayout2 ? "Opt-in engine" : "Legacy engine";
			Console.WriteLine($"SANDBOX: Flex matrix {selectedScenario}; {selectedDirection}/{selectedWrap}; {selectedJustify}/{selectedAlign}/{selectedSelf}; {engine}");
			previews.Clear();
			var preview = CreateMatrixPreview(selectedScenario, selectedDirection, selectedWrap, selectedJustify, selectedAlign, selectedSelf);
			preview.SizeChanged += (_, _) =>
			{
				if (preview.Width > 0 && preview.Height > 0)
				{
					var flex = (IFlexLayout)preview;
					var first = flex.GetFlexFrame(preview[0]);
					var second = flex.GetFlexFrame(preview[1]);
					Console.WriteLine($"SANDBOX: {engine} {selectedScenario} laid out {preview.Width}x{preview.Height}; gapX={second.X - first.Right}; first={first}; second={second}");
				}
			};
			previews.Add(new Label { Text = $"FlexLayout: {engine}", FontAttributes = FontAttributes.Bold });
			previews.Add(preview);
		}

		selection.Toggled += (_, args) =>
		{
			SelectFlexEngine(args.Value);
			Refresh();
		};
		foreach (var picker in new[] { scenario, direction, wrap, justify, align, alignSelf })
		{
			var row = new Grid { ColumnDefinitions = { new(130), new(GridLength.Star) } };
			row.Add(new Label { Text = picker.Title, VerticalOptions = LayoutOptions.Center });
			row.Add(picker, 1);
			stack.Add(row);
			picker.SelectedIndexChanged += (_, _) => Refresh();
		}
		stack.Add(previews);
		Refresh();
		return new ContentPage { Title = "FlexLayout test matrix", Content = new ScrollView { Content = stack } };
	}

	static Picker MatrixPicker<T>(string title, string id, T[] values, T selected) where T : struct, Enum =>
		new() { Title = title, AutomationId = id, ItemsSource = values, SelectedItem = selected };

	static FlexLayout CreateMatrixPreview(MatrixScenario scenario, FlexDirection direction,
		FlexWrap wrap, FlexJustify justify, FlexAlignItems align, FlexAlignSelf alignSelf)
	{
		var layout = new FlexLayout();
		layout.Direction = direction;
		layout.Wrap = wrap;
		layout.JustifyContent = justify;
		layout.AlignItems = align;
		layout.AlignContent = FlexAlignContent.Start;
		layout.HorizontalOptions = LayoutOptions.Start;
		layout.WidthRequest = 260;
		layout.HeightRequest = 140;
		layout.Padding = 4;
		layout.BackgroundColor = Colors.LightGray;
		if (scenario == MatrixScenario.Gaps && _useFlexLayout2)
			(layout.RowGap, layout.ColumnGap) = (8, 12);

		bool vertical = direction is FlexDirection.Column or FlexDirection.ColumnReverse;
		var colors = new[] { Colors.CornflowerBlue, Colors.Orange, Colors.MediumSeaGreen, Colors.Plum };
		for (int i = 0; i < colors.Length; i++)
		{
			View child = new Label
			{
				Text = ((char)('A' + i)).ToString(),
				FontSize = 14 + i * 2,
				TextColor = Colors.Black,
				BackgroundColor = colors[i],
				HorizontalTextAlignment = TextAlignment.Center,
				VerticalTextAlignment = TextAlignment.Center
			};
			if (scenario == MatrixScenario.Nested && i == 2)
			{
				child = new FlexLayout
				{
					BackgroundColor = colors[i],
					Children = { new Label { Text = "C1" }, new Label { Text = "C2" } }
				};
			}

			int basis = scenario switch
			{
				MatrixScenario.Grow or MatrixScenario.MaximumClamp => vertical ? 20 : 38,
				MatrixScenario.Shrink or MatrixScenario.MinimumClamp => vertical ? 44 : 82,
				_ => vertical ? 28 + i * 7 : 44 + i * 12
			};
			if (scenario is MatrixScenario.Grow or MatrixScenario.Shrink or MatrixScenario.MaximumClamp or MatrixScenario.MinimumClamp)
				FlexLayout.SetBasis(child, new FlexBasis(basis));
			else if (vertical)
				child.HeightRequest = basis;
			else
				child.WidthRequest = basis;

			if (i == 1)
				FlexLayout.SetAlignSelf(child, alignSelf);
			switch (scenario)
			{
				case MatrixScenario.Grow:
					FlexLayout.SetGrow(child, i + 1);
					break;
				case MatrixScenario.Shrink:
					FlexLayout.SetShrink(child, i);
					break;
				case MatrixScenario.Basis:
					FlexLayout.SetBasis(child, i == 0 ? new FlexBasis(0.35f, isRelative: true) : new FlexBasis(basis));
					break;
				case MatrixScenario.Order:
					FlexLayout.SetOrder(child, i == 2 ? -1 : i == 0 ? 1 : 0);
					break;
				case MatrixScenario.Collapsed:
					child.IsVisible = i != 1;
					break;
				case MatrixScenario.MaximumClamp:
					FlexLayout.SetGrow(child, 1);
					if (vertical && i < 2)
						child.MaximumHeightRequest = 22 + 7 * i;
					else if (!vertical && i < 2)
						child.MaximumWidthRequest = 42 + 14 * i;
					break;
				case MatrixScenario.MinimumClamp:
					if (vertical && i < 2)
						child.MinimumHeightRequest = 34 + 5 * i;
					else if (!vertical && i < 2)
						child.MinimumWidthRequest = 68 + 7 * i;
					break;
			}
			layout.Add(child);
		}
		return layout;
	}

	static Page GapPage()
	{
		var layout = CreateFlexLayout();
		if (_useFlexLayout2)
		{
			layout.ColumnGap = 3;
			layout.RowGap = 8;
		}
		layout.Wrap = FlexWrap.Wrap;
		layout.WidthRequest = 24;
		layout.AlignContent = FlexAlignContent.Start;
		layout.HorizontalOptions = LayoutOptions.Center;
		layout.VerticalOptions = LayoutOptions.Center;
		for (int i = 0; i < 6; i++)
			layout.Add(new BoxView { WidthRequest = 6, HeightRequest = 6, CornerRadius = 3, Color = Colors.DarkSlateGray });
		return new ContentPage { Title = "20837: 3 columns, 2 rows", Content = layout };
	}

	static Page CenteredChildPage()
	{
		static FlexLayout Row(FlexAlignItems alignment, Color color)
		{
			var layout = CreateFlexLayout();
			layout.AlignItems = alignment;
			layout.JustifyContent = FlexJustify.SpaceEvenly;
			layout.Opacity = .5;
			layout.Add(new Button { Text = $"FlexLayout AlignItems {alignment} Button", BackgroundColor = color });
			layout.Add(new Label { Text = $"FlexLayout AlignItems {alignment} Label", BackgroundColor = color, Padding = 12 });
			return layout;
		}

		var stack = new StackLayout();
		stack.Add(Row(FlexAlignItems.Center, Colors.Red));
		stack.Add(new HorizontalStackLayout { BackgroundColor = Colors.Gray, Padding = 10, Children = { new Label { Text = "HorizontalStackLayout" } } });
		stack.Add(Row(FlexAlignItems.Start, Colors.Gray));
		stack.Add(new Grid { BackgroundColor = Colors.Gray, Padding = 10, Children = { new Label { Text = "Grid" } } });
		stack.Add(Row(FlexAlignItems.Stretch, Colors.Gray));
		stack.Add(Row(FlexAlignItems.Center, Colors.Red));
		stack.Add(new Grid { BackgroundColor = Colors.Gray, Padding = 10, Children = { new Label { Text = "Grid" } } });
		stack.Add(Row(FlexAlignItems.Center, Colors.Red));
		return new ContentPage { Title = "23956", Content = new ScrollView { Content = stack } };
	}

	static Page GrowingTextPage()
	{
		var layout = CreateFlexLayout();
		layout.Wrap = FlexWrap.Wrap;
		var first = new VerticalStackLayout { Spacing = 8, Children =
		{
			new Label { Text = "This is a long looong looooong Text, please don't cut me off", LineBreakMode = LineBreakMode.CharacterWrap },
			new Label { Text = "Short Text" }
		} };
		var second = new VerticalStackLayout { Spacing = 8, Children = { new Label { Text = "Short Text" }, new Label { Text = "Short Text" } } };
		var grid = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
		grid.Add(new Label { Text = "Look at my right neighbor" });
		grid.Add(new Button { Text = "I am the neighbor" }, 1);
		var third = new VerticalStackLayout { Spacing = 8, Children = { new Label { Text = "Short Text" }, grid } };
		var fourth = new VerticalStackLayout { Spacing = 8, Children = { new Label { Text = "Short Text" }, new Label { Text = "Short Text" } } };
		var fifth = new VerticalStackLayout { Spacing = 8, Children = { new Label { Text = "Short Text" }, new Button { Text = "This is a long looong looooong looooooong loooooooooong loooooooooooong Text" } } };
		foreach (var child in new[] { first, second, third, fourth, fifth })
		{
			FlexLayout.SetGrow(child, 1);
			layout.Add(child);
		}
		return new ContentPage { Title = "22371: resize the window", Content = layout };
	}

	static Page ImageButtonsPage()
	{
		var grid = new Grid
		{
			ColumnDefinitions = { new(), new(), new(), new() },
			RowDefinitions = { new(new GridLength(.8, GridUnitType.Star)), new(new GridLength(.2, GridUnitType.Star)) }
		};
		var layout = CreateFlexLayout();
		layout.HorizontalOptions = LayoutOptions.Start;
		layout.VerticalOptions = LayoutOptions.Start;
		for (int i = 0; i < 6; i++)
			layout.Add(new ImageButton { Source = "dotnet_bot.png" });
		grid.Add(layout, 0, 1);
		Grid.SetColumnSpan(layout, 4);
		return new ContentPage { Title = "20064: six image buttons", Content = grid };
	}

	static Page ResizePage()
	{
		var layout = CreateFlexLayout();
		layout.Direction = FlexDirection.Column;
		layout.JustifyContent = FlexJustify.SpaceEvenly;
		layout.Wrap = FlexWrap.Wrap;
		layout.Add(ResizeItem());
		layout.SizeChanged += (_, _) =>
		{
			if (layout.Width <= 550 || layout.Count > 90)
				return;
			for (int i = 0; i < 30; i++)
				layout.Add(ResizeItem());
		};
		return new ContentPage { Title = "13133: resize wider than 550", Content = layout };
	}

	static View ResizeItem()
	{
		var details = new Grid { RowDefinitions = { new(GridLength.Star), new(GridLength.Star) } };
		details.Add(new Label { Text = "Book Name" });
		details.Add(new Label { Text = "Book Description" }, 0, 1);
		var grid = new Grid { ColumnDefinitions = { new(50), new(GridLength.Star) } };
		grid.Add(new Image { Source = "dotnet_bot.png" });
		grid.Add(details, 1);
		return new StackLayout { WidthRequest = 320, Children = { grid } };
	}

	static Page CoreViewPage()
	{
		var root = new Grid();
		var layout = CreateFlexLayout();
		root.Add(layout);
		var child = new CoreOnlyView();
		layout.Add(child);
		return new OffscreenFlexPage(layout, () => $"shrink={layout.GetShrink(child)}")
		{
			Title = "8240",
			Content = new Label { Text = $"Core IView default Shrink: {layout.GetShrink(child)}; expected: 1.", Padding = 20 }
		};
	}

	static Page MeasurementPage()
	{
		var result = new Label { Text = "Run a repeated-measurement smoke test; compare using a benchmark, not this UI timer." };
		var button = new Button { Text = "Measure 100 children 100 times" };
		var layout = CreateFlexLayout();
		layout.Wrap = FlexWrap.Wrap;
		layout.WidthRequest = 300;
		layout.HorizontalOptions = LayoutOptions.Start;
		for (int i = 0; i < 100; i++)
			layout.Add(new BoxView { WidthRequest = 20, HeightRequest = 20, Color = i % 2 == 0 ? Colors.CornflowerBlue : Colors.Orange });

		button.Clicked += (_, _) =>
		{
			var measure = (IFlexLayout)layout;
			var first = measure.CrossPlatformMeasure(300, double.PositiveInfinity);
			var last = first;
			bool stable = true;
			var stopwatch = Stopwatch.StartNew();
			for (int i = 0; i < 100; i++)
			{
				last = measure.CrossPlatformMeasure(300, double.PositiveInfinity);
				stable &= first == last;
			}
			stopwatch.Stop();
			result.Text = $"100 measurements: {stopwatch.Elapsed.TotalMilliseconds:F1} ms";
			Flex2Log.Write(Invariant($"Issue6798 measured engine={Flex2Log.Engine} children={layout.Count} repetitions=100 first={first.Width}x{first.Height} last={last.Width}x{last.Height} stable={stable}"));
		};
		return new ContentPage { Title = "6798", Content = new VerticalStackLayout { Padding = 20, Children = { button, result, layout } } };
	}

	static Page UnconstrainedPage()
	{
		var layout = CreateFlexLayout();
		layout.Wrap = FlexWrap.Wrap;
		layout.AlignContent = FlexAlignContent.Start;
		layout.AlignItems = FlexAlignItems.Start;
		layout.Add(new BoxView { WidthRequest = 50, HeightRequest = 20, Color = Colors.Red });
		layout.Add(new BoxView { WidthRequest = 50, HeightRequest = 20, Color = Colors.Blue });
		return new ContentPage
		{
			Title = "6796: two boxes should be in one row",
			Content = new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = layout }
		};
	}

	static Page CenteredContentPage()
	{
		var layout = CreateFlexLayout();
		layout.Direction = FlexDirection.Row;
		layout.Wrap = FlexWrap.Wrap;
		layout.AlignContent = FlexAlignContent.Center;
		layout.Add(new Label { Text = "Welcome to", BackgroundColor = Colors.DarkBlue });
		layout.Add(new Image { Source = "dotnet_bot.png" });
		layout.Add(new Label { Text = ".NET MAUI", BackgroundColor = Colors.DarkOliveGreen });
		return new ContentPage { Title = "5697", Content = layout };
	}

	internal sealed class CoreOnlyView : IView
	{
		IElementHandler? IElement.Handler { get => Handler; set => Handler = (IViewHandler?)value; }
		public IViewHandler? Handler { get; set; }
		public IElement? Parent => null;
		public string AutomationId => string.Empty;
		public FlowDirection FlowDirection => FlowDirection.LeftToRight;
		public Microsoft.Maui.Primitives.LayoutAlignment HorizontalLayoutAlignment => Microsoft.Maui.Primitives.LayoutAlignment.Fill;
		public Microsoft.Maui.Primitives.LayoutAlignment VerticalLayoutAlignment => Microsoft.Maui.Primitives.LayoutAlignment.Fill;
		public Semantics? Semantics => null;
		public IShape? Clip => null;
		public IShadow? Shadow => null;
		public bool IsEnabled => true;
		public bool IsFocused { get; set; }
		public Visibility Visibility => Visibility.Visible;
		public double Opacity => 1;
		public Paint? Background => null;
		public Rect Frame { get; set; }
		public double Width => double.NaN;
		public double Height => double.NaN;
		public double MinimumWidth => 0;
		public double MinimumHeight => 0;
		public double MaximumWidth => double.PositiveInfinity;
		public double MaximumHeight => double.PositiveInfinity;
		public Thickness Margin => default;
		public Size DesiredSize => new(50, 20);
		public int ZIndex => 0;
		public bool InputTransparent => false;
		public double TranslationX => 0;
		public double TranslationY => 0;
		public double Scale => 1;
		public double ScaleX => 1;
		public double ScaleY => 1;
		public double Rotation => 0;
		public double RotationX => 0;
		public double RotationY => 0;
		public double AnchorX => .5;
		public double AnchorY => .5;
		public Size Arrange(Rect bounds) { Frame = bounds; return bounds.Size; }
		public Size Measure(double widthConstraint, double heightConstraint) => DesiredSize;
		public void InvalidateMeasure() { }
		public void InvalidateArrange() { }
		public bool Focus() => false;
		public void Unfocus() { }
	}
}
sealed class OffscreenFlexPage(FlexLayout layout, Func<string>? describe = null) : ContentPage
{
	public FlexLayout TestLayout { get; } = layout;
	public string? Describe() => describe?.Invoke();
}

sealed record Flex2Scenario(string Id, string Expected, Func<Flex2Case> Create);

sealed record Flex2Case(View Root, FlexLayout[] Layouts, (string Name, Action Apply)[] Steps, Func<string>? Extra = null);

sealed class Flex2Source : INotifyPropertyChanged
{
	double _gap = 10;
	public double Gap { get => _gap; set { _gap = value; PropertyChanged?.Invoke(this, new(nameof(Gap))); } }
	public int Count { get; set; } = 2;
	public FlexJustify? Justify { get; set; } = FlexJustify.End;
	public bool Break { get; set; } = true;
	public Flex Flex { get; set; } = new(1, 1, FlexBasis.Auto);
	public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>Writes FLEX2TEST lines (one per child) so logcat never truncates them.</summary>
static class Flex2Log
{
	// Reports the selection and the live AppContext switch so a stale native build is visible in every line.
	public static string Engine => Invariant($"{(MainPage._useFlexLayout2 ? "FlexLayout2" : "Legacy")} switch={(AppContext.TryGetSwitch("Microsoft.Maui.RuntimeFeature.IsFlexLayout2Enabled", out bool on) ? on.ToString() : "unset")}");

	public static void Write(string line) => Console.WriteLine($"FLEX2TEST {line}");

	public static void Frames(string id, FlexLayout layout, string phase, string? extra = null)
	{
		var desired = ((IView)layout).DesiredSize;
		Write(Invariant($"{id} {phase} engine={Engine} rtl={layout.FlowDirection == FlowDirection.RightToLeft} layout={layout.AutomationId} container={layout.Width:0.###}x{layout.Height:0.###} desired={desired.Width:0.###}x{desired.Height:0.###} padding={layout.Padding.Left:0.##},{layout.Padding.Top:0.##},{layout.Padding.Right:0.##},{layout.Padding.Bottom:0.##} children={layout.Count} {extra}"));
		for (int i = 0; i < layout.Count; i++)
		{
			var child = layout[i];
			var f = child.Frame;
			string name = string.IsNullOrEmpty(child.AutomationId) ? i.ToString(CultureInfo.InvariantCulture) : child.AutomationId;
			Write(Invariant($"{id} {phase} child={name} x={f.X:0.###} y={f.Y:0.###} w={f.Width:0.###} h={f.Height:0.###} visibility={child.Visibility}{Baseline(child, f)}"));
		}
	}

	public static void Page(string id, Page page, string phase)
	{
		if (page is OffscreenFlexPage offscreen)
		{
			Write($"{id} {phase} engine={Engine} page=\"{page.Title}\" flexLayouts=1 offscreen=true children={offscreen.TestLayout.Count} {offscreen.Describe()}");
			return;
		}

		var layouts = page.GetVisualTreeDescendants().OfType<FlexLayout>().ToList();
		Write($"{id} {phase} engine={Engine} page=\"{page.Title}\" flexLayouts={layouts.Count}");
		for (int i = 0; i < layouts.Count; i++)
			Frames($"{id}/{i}", layouts[i], phase);
	}

	static string Baseline(IView child, Rect frame)
	{
#if ANDROID
		if (child.Handler?.PlatformView is Android.Widget.TextView textView && textView.Baseline >= 0)
			return Invariant($" baselineY={frame.Y + textView.Baseline / DeviceDisplay.MainDisplayInfo.Density:0.###}");
#endif
		return string.Empty;
	}

	public static string Run(Func<string?> action)
	{
		try
		{
			return $"result=no-exception {action()}";
		}
		catch (Exception ex)
		{
			return $"result={ex.GetType().Name} message=\"{ex.Message.ReplaceLineEndings(" ")}\"";
		}
	}
}

/// <summary>Logged scenarios for the base engine, gaps and Sections 1-6. Opt-in scenarios are not constructed in a legacy build.</summary>
sealed class Flex2TestPage : ContentPage
{
	const int SettleDelay = 500;
	const int ScreenshotDelay = 1500;
	readonly List<Flex2Scenario> _scenarios;
	readonly Label _title = new() { FontAttributes = FontAttributes.Bold, AutomationId = "Flex2ScenarioTitle" };
	readonly Label _expected = new() { FontSize = 12, AutomationId = "Flex2ScenarioExpected" };
	readonly Grid _host = new() { AutomationId = "Flex2ScenarioHost" };
	Flex2Case? _case;
	int _index, _step;

	public Flex2TestPage()
	{
		Title = $"FLEX2TEST ({Flex2Log.Engine})";
		_scenarios = Flex2Scenarios.LegacySafe().ToList();
		if (MainPage._useFlexLayout2)
			_scenarios.AddRange(Flex2Scenarios.OptIn());

		var buttons = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star), new(GridLength.Star) }, RowDefinitions = { new(GridLength.Auto), new(GridLength.Auto) }, ColumnSpacing = 4, RowSpacing = 4 };
		AddButton(buttons, "Prev", "Flex2Prev", 0, 0, () => Show(_index - 1));
		AddButton(buttons, "Next", "Flex2Next", 1, 0, () => Show(_index + 1));
		AddButton(buttons, "Apply step", "Flex2Apply", 2, 0, ApplyStep);
		AddButton(buttons, "Log frames", "Flex2LogFrames", 0, 1, () => Log("manual"));
		AddButton(buttons, "Run all", "Flex2RunAll", 1, 1, async () => await RunAll());
		AddButton(buttons, "Run probes", "Flex2RunProbes", 2, 1, Flex2Probes.RunAll);
		if (!MainPage._useFlexLayout2)
		{
			buttons.RowDefinitions.Add(new(GridLength.Auto));
			AddButton(buttons, "Invalid values", "Flex2InvalidValues", 0, 2, Flex2Probes.RunInvalidValues);
		}

		var root = new Grid { RowDefinitions = { new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star) }, Padding = 8, RowSpacing = 4 };
		root.Add(buttons, 0, 0);
		root.Add(_title, 0, 1);
		root.Add(_expected, 0, 2);
		root.Add(_host, 0, 3);
		Content = root;
		Show(0);
	}

	static void AddButton(Grid grid, string text, string id, int column, int row, Action action)
	{
		var button = new Button { Text = text, AutomationId = id, Padding = 2, FontSize = 12 };
		button.Clicked += (_, _) => action();
		grid.Add(button, column, row);
	}

	void Show(int index)
	{
		_index = (index + _scenarios.Count) % _scenarios.Count;
		_step = 0;
		var scenario = _scenarios[_index];
		_title.Text = $"{_index + 1}/{_scenarios.Count} {scenario.Id} [{Flex2Log.Engine}]";
		_expected.Text = $"Expected: {scenario.Expected}";
		_host.Clear();
		string result = Flex2Log.Run(() =>
		{
			_case = scenario.Create();
			_host.Add(_case.Root);
			return null;
		});
		Flex2Log.Write($"{scenario.Id} SHOWN {result} steps={_case?.Steps.Length ?? 0}");
	}

	void ApplyStep()
	{
		if (_case is null || _step >= _case.Steps.Length)
			return;
		var (name, apply) = _case.Steps[_step++];
		Flex2Log.Write($"{_scenarios[_index].Id} APPLY step={_step}:{name} {Flex2Log.Run(() => { apply(); return null; })}");
	}

	void Log(string phase)
	{
		if (_case is null)
			return;
		string extra = _case.Extra is null ? string.Empty : Flex2Log.Run(_case.Extra);
		foreach (var layout in _case.Layouts)
			Flex2Log.Frames(_scenarios[_index].Id, layout, phase, extra);
	}

	async Task RunAll()
	{
		Flex2Log.Write($"RUNALL START engine={Flex2Log.Engine} scenarios={_scenarios.Count}");
		for (int i = 0; i < _scenarios.Count; i++)
		{
			Show(i);
			await Task.Delay(SettleDelay);
			Log("initial");
			Flex2Log.Write($"{_scenarios[i].Id} READY phase=initial");
			await Task.Delay(ScreenshotDelay);
			while (_case is not null && _step < _case.Steps.Length)
			{
				ApplyStep();
				await Task.Delay(SettleDelay);
				Log($"step{_step}");
				Flex2Log.Write($"{_scenarios[i].Id} READY phase=step{_step}");
				await Task.Delay(ScreenshotDelay);
			}
		}
		Flex2Probes.RunAll();
		foreach (var (id, create) in MainPage.IssuePages)
		{
			var page = MainPage.InstrumentIssuePage(id, create());
			await Navigation.PushAsync(page);
			await Task.Delay(SettleDelay * 3);
			Flex2Log.Page(id, page, "initial");
			Flex2Log.Write($"{id} READY phase=initial");
			await Task.Delay(ScreenshotDelay);
			await Navigation.PopAsync();
		}
		Flex2Log.Write($"RUNALL DONE engine={Flex2Log.Engine}");
	}
}

static class Flex2Scenarios
{
	static readonly Color[] Palette = { Colors.CornflowerBlue, Colors.Orange, Colors.MediumSeaGreen, Colors.Plum, Colors.Gold, Colors.Salmon, Colors.Teal };

	static Color ColorFor(string name) => Palette[(name[0] - 'A' + Palette.Length * 4) % Palette.Length];

	static FlexLayout NewLayout(double width = 120, FlexWrap wrap = FlexWrap.NoWrap, FlexDirection direction = FlexDirection.Row, double height = -1) => new()
	{
		AutomationId = "Flex",
		WidthRequest = width,
		HeightRequest = height,
		Direction = direction,
		Wrap = wrap,
		AlignItems = FlexAlignItems.Start,
		AlignContent = FlexAlignContent.Start,
		HorizontalOptions = LayoutOptions.Start,
		VerticalOptions = LayoutOptions.Start,
		BackgroundColor = Colors.LightGray
	};

	static BoxView Box(string name, double width = 30, double height = 20) =>
		new() { AutomationId = name, WidthRequest = width, HeightRequest = height, Color = ColorFor(name) };

	static Label Text(string name, double fontSize, string? text = null) =>
		new() { AutomationId = name, Text = text ?? $"Ag{name}", FontSize = fontSize, TextColor = Colors.Black, BackgroundColor = ColorFor(name) };

	static FlexLayout Boxes(FlexLayout layout, int count, double width = 30, double height = 20)
	{
		for (int i = 0; i < count; i++)
			layout.Add(Box(((char)('A' + i)).ToString(), width, height));
		return layout;
	}

	static View Child(FlexLayout layout, int index) => (View)layout[index];

	// FlexPosition.Absolute applies only to a nested FlexLayout child, so swap the box for one of the same size.
	static void Absolute(FlexLayout layout, int index)
	{
		var old = Child(layout, index);
		layout[index] = new FlexLayout { Position = FlexPosition.Absolute, AutomationId = old.AutomationId, WidthRequest = old.WidthRequest, HeightRequest = old.HeightRequest, BackgroundColor = Colors.Black };
	}

	static Flex2Case Case(FlexLayout layout, params (string, Action)[] steps) => new(layout, [layout], steps);

	static Flex2Case Hosted(View root, FlexLayout layout, params (string, Action)[] steps) => new(root, [layout], steps);

	static Flex ParseFlex(string value) => (Flex)new FlexTypeConverter().ConvertFromInvariantString(value)!;

	static FlexLayout Gapped(FlexLayout layout, double rowGap, double columnGap)
	{
		layout.RowGap = rowGap;
		layout.ColumnGap = columnGap;
		return layout;
	}

	static string Gaps(FlexLayout layout) => Invariant($"RowGap={layout.RowGap} ColumnGap={layout.ColumnGap} Gap={layout.Gap} MaxItemsPerLine={layout.MaxItemsPerLine} JustifyLastLine={layout.JustifyLastLine?.ToString() ?? "null"}");

	static Flex2Case OffScreen(FlexLayout layout, double width) => new(
		new Label { Text = "Non-bindable IView children are measured and arranged off-screen; see FLEX2TEST frames." },
		[layout],
		[],
		() =>
		{
			var size = ((IFlexLayout)layout).CrossPlatformMeasure(width, double.PositiveInfinity);
			((IFlexLayout)layout).CrossPlatformArrange(new Rect(0, 0, width, size.Height));
			return Invariant($"offscreenMeasured={size.Width:0.###}x{size.Height:0.###}");
		});

	/// <summary>Scenarios that use only legacy APIs, so both builds construct them. Gaps are added only in an opt-in build.</summary>
	public static IEnumerable<Flex2Scenario> LegacySafe()
	{
		bool optIn = MainPage._useFlexLayout2;

		yield return new("A1-max", "opt-in widths A=42 B=56 C=77 D=77 (inner 252, basis 38, grow 1, max 42/56); legacy: record", () =>
		{
			var layout = CreateMatrix(MainPageMatrix.MaximumClamp);
			return Case(layout);
		});
		yield return new("A1-min", "opt-in widths A=68 B=75 C=54.5 D=54.5 (basis 82, min 68/75); legacy: record", () => Case(CreateMatrix(MainPageMatrix.MinimumClamp)));
		yield return new("A2-weighted-shrink", "width 90, bases 40/80, shrink 1: opt-in A=30 B=60 (shrink weighted by basis)", () =>
		{
			var layout = NewLayout(90);
			layout.Add(Box("A", -1));
			layout.Add(Box("B", -1));
			FlexLayout.SetBasis(Child(layout, 0), 40);
			FlexLayout.SetBasis(Child(layout, 1), 80);
			return Case(layout);
		});
		yield return new("A3-hstack-unbounded", "FlexLayout (Wrap) in HorizontalStackLayout: one row, A0 B50 C100, container 150x20", () =>
		{
			var layout = Boxes(NewLayout(-1, FlexWrap.Wrap), 3, 50);
			return Hosted(new HorizontalStackLayout { Children = { layout } }, layout);
		});
		yield return new("A3-vstack-column", "Column/Wrap in VerticalStackLayout (unbounded height): one column, y 0/50/100, container height 150", () =>
		{
			var layout = Boxes(NewLayout(200, FlexWrap.Wrap, FlexDirection.Column), 3, 30, 50);
			return Hosted(new VerticalStackLayout { Children = { layout } }, layout);
		});
		yield return new("A3-zero-width", "Grid column width 0: opt-in container width 0, one item per line (y 0/20/40), no NaN or negative values", () =>
		{
			var layout = Boxes(NewLayout(-1, FlexWrap.Wrap), 3);
			layout.HorizontalOptions = LayoutOptions.Fill;
			var grid = new Grid { ColumnDefinitions = { new(0), new(GridLength.Star) } };
			grid.Add(layout);
			return Hosted(grid, layout);
		});
		yield return new("A4-remeasure", "width 200: label basis 0 grow 1 gets w=100 and h=expectedLabelH (label measured at w=100); box at x=100", () =>
		{
			var layout = NewLayout(200);
			var label = Text("A", 14, "A long wrapping label that needs several lines when it is only one hundred units wide");
			FlexLayout.SetBasis(label, 0);
			FlexLayout.SetGrow(label, 1);
			layout.Add(label);
			layout.Add(Box("B", 100));
			return new(layout, [layout], [], () =>
			{
				var frame = ((IView)label).Frame;
				return Invariant($"expectedLabelH={label.Measure(frame.Width, double.PositiveInfinity).Height:0.###}");
			});
		});
		yield return new("H0-baseline-enum", "AlignItems=Baseline with 12/24/36 labels: legacy maps to Start (all y=0); opt-in aligns baselineY", () =>
		{
			var layout = NewLayout(300);
			layout.AlignItems = FlexAlignItems.Baseline;
			layout.Add(Text("A", 12));
			layout.Add(Text("B", 24));
			layout.Add(Text("C", 36));
			return Case(layout);
		});
		yield return new("T5-padding-margin-gap", optIn
			? "padding 10, margins 5, ColumnGap 10: A x=15, B x=65, container 200x50"
			: "padding 10, margins 5 (legacy, no gap): A x=15, B x=55, container 200x50", () =>
		{
			var layout = NewLayout(200);
			layout.Padding = 10;
			if (optIn)
				layout.ColumnGap = 10;
			layout.Add(new BoxView { AutomationId = "A", WidthRequest = 30, HeightRequest = 20, Margin = 5, Color = Colors.CornflowerBlue });
			layout.Add(new BoxView { AutomationId = "B", WidthRequest = 30, HeightRequest = 20, Margin = 5, Color = Colors.Orange });
			return Case(layout);
		});
		yield return new("Z1-empty", "empty layout (Gap 10 when opt-in): desired 0x0, no NaN", () =>
		{
			var layout = NewLayout(-1, FlexWrap.Wrap);
			if (optIn)
				layout.Gap = 10;
			return Case(layout);
		});
		yield return new("Z2-single", "single child (Gap 10 when opt-in): A x=0 y=0, desired 30x20 (no edge gap)", () =>
		{
			var layout = Boxes(NewLayout(-1, FlexWrap.Wrap), 1);
			if (optIn)
				layout.Gap = 10;
			return Case(layout);
		});
		yield return new("Z3-all-collapsed", "3 collapsed children (Gap 10 when opt-in): desired 0x0, no gap charged", () =>
		{
			var layout = Boxes(NewLayout(-1, FlexWrap.Wrap), 3);
			if (optIn)
				layout.Gap = 10;
			foreach (var child in layout.Cast<View>())
				child.IsVisible = false;
			return Case(layout);
		});
		yield return new("Z4-all-absolute", "3 absolute children (Gap 10 when opt-in): no NaN or negative frames, no gap charged", () =>
		{
			var layout = Boxes(NewLayout(-1, FlexWrap.Wrap), 3);
			if (optIn)
				layout.Gap = 10;
			for (int i = 0; i < layout.Count; i++)
				Absolute(layout, i);
			return Case(layout);
		});
		yield return new("T2-toggle-first-visibility", optIn
			? "Gap 10, width 120: step1 hides A -> B0 C40 D80, E(0,30); step2 restores A0 B40 C80, D(0,30)"
			: "width 120 (legacy, no gap): step1 hides A -> B0 C30 D60 E90; step2 restores 4+1 lines",
			() =>
		{
			var layout = Boxes(NewLayout(120, FlexWrap.Wrap), 5);
			if (optIn)
				layout.Gap = 10;
			return Case(layout, ("A.IsVisible=false", () => Child(layout, 0).IsVisible = false), ("A.IsVisible=true", () => Child(layout, 0).IsVisible = true));
		});
		yield return new("T3-insert-remove-0", optIn
			? "Gap 10, width 120: step1 inserts N at 0 -> N0 A40 B80; step2 removes it -> A0 B40 C80"
			: "width 120 (legacy, no gap): step1 inserts N at 0 -> N0 A30 B60 C90; step2 removes it",
			() =>
		{
			var layout = Boxes(NewLayout(120, FlexWrap.Wrap), 5);
			if (optIn)
				layout.Gap = 10;
			return Case(layout, ("Insert(0, N)", () => layout.Insert(0, Box("N"))), ("RemoveAt(0)", () => layout.RemoveAt(0)));
		});
		yield return new("L1-legacy-apis", "set at runtime with no exception: order B C D A at x 0/30/60/90 (B basis 20 grows to 30), E absolute", () =>
		{
			var layout = Boxes(NewLayout(120), 5);
			return Case(layout, ("legacy APIs", (Action)(() =>
			{
				layout.Direction = FlexDirection.Row;
				layout.Wrap = FlexWrap.Wrap;
				layout.JustifyContent = FlexJustify.End;
				layout.AlignItems = FlexAlignItems.Start;
				layout.AlignContent = FlexAlignContent.Start;
				FlexLayout.SetOrder(Child(layout, 0), 1);
				FlexLayout.SetGrow(Child(layout, 1), 1);
				FlexLayout.SetBasis(Child(layout, 1), 20);
				FlexLayout.SetShrink(Child(layout, 2), 0);
				FlexLayout.SetAlignSelf(Child(layout, 3), FlexAlignSelf.End);
				Absolute(layout, 4);
			})));
		});
	}

	enum MainPageMatrix { MaximumClamp, MinimumClamp }

	static FlexLayout CreateMatrix(MainPageMatrix scenario)
	{
		var layout = NewLayout(260);
		layout.Padding = 4;
		layout.HeightRequest = 140;
		for (int i = 0; i < 4; i++)
		{
			var child = Text(((char)('A' + i)).ToString(), 14 + i * 2, ((char)('A' + i)).ToString());
			if (scenario == MainPageMatrix.MaximumClamp)
			{
				FlexLayout.SetBasis(child, 38);
				FlexLayout.SetGrow(child, 1);
				if (i < 2)
					child.MaximumWidthRequest = 42 + 14 * i;
			}
			else
			{
				FlexLayout.SetBasis(child, 82);
				if (i < 2)
					child.MinimumWidthRequest = 68 + 7 * i;
			}
			layout.Add(child);
		}
		return layout;
	}

	/// <summary>Scenarios that set opt-in APIs during construction. They are listed only in a UseFlexLayout2=true build.</summary>
	public static IEnumerable<Flex2Scenario> OptIn()
	{
		yield return new("B1-row-wrap-gaps", "width 120, RowGap 8, ColumnGap 12: A0 B42 C84 y0; D0 E42 y28; desired 120x48", () => Case(Gapped(Boxes(NewLayout(120, FlexWrap.Wrap), 5), 8, 12)));
		yield return new("B2-rowreverse", "RowReverse: A90 B48 C6 y0; D90 E48 y28", () =>
		{
			var layout = Gapped(Boxes(NewLayout(120, FlexWrap.Wrap, FlexDirection.RowReverse), 5), 8, 12);
			return Case(layout);
		});
		yield return new("B3-column-wrap", "Column, height 100: RowGap 8 on main axis -> A(0,0) B(0,28) C(0,56); ColumnGap 12 cross -> D(42,0) E(42,28)", () =>
			Case(Gapped(Boxes(NewLayout(200, FlexWrap.Wrap, FlexDirection.Column, 100), 5), 8, 12)));
		yield return new("B3b-columnreverse", "ColumnReverse, height 100: A(0,80) B(0,52) C(0,24); D(42,80) E(42,52)", () =>
			Case(Gapped(Boxes(NewLayout(200, FlexWrap.Wrap, FlexDirection.ColumnReverse, 100), 5), 8, 12)));
		yield return new("B4-wrap-reverse", "Wrap=Reverse, auto height 48: first line at bottom A0 B42 C84 y28; D0 E42 y0", () =>
			Case(Gapped(Boxes(NewLayout(120, FlexWrap.Reverse), 5), 8, 12)));
		yield return new("B5-rtl", "RTL row wrap: A90 B48 C6 y0; D90 E48 y28", () =>
		{
			var layout = Gapped(Boxes(NewLayout(120, FlexWrap.Wrap), 5), 8, 12);
			layout.FlowDirection = FlowDirection.RightToLeft;
			return Case(layout);
		});
		foreach (var (justify, expected) in new[]
		{
			(FlexJustify.SpaceBetween, "A0 B85 C170"),
			(FlexJustify.SpaceAround, "A14.333 B85 C155.667"),
			(FlexJustify.SpaceEvenly, "A21.5 B85 C148.5")
		})
		{
			yield return new($"B6-{justify}", $"width 200, ColumnGap 12, 3x30: free 86 distributed after gaps: {expected}", () =>
			{
				var layout = Gapped(Boxes(NewLayout(200), 3), 0, 12);
				layout.JustifyContent = justify;
				return Case(layout);
			});
		}
		yield return new("B6-gap-minimum", "SpaceBetween, width 80, 3x30, ColumnGap 12: overflow shrinks items to 18.667, gaps stay 12 -> A0 B30.667 C61.333", () =>
		{
			var layout = Gapped(Boxes(NewLayout(80), 3), 0, 12);
			layout.JustifyContent = FlexJustify.SpaceBetween;
			return Case(layout);
		});
		yield return new("B7-aligncontent-stretch", "120x100, AlignContent Stretch, RowGap 8: lines 46 high, A y0, D y54", () =>
		{
			var layout = Gapped(Boxes(NewLayout(120, FlexWrap.Wrap, height: 100), 5), 8, 12);
			layout.AlignContent = FlexAlignContent.Stretch;
			return Case(layout);
		});
		yield return new("B8-collapsed-absolute", "ColumnGap 10: B collapsed and C absolute add no gap: A x0, D x40", () =>
		{
			var layout = Gapped(Boxes(NewLayout(200), 4), 0, 10);
			Child(layout, 1).IsVisible = false;
			Absolute(layout, 2);
			return Case(layout);
		});
		yield return new("B9-unbounded-main", "Wrap in horizontal ScrollView, ColumnGap 10, 3x50: one line A0 B60 C120, container 170", () =>
		{
			var layout = Gapped(Boxes(NewLayout(-1, FlexWrap.Wrap), 3, 50), 0, 10);
			return Hosted(new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = layout }, layout);
		});
		yield return new("B10-runtime-gap", "start B1 layout; step1 gaps 0 -> A0 B30 C60 D90, E(0,20); step2 RowGap 16 ColumnGap 24 -> A0 B54, C(0,36) D(54,36), E(0,72)", () =>
		{
			var layout = Gapped(Boxes(NewLayout(120, FlexWrap.Wrap), 5), 8, 12);
			return Case(layout, ("gaps=0", () => Gapped(layout, 0, 0)), ("RowGap=16 ColumnGap=24", () => Gapped(layout, 16, 24)));
		});
		yield return new("B11-invalid-gap", "negative/NaN rejected silently: values stay RowGap 8, ColumnGap 12, Gap 0, MaxItemsPerLine 0; frames unchanged", () =>
		{
			var layout = Gapped(Boxes(NewLayout(120, FlexWrap.Wrap), 5), 8, 12);
			return new(layout, [layout], [("RowGap=-1", () => layout.RowGap = -1), ("ColumnGap=NaN", () => layout.ColumnGap = double.NaN), ("Gap=-5", () => layout.Gap = -5), ("MaxItemsPerLine=-1", () => layout.MaxItemsPerLine = -1)], () => Gaps(layout));
		});

		yield return new("C1-gap-only", "Gap 10, width 120: A0 B40 C80 y0; D0 E40 y30", () =>
		{
			var layout = Boxes(NewLayout(120, FlexWrap.Wrap), 5);
			layout.Gap = 10;
			return new(layout, [layout], [], () => Gaps(layout));
		});
		yield return new("C2-gap-rowgap", "Gap 10 + RowGap 20: columns from Gap (B40), line 2 at y40", () =>
		{
			var layout = Boxes(NewLayout(120, FlexWrap.Wrap), 5);
			layout.Gap = 10;
			layout.RowGap = 20;
			return new(layout, [layout], [], () => Gaps(layout));
		});
		yield return new("C3-explicit-zero", "Gap 10 + RowGap 0: B40, line 2 at y20; step1 ColumnGap 0 -> A0 B30 C60 D90, E(0,20)", () =>
		{
			var layout = Boxes(NewLayout(120, FlexWrap.Wrap), 5);
			layout.Gap = 10;
			layout.RowGap = 0;
			return new(layout, [layout], [("ColumnGap=0", () => layout.ColumnGap = 0)], () => Gaps(layout));
		});
		yield return new("C4-clearvalue", "RowGap 20 + Gap 10: line 2 at y40; step1 ClearValue(RowGap) -> y30; step2 ClearValue(Gap) -> 4 per line, E(0,20)", () =>
		{
			var layout = Boxes(NewLayout(120, FlexWrap.Wrap), 5);
			layout.RowGap = 20;
			layout.Gap = 10;
			return new(layout, [layout], [("ClearValue(RowGap)", () => layout.ClearValue(FlexLayout.RowGapProperty)), ("ClearValue(Gap)", () => layout.ClearValue(FlexLayout.GapProperty))], () => Gaps(layout));
		});
		yield return new("C5-reversed-order", "RowGap 20 set before Gap 10: identical to C2 (B40, line 2 y40)", () =>
		{
			var layout = Boxes(NewLayout(120, FlexWrap.Wrap), 5);
			layout.RowGap = 20;
			layout.Gap = 10;
			return new(layout, [layout], [], () => Gaps(layout));
		});
		yield return new("C6-binding", "Gap bound to source 10: B40 y30; step1 source 16 -> A0 B46, C(0,36) D(46,36), E(0,72); log RowGap/ColumnGap property values", () =>
		{
			var layout = Boxes(NewLayout(120, FlexWrap.Wrap), 5);
			var source = new Flex2Source();
			layout.SetBinding(FlexLayout.GapProperty, static (Flex2Source s) => s.Gap, source: source);
			return new(layout, [layout], [("source.Gap=16", () => source.Gap = 16)], () => Gaps(layout));
		});

		yield return new("D1-flex-1-1-0", "width 150, three \"1 1 0\": A0 B50 C100, each w=50", () =>
		{
			var layout = Boxes(NewLayout(150), 3, -1);
			foreach (var child in layout.Cast<View>())
				FlexLayout.SetFlex(child, ParseFlex("1 1 0"));
			return Case(layout);
		});
		yield return new("D2-flex-0-1-auto", "width 150, three \"0 1 Auto\" 30-wide boxes: A0 B30 C60, w=30", () =>
		{
			var layout = Boxes(NewLayout(150), 3);
			foreach (var child in layout.Cast<View>())
				FlexLayout.SetFlex(child, ParseFlex("0 1 Auto"));
			return Case(layout);
		});
		yield return new("D3-flex-2-0-50pct", "width 200: A \"2 0 50%\" + 30-wide B: A w=170, B x=170", () =>
		{
			var layout = NewLayout(200);
			layout.Add(Box("A", -1));
			layout.Add(Box("B"));
			FlexLayout.SetFlex(Child(layout, 0), ParseFlex("2 0 50%"));
			return Case(layout);
		});
		yield return new("D4-component-override", "width 150, all \"1 1 0\", A Grow=0: A w=0, B x0 w75, C x75 w75; step1 ClearValue(Grow) on A -> 50 each", () =>
		{
			var layout = Boxes(NewLayout(150), 3, -1);
			foreach (var child in layout.Cast<View>())
				FlexLayout.SetFlex(child, ParseFlex("1 1 0"));
			FlexLayout.SetGrow(Child(layout, 0), 0);
			return Case(layout, ("A.ClearValue(Grow)", () => Child(layout, 0).ClearValue(FlexLayout.GrowProperty)));
		});
		yield return new("D5-reversed-order", "Grow=0 set before Flex \"1 1 0\": identical to D4 (A w=0, B/C w=75)", () =>
		{
			var layout = Boxes(NewLayout(150), 3, -1);
			FlexLayout.SetGrow(Child(layout, 0), 0);
			foreach (var child in layout.Cast<View>())
				FlexLayout.SetFlex(child, ParseFlex("1 1 0"));
			return Case(layout);
		});
		yield return new("D6-basis-shrink-override", "width 120: A \"0 1 100\" Basis=40, B \"0 0 100\" Shrink=1: overflow 20 weighted 40:100 -> A w=34.286, B x34.286 w=85.714", () =>
		{
			var layout = Boxes(NewLayout(120), 2, -1);
			FlexLayout.SetFlex(Child(layout, 0), ParseFlex("0 1 100"));
			FlexLayout.SetBasis(Child(layout, 0), 40);
			FlexLayout.SetFlex(Child(layout, 1), ParseFlex("0 0 100"));
			FlexLayout.SetShrink(Child(layout, 1), 1);
			return Case(layout);
		});
		yield return new("D7-iview-flex", "off-screen, width 200: IView v0 Flex \"1 1 0\" -> w=150, v1 desired 50 -> x150", () =>
		{
			var layout = new FlexLayout();
			var first = new MainPage.CoreOnlyView();
			layout.Add(first);
			layout.Add(new MainPage.CoreOnlyView());
			layout.SetFlex(first, ParseFlex("1 1 0"));
			return OffScreen(layout, 200);
		});
		yield return new("T4-clear-grow-after-flex", "width 200: A Flex \"1 2 50\" + Grow 0 -> A w=50, B x50; step1 ClearValue(Grow) -> shorthand grow 1: A w=170, B x170", () =>
		{
			var layout = NewLayout(200);
			layout.Add(Box("A", -1));
			layout.Add(Box("B"));
			FlexLayout.SetFlex(Child(layout, 0), ParseFlex("1 2 50"));
			FlexLayout.SetGrow(Child(layout, 0), 0);
			return Case(layout, ("A.ClearValue(Grow)", () => Child(layout, 0).ClearValue(FlexLayout.GrowProperty)));
		});

		yield return new("E1-wrapbefore", "width 200, C WrapBefore: A0 B30 y0; C(0,20); desired height 40", () =>
		{
			var layout = Boxes(NewLayout(200, FlexWrap.Wrap), 3);
			FlexLayout.SetWrapBefore(Child(layout, 2), true);
			return Case(layout);
		});
		yield return new("E2-nowrap-ignores", "NoWrap, C WrapBefore: one line A0 B30 C60", () =>
		{
			var layout = Boxes(NewLayout(200), 3);
			FlexLayout.SetWrapBefore(Child(layout, 2), true);
			return Case(layout);
		});
		yield return new("E3-after-order", "Gap 10, orders A1 B0 C-1(WrapBefore) D2(WrapBefore): line1 C0 B40 A80; line2 D(0,30); no empty line", () =>
		{
			var layout = Boxes(NewLayout(200, FlexWrap.Wrap), 4);
			layout.Gap = 10;
			FlexLayout.SetOrder(Child(layout, 0), 1);
			FlexLayout.SetOrder(Child(layout, 2), -1);
			FlexLayout.SetOrder(Child(layout, 3), 2);
			FlexLayout.SetWrapBefore(Child(layout, 2), true);
			FlexLayout.SetWrapBefore(Child(layout, 3), true);
			return Case(layout);
		});
		yield return new("E4-first-after-hidden", "Gap 10, A collapsed, B absolute, C WrapBefore: C(0,0) D(40,0), desired height 20 (no empty line)", () =>
		{
			var layout = Boxes(NewLayout(200, FlexWrap.Wrap), 4);
			layout.Gap = 10;
			Child(layout, 0).IsVisible = false;
			Absolute(layout, 1);
			FlexLayout.SetWrapBefore(Child(layout, 2), true);
			return Case(layout);
		});
		yield return new("E5-unbounded", "horizontal ScrollView, Gap 10, C WrapBefore: A0 B40 y0; C(0,30); container 70x50", () =>
		{
			var layout = Boxes(NewLayout(-1, FlexWrap.Wrap), 3);
			layout.Gap = 10;
			FlexLayout.SetWrapBefore(Child(layout, 2), true);
			return Hosted(new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = layout }, layout);
		});
		yield return new("E6-runtime-toggle", "width 200: one line; step1 B WrapBefore -> A(0,0) B(0,20) C(30,20); step2 clear -> one line", () =>
		{
			var layout = Boxes(NewLayout(200, FlexWrap.Wrap), 3);
			return Case(layout, ("B.WrapBefore=true", () => FlexLayout.SetWrapBefore(Child(layout, 1), true)), ("B.ClearValue(WrapBefore)", () => Child(layout, 1).ClearValue(FlexLayout.WrapBeforeProperty)));
		});
		yield return new("E7-iview-wrapbefore", "off-screen, width 200, Wrap: v1 WrapBefore -> v0(0,0) v1(0,20) v2(50,20)", () =>
		{
			var layout = new FlexLayout { Wrap = FlexWrap.Wrap, AlignContent = FlexAlignContent.Start, AlignItems = FlexAlignItems.Start };
			var views = Enumerable.Range(0, 3).Select(_ => new MainPage.CoreOnlyView()).ToArray();
			foreach (var view in views)
				layout.Add(view);
			layout.SetWrapBefore(views[1], true);
			return OffScreen(layout, 200);
		});

		yield return new("F1-lastline-null", "width 100, Center, JustifyLastLine null: line1 A5 B35 C65; line2 centered D20 E50", () =>
		{
			var layout = Boxes(NewLayout(100, FlexWrap.Wrap), 5);
			layout.JustifyContent = FlexJustify.Center;
			return new(layout, [layout], [], () => Gaps(layout));
		});
		yield return new("F2-lastline-start", "width 100, Center, JustifyLastLine Start: line1 A5 B35 C65; line2 D0 E30; desired 100x40", () =>
		{
			var layout = Boxes(NewLayout(100, FlexWrap.Wrap), 5);
			layout.JustifyContent = FlexJustify.Center;
			layout.JustifyLastLine = FlexJustify.Start;
			return Case(layout);
		});
		yield return new("F3-single-line", "two items, Center, JustifyLastLine Start: single line ignores it -> A20 B50", () =>
		{
			var layout = Boxes(NewLayout(100, FlexWrap.Wrap), 2);
			layout.JustifyContent = FlexJustify.Center;
			layout.JustifyLastLine = FlexJustify.Start;
			return Case(layout);
		});
		yield return new("F4-rowreverse", "RowReverse, Center, JustifyLastLine Start(=right): line1 A65 B35 C5; line2 D70 E40", () =>
		{
			var layout = Boxes(NewLayout(100, FlexWrap.Wrap, FlexDirection.RowReverse), 5);
			layout.JustifyContent = FlexJustify.Center;
			layout.JustifyLastLine = FlexJustify.Start;
			return Case(layout);
		});
		yield return new("F5-wrap-reverse", "Wrap=Reverse, Center, JustifyLastLine End: line1 y20 A5 B35 C65; line2 y0 D40 E70", () =>
		{
			var layout = Boxes(NewLayout(100, FlexWrap.Reverse), 5);
			layout.JustifyContent = FlexJustify.Center;
			layout.JustifyLastLine = FlexJustify.End;
			return Case(layout);
		});
		yield return new("F6-columnreverse", "ColumnReverse, height 100, Center, JustifyLastLine Start(=bottom): line1 A(0,65) B(0,35) C(0,5); line2 D(30,80) E(30,60)", () =>
		{
			var layout = Boxes(NewLayout(200, FlexWrap.Wrap, FlexDirection.ColumnReverse, 100), 5, 30, 30);
			for (int i = 3; i < 5; i++)
				Child(layout, i).HeightRequest = 20;
			layout.JustifyContent = FlexJustify.Center;
			layout.JustifyLastLine = FlexJustify.Start;
			return Case(layout);
		});
		yield return new("T1-resize-lines", "width 160, Center, JustifyLastLine Start: one line A5..E125 (ignored); step1 width 100 -> A5 B35 C65 / D0 E30; step2 width 160 -> one line again", () =>
		{
			var layout = Boxes(NewLayout(160, FlexWrap.Wrap), 5);
			layout.JustifyContent = FlexJustify.Center;
			layout.JustifyLastLine = FlexJustify.Start;
			return Case(layout, ("WidthRequest=100", () => layout.WidthRequest = 100), ("WidthRequest=160", () => layout.WidthRequest = 160));
		});

		yield return new("G1-max-items", "width 300, MaxItemsPerLine 2: A0 B30 y0; C0 D30 y20; E0 y40", () =>
		{
			var layout = Boxes(NewLayout(300, FlexWrap.Wrap), 5);
			layout.MaxItemsPerLine = 2;
			return Case(layout);
		});
		yield return new("G2-unbounded", "horizontal ScrollView, MaxItemsPerLine 2: three lines, container 60x60", () =>
		{
			var layout = Boxes(NewLayout(-1, FlexWrap.Wrap), 5);
			layout.MaxItemsPerLine = 2;
			return Hosted(new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = layout }, layout);
		});
		yield return new("G3-not-counted", "MaxItemsPerLine 2, B collapsed, D absolute: line1 A0 C30; line2 E(0,20)", () =>
		{
			var layout = Boxes(NewLayout(300, FlexWrap.Wrap), 5);
			layout.MaxItemsPerLine = 2;
			Child(layout, 1).IsVisible = false;
			Absolute(layout, 3);
			return Case(layout);
		});
		yield return new("G4-wrapbefore-and-max", "MaxItemsPerLine 2, C WrapBefore: exactly one break -> A0 B30 y0; C0 D30 y20; desired height 40", () =>
		{
			var layout = Boxes(NewLayout(300, FlexWrap.Wrap), 4);
			layout.MaxItemsPerLine = 2;
			FlexLayout.SetWrapBefore(Child(layout, 2), true);
			return Case(layout);
		});
		yield return new("G5-space-first", "width 70, MaxItemsPerLine 3: space limits to 2 -> A0 B30; C0 D30 y20; E y40", () =>
		{
			var layout = Boxes(NewLayout(70, FlexWrap.Wrap), 5);
			layout.MaxItemsPerLine = 3;
			return Case(layout);
		});
		yield return new("G7-runtime", "width 300, MaxItemsPerLine 2; step1 3 -> A..C / D E; step2 0 -> one line A0..E120", () =>
		{
			var layout = Boxes(NewLayout(300, FlexWrap.Wrap), 5);
			layout.MaxItemsPerLine = 2;
			return new(layout, [layout], [("MaxItemsPerLine=3", () => layout.MaxItemsPerLine = 3), ("MaxItemsPerLine=0", () => layout.MaxItemsPerLine = 0)], () => Gaps(layout));
		});

		yield return new("H1-mixed-fonts", "Baseline, 12/24/36 labels: equal baselineY (Android TextView baseline); repeat with OS font_scale 1.3", () =>
		{
			var layout = NewLayout(300);
			layout.AlignItems = FlexAlignItems.Baseline;
			layout.Add(Text("A", 12));
			layout.Add(Text("B", 24));
			layout.Add(Text("C", 36));
			return Case(layout);
		});
		yield return new("H2-multiline", "Baseline: two-line 14pt label (width 70) and 28pt label share the first-line baselineY", () =>
		{
			var layout = NewLayout(300);
			layout.AlignItems = FlexAlignItems.Baseline;
			var multi = Text("A", 14, "First line second line");
			multi.WidthRequest = 70;
			layout.Add(multi);
			layout.Add(Text("B", 28));
			return Case(layout);
		});
		yield return new("H3-margins-padding", "layout padding 10,6,4,12; asymmetric margins and label padding: equal baselineY; A x=18", () => Case(BaselineMargins(FlowDirection.LeftToRight)));
		yield return new("H4-rtl-margins", "H3 in RTL: equal baselineY; A starts at the right: right edge = 282 if the LTR frame is mirrored (padding 10 + margin 8)", () => Case(BaselineMargins(FlowDirection.RightToLeft)));
		yield return new("H5-rowreverse", "RowReverse Baseline 12/24/36: equal baselineY, C leftmost", () =>
		{
			var layout = NewLayout(300, direction: FlexDirection.RowReverse);
			layout.AlignItems = FlexAlignItems.Baseline;
			layout.Add(Text("A", 12));
			layout.Add(Text("B", 24));
			layout.Add(Text("C", 36));
			return Case(layout);
		});
		yield return new("H6-wrapped-lines", "width 160, Wrap, Baseline: baselineY equal within each line", () =>
		{
			var layout = NewLayout(160, FlexWrap.Wrap);
			layout.AlignItems = FlexAlignItems.Baseline;
			for (int i = 0; i < 5; i++)
				layout.Add(Text(((char)('A' + i)).ToString(), 12 + 8 * (i % 3)));
			return Case(layout);
		});
		yield return new("H7-runtime-fontsize", "Baseline 12/24/36; step1 B FontSize 48 -> baselineY still equal", () =>
		{
			var layout = NewLayout(300);
			layout.AlignItems = FlexAlignItems.Baseline;
			layout.Add(Text("A", 12));
			layout.Add(Text("B", 24));
			layout.Add(Text("C", 36));
			return Case(layout, ("B.FontSize=48", () => ((Label)Child(layout, 1)).FontSize = 48));
		});
		yield return new("H8-fallbacks", "Row Baseline: BoxView B falls back to Start (y=0); second layout Column Baseline -> all x=0 (Start)", () =>
		{
			var row = NewLayout(300);
			row.AlignItems = FlexAlignItems.Baseline;
			row.Add(Text("A", 24));
			row.Add(Box("B", 30, 10));
			var column = NewLayout(300, direction: FlexDirection.Column);
			column.AlignItems = FlexAlignItems.Baseline;
			column.Add(Text("C", 12));
			column.Add(Text("D", 30));
			return new(new VerticalStackLayout { Spacing = 8, Children = { row, column } }, [row, column], []);
		});
		yield return new("H9-alignself", "AlignItems Center height 80; A,C AlignSelf Baseline (12/30) share baselineY; B centered", () =>
		{
			var layout = NewLayout(300, height: 80);
			layout.AlignItems = FlexAlignItems.Center;
			layout.Add(Text("A", 12));
			layout.Add(Text("B", 20));
			layout.Add(Text("C", 30));
			FlexLayout.SetAlignSelf(Child(layout, 0), FlexAlignSelf.Baseline);
			FlexLayout.SetAlignSelf(Child(layout, 2), FlexAlignSelf.Baseline);
			return Case(layout);
		});
		yield return new("H10-text-edge-cases", "Baseline with empty, whitespace, MaxLines=1, LineHeight 1.8, FormattedString, Button, Entry: text-bearing views share baselineY; record empty-label behavior", () =>
		{
			var layout = NewLayout(380, FlexWrap.Wrap);
			layout.AlignItems = FlexAlignItems.Baseline;
			layout.Add(Text("A", 20, string.Empty));
			layout.Add(Text("B", 20, " "));
			var maxLines = Text("C", 16, "Max lines one with long text");
			maxLines.MaxLines = 1;
			maxLines.WidthRequest = 80;
			layout.Add(maxLines);
			var lineHeight = Text("D", 16, "LineHeight");
			lineHeight.LineHeight = 1.8;
			layout.Add(lineHeight);
			layout.Add(new Label { AutomationId = "E", BackgroundColor = Colors.Gold, FormattedText = new FormattedString { Spans = { new Span { Text = "Sm", FontSize = 12 }, new Span { Text = "Big", FontSize = 30 } } } });
			layout.Add(new Button { AutomationId = "F", Text = "Btn", FontSize = 14 });
			layout.Add(new Entry { AutomationId = "G", Text = "Entry", FontSize = 18, WidthRequest = 80 });
			return Case(layout);
		});

		yield return new("X1-combined", "RTL, Wrap=Reverse, orders F-1 B0 D0(WrapBefore) C1 A2 E3, Max 3, Center, JustifyLastLine End, ColumnGap 6, RowGap 10, Baseline, 40-wide labels: x F113 B67 | D136 C90 A44 | E0; first line at bottom", () =>
		{
			var layout = NewLayout(220, FlexWrap.Reverse);
			layout.FlowDirection = FlowDirection.RightToLeft;
			layout.AlignItems = FlexAlignItems.Baseline;
			layout.JustifyContent = FlexJustify.Center;
			layout.JustifyLastLine = FlexJustify.End;
			layout.MaxItemsPerLine = 3;
			Gapped(layout, 10, 6);
			int[] orders = { 2, 0, 1, 0, 3, -1 };
			for (int i = 0; i < orders.Length; i++)
			{
				var label = Text(((char)('A' + i)).ToString(), 12 + 6 * (i % 3));
				label.WidthRequest = 40;
				FlexLayout.SetOrder(label, orders[i]);
				layout.Add(label);
			}
			FlexLayout.SetWrapBefore(Child(layout, 3), true);
			return Case(layout);
		});
		yield return new("XAML-1", "compiled XAML: Styled (Style Gap 10 + RowGap 6) A0 B40 C80, D(0,26); Bound ColumnGap 4, RowGap 0, Max 3, Ee wraps before -> lines [Aa Bb Cc] [Dd] [Ee Ff], last line Start; Order A w=85.714 B w=85.714 C w=28.571; AlignSelf A,C share baselineY", () =>
		{
			var probe = new Flex2XamlProbe();
			return new(probe, probe.Layouts, [], () => Gaps(probe.Layouts[1]));
		});
	}

	static FlexLayout BaselineMargins(FlowDirection flowDirection)
	{
		var layout = NewLayout(300);
		layout.FlowDirection = flowDirection;
		layout.AlignItems = FlexAlignItems.Baseline;
		layout.Padding = new Thickness(10, 6, 4, 12);
		var a = Text("A", 14);
		a.Margin = new Thickness(8, 3, 2, 15);
		a.Padding = new Thickness(4, 7, 2, 3);
		var b = Text("B", 30);
		b.Margin = new Thickness(2, 12, 9, 1);
		var c = Text("C", 20);
		c.Padding = new Thickness(0, 10, 0, 0);
		layout.Add(a);
		layout.Add(b);
		layout.Add(c);
		return layout;
	}
}

/// <summary>
/// Opt-out contract probes. Each probe runs only when requested and logs either no exception or the exception type and message,
/// so a UseFlexLayout2=false build still launches.
/// </summary>
static class Flex2Probes
{
	sealed class Stage
	{
		public string Name = "start";
	}

	static void Probe(string id, Func<Stage, string?> action)
	{
		var stage = new Stage();
		string result = Flex2Log.Run(() => action(stage));
		Flex2Log.Write($"PROBE {id} engine={Flex2Log.Engine} stage={stage.Name} {result}");
	}

	public static void RunAll()
	{
		Flex2Log.Write($"PROBES START engine={Flex2Log.Engine}");
		LayoutProperty("RowGap", FlexLayout.RowGapProperty, 8d, l => l.RowGap, l => l.RowGap = 8, l => l.SetBinding(FlexLayout.RowGapProperty, static (Flex2Source s) => s.Gap, source: new Flex2Source()));
		LayoutProperty("ColumnGap", FlexLayout.ColumnGapProperty, 8d, l => l.ColumnGap, l => l.ColumnGap = 8, l => l.SetBinding(FlexLayout.ColumnGapProperty, static (Flex2Source s) => s.Gap, source: new Flex2Source()));
		LayoutProperty("Gap", FlexLayout.GapProperty, 8d, l => l.Gap, l => l.Gap = 8, l => l.SetBinding(FlexLayout.GapProperty, static (Flex2Source s) => s.Gap, source: new Flex2Source()));
		LayoutProperty("JustifyLastLine", FlexLayout.JustifyLastLineProperty, FlexJustify.End, l => l.JustifyLastLine, l => l.JustifyLastLine = FlexJustify.End, l => l.SetBinding(FlexLayout.JustifyLastLineProperty, static (Flex2Source s) => s.Justify, source: new Flex2Source()));
		LayoutProperty("MaxItemsPerLine", FlexLayout.MaxItemsPerLineProperty, 2, l => l.MaxItemsPerLine, l => l.MaxItemsPerLine = 2, l => l.SetBinding(FlexLayout.MaxItemsPerLineProperty, static (Flex2Source s) => s.Count, source: new Flex2Source()));
		RunInvalidValues();

		AttachedProperty("WrapBefore", FlexLayout.WrapBeforeProperty, true, (c, v) => FlexLayout.SetWrapBefore(c, (bool)v), c => FlexLayout.GetWrapBefore(c),
			c => c.SetBinding(FlexLayout.WrapBeforeProperty, static (Flex2Source s) => s.Break, source: new Flex2Source()),
			(l, v) => l.SetWrapBefore(v, true), (l, v) => l.GetWrapBefore(v));
		AttachedProperty("Flex", FlexLayout.FlexProperty, new Flex(1, 1, FlexBasis.Auto), (c, v) => FlexLayout.SetFlex(c, (Flex)v), c => FlexLayout.GetFlex(c),
			c => c.SetBinding(FlexLayout.FlexProperty, static (Flex2Source s) => s.Flex, source: new Flex2Source()),
			(l, v) => l.SetFlex(v, new Flex(1, 1, FlexBasis.Auto)), (l, v) => l.GetFlex(v));

		Probe("I-Baseline-enum", s =>
		{
			var layout = new FlexLayout { AlignItems = FlexAlignItems.Baseline };
			var child = new Label { Text = "x" };
			layout.Add(child);
			s.Name = "alignself";
			FlexLayout.SetAlignSelf(child, FlexAlignSelf.Baseline);
			return $"AlignItems={layout.AlignItems} AlignSelf={FlexLayout.GetAlignSelf(child)}";
		});
		Probe("I-legacy-apis", s =>
		{
			var layout = new FlexLayout { Direction = FlexDirection.Column, Wrap = FlexWrap.Wrap, JustifyContent = FlexJustify.SpaceBetween, AlignItems = FlexAlignItems.Center, AlignContent = FlexAlignContent.SpaceAround, Position = FlexPosition.Relative };
			var child = new Label { Text = "x" };
			layout.Add(child);
			s.Name = "attached";
			FlexLayout.SetGrow(child, 1);
			FlexLayout.SetShrink(child, 0);
			FlexLayout.SetBasis(child, new FlexBasis(.5f, true));
			FlexLayout.SetOrder(child, 3);
			FlexLayout.SetAlignSelf(child, FlexAlignSelf.End);
			layout.Add(new FlexLayout { Position = FlexPosition.Absolute });
			return Invariant($"Grow={FlexLayout.GetGrow(child)} Shrink={FlexLayout.GetShrink(child)} Basis={FlexLayout.GetBasis(child).Length} Order={FlexLayout.GetOrder(child)}");
		});

		foreach (var value in new[] { "1 1 0", "0 1 Auto", "2 0 50%", " 1.5\t2  auto ", "1 1", "1 1 0 4", "-1 1 0", "NaN 1 0", "1 x 0", "1 1 bogus", "1 1 -5", string.Empty })
			Probe($"D8-converter \"{value}\"", _ => $"value={new FlexTypeConverter().ConvertFromInvariantString(value)}");

		Probe("I-xaml-compiled", s =>
		{
			var probe = new Flex2XamlProbe();
			return $"layouts={probe.Layouts.Length} styledColumnGap={Flex2Log.Run(() => probe.Layouts[0].ColumnGap.ToString(CultureInfo.InvariantCulture))}";
		});
		Probe("I-xaml-runtime-de-DE", s =>
		{
			var culture = CultureInfo.CurrentCulture;
			try
			{
				CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo("de-DE");
				var view = new ContentView().LoadFromXaml("""
					<ContentView xmlns="http://schemas.microsoft.com/dotnet/2021/maui">
						<FlexLayout Gap="8.5" MaxItemsPerLine="2" JustifyLastLine="End" Wrap="Wrap">
							<BoxView FlexLayout.Flex="1.5 1 50%" FlexLayout.WrapBefore="True" />
						</FlexLayout>
					</ContentView>
					""");
				var layout = (FlexLayout)view.Content;
				var child = (BindableObject)layout[0];
				return Invariant($"Gap={layout.GetValue(FlexLayout.GapProperty)} Flex={child.GetValue(FlexLayout.FlexProperty)}");
			}
			finally
			{
				CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = culture;
			}
		});
		Flex2Log.Write($"PROBES DONE engine={Flex2Log.Engine}");
	}

	public static void RunInvalidValues()
	{
		InvalidValue(FlexLayout.RowGapProperty, 8d, l => l.RowGap = -1);
		InvalidValue(FlexLayout.ColumnGapProperty, 8d, l => l.ColumnGap = double.NaN);
		InvalidValue(FlexLayout.GapProperty, 8d, l => l.Gap = -5);
		InvalidValue(FlexLayout.MaxItemsPerLineProperty, 2, l => l.MaxItemsPerLine = -1);
	}

	static void InvalidValue(BindableProperty property, object value, Action<FlexLayout> setInvalid)
	{
		var layout = new FlexLayout();
		Probe($"I-{property.PropertyName}-valid-setup", s =>
		{
			s.Name = "valid";
			layout.SetValue(property, value);
			return null;
		});
		Probe($"I-{property.PropertyName}-invalid", s =>
		{
			s.Name = "invalid";
			setInvalid(layout);
			return $"valueAfter={layout.GetValue(property)}";
		});
	}

	static void LayoutProperty(string name, BindableProperty property, object value, Func<FlexLayout, object?> read, Action<FlexLayout> set,
		Action<FlexLayout> bind)
	{
		Probe($"I-{name}-set", s => { var l = new FlexLayout(); set(l); return null; });
		Probe($"I-{name}-setvalue", s => { var l = new FlexLayout(); l.SetValue(property, value); return null; });
		Probe($"I-{name}-bind", s => { var l = new FlexLayout(); bind(l); return $"value={l.GetValue(property)}"; });
		Probe($"I-{name}-read", s => $"value={read(new FlexLayout())}");
		Probe($"I-{name}-getvalue", s => $"value={new FlexLayout().GetValue(property)}");
		Probe($"I-{name}-clearvalue", s => { new FlexLayout().ClearValue(property); return null; });
		Probe($"I-{name}-style", s =>
		{
			var l = new FlexLayout();
			s.Name = "apply";
			l.Style = new Style(typeof(FlexLayout)) { Setters = { new Setter { Property = property, Value = value } } };
			return $"value={l.GetValue(property)}";
		});
	}

	static void AttachedProperty(string name, BindableProperty property, object value, Action<BindableObject, object> set, Func<BindableObject, object> get,
		Action<BindableObject> bind, Action<FlexLayout, IView> setView, Func<FlexLayout, IView, object> getView)
	{
		Probe($"I-{name}-a-set-parented", s =>
		{
			var layout = new FlexLayout();
			var child = new BoxView();
			layout.Add(child);
			s.Name = "set";
			set(child, value);
			return null;
		});
		Probe($"I-{name}-b-set-then-add", s =>
		{
			var child = new BoxView();
			s.Name = "set";
			set(child, value);
			s.Name = "add";
			new FlexLayout().Add(child);
			return null;
		});
		Probe($"I-{name}-c-bind-then-add", s =>
		{
			var child = new BoxView();
			s.Name = "bind";
			bind(child);
			s.Name = "add";
			new FlexLayout().Add(child);
			return null;
		});
		Probe($"I-{name}-d-iview", s =>
		{
			var layout = new FlexLayout();
			var view = new MainPage.CoreOnlyView();
			layout.Add(view);
			s.Name = "set";
			setView(layout, view);
			s.Name = "get";
			return $"value={getView(layout, view)}";
		});
		Probe($"I-{name}-e-read-parented", s =>
		{
			var layout = new FlexLayout();
			var child = new BoxView();
			layout.Add(child);
			s.Name = "get";
			return $"value={get(child)}";
		});
		Probe($"I-{name}-f-getvalue", s =>
		{
			var layout = new FlexLayout();
			var child = new BoxView();
			layout.Add(child);
			return $"value={child.GetValue(property)}";
		});
		Probe($"I-{name}-g-clearvalue", s =>
		{
			var layout = new FlexLayout();
			var child = new BoxView();
			layout.Add(child);
			child.ClearValue(property);
			return null;
		});
		Probe($"I-{name}-h-style", s =>
		{
			var layout = new FlexLayout();
			var child = new BoxView();
			layout.Add(child);
			s.Name = "apply";
			child.Style = new Style(typeof(BoxView)) { Setters = { new Setter { Property = property, Value = value } } };
			return $"value={child.GetValue(property)}";
		});
	}
}
