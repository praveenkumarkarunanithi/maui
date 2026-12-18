using Microsoft.Maui.Graphics;
using Microsoft.Maui.Layouts;

namespace Maui.Controls.Sample;

public partial class MainPage
{
	static Page FlexLineControlsPage() => ComparisonPage("Sections 3-5: Line controls",
		Compare("3. WrapBefore",
			"A, B and C fit on row 1. D wraps to row 2.",
			"C starts row 2 even though it fits on row 1. D follows C.",
			enabled => TilePreview("ABCD", wrapBefore: enabled ? 2 : -1)),
		Compare("4. JustifyLastLine",
			"SpaceBetween spreads the tiles across both rows.",
			"The first row still uses SpaceBetween. Start keeps D and E together at the left of the last row.",
			enabled =>
			{
				var preview = TilePreview("ABCDE");
				preview.JustifyContent = FlexJustify.SpaceBetween;
				if (enabled)
					preview.JustifyLastLine = FlexJustify.Start;
				return preview;
			}),
		Compare("5. MaxItemsPerLine",
			"Rows wrap when they run out of space: 3 tiles, then 2.",
			"MaxItemsPerLine = 2 caps each row: 2 tiles, 2 tiles, then 1.",
			enabled =>
			{
				var preview = TilePreview("ABCDE");
				if (enabled)
					preview.MaxItemsPerLine = 2;
				return preview;
			}));

	static Page FlexShorthandsPage() => ComparisonPage("Sections 1-2: Shorthands",
		Compare("1. Gap with an axis override",
			"There is no built-in gap. Tiles touch horizontally and vertically.",
			"Gap = 8 spaces the columns. RowGap = 0 overrides the shorthand, so the rows still touch.",
			enabled =>
			{
				var preview = TilePreview("ABCD");
				if (enabled)
				{
					preview.Gap = 8;
					preview.RowGap = 0;
				}
				return preview;
			}),
		Compare("2. FlexLayout.Flex with individual overrides",
			"A uses the individual Grow = 0 and Basis = 55 settings. B stays at its natural width without the shorthand.",
			"Both tiles use Flex = \"1 1 0\" (grow, shrink, basis). A's individual settings override the shorthand; B grows to fill the rest.",
			enabled =>
			{
				var preview = Preview(wrap: false);
				var first = Tile("A", 0);
				var second = Tile("B", 1);
				preview.Add(first);
				preview.Add(second);
				FlexLayout.SetGrow(first, 0);
				FlexLayout.SetBasis(first, new FlexBasis(55));
				if (enabled)
				{
					var shorthand = new Flex(1, 1, new FlexBasis(0));
					FlexLayout.SetFlex(first, shorthand);
					FlexLayout.SetFlex(second, shorthand);
				}
				return preview;
			}));

	static Page FlexBaselinePage() => ComparisonPage("Section 6: Baseline alignment",
		Compare("6. First baseline of mixed-size text",
			"Baseline falls back to Start: the label tops align, but the text baselines do not.",
			"The small label moves down so its first line shares Large's baseline. Its second line stays below.",
			_ =>
			{
				var preview = Preview(wrap: false);
				preview.AlignItems = FlexAlignItems.Baseline;
				var small = Tile("Small\nsecond line", 0);
				small.FontSize = 14;
				small.WidthRequest = 100;
				var large = Tile("Large", 1);
				large.FontSize = 32;
				large.WidthRequest = 105;
				preview.Add(small);
				preview.Add(large);
				return preview;
			}));

	static ContentPage ComparisonPage(string title, params View[] examples)
	{
		var contents = new VerticalStackLayout { Padding = 16, Spacing = 20 };
		contents.Add(new Label { Text = "Each example uses the same content and width with both engines. The home-page engine switch does not affect these comparisons." });
		foreach (var example in examples)
			contents.Add(example);
		return new ContentPage { Title = title, Content = new ScrollView { Content = contents } };
	}

	static View Compare(string title, string legacyNote, string newNote, Func<bool, FlexLayout> createPreview)
	{
		var comparison = new VerticalStackLayout { Spacing = 12 };
		comparison.Add(new Label { Text = title, FontSize = 18, FontAttributes = FontAttributes.Bold });
		comparison.Add(Example("Legacy FlexLayout", legacyNote, enabled: false));
		comparison.Add(Example("FlexLayout2", newNote, enabled: true));
		return comparison;

		View Example(string engine, string note, bool enabled)
		{
			// Each instance keeps its construction-time engine. Restore the Sandbox switch before navigation.
			AppContext.SetSwitch(FlexLayout2Switch, enabled);
			try
			{
				return new VerticalStackLayout
				{
					Spacing = 4,
					Children =
					{
						new Label { Text = engine, FontAttributes = FontAttributes.Bold },
						new Label { Text = note },
						createPreview(enabled)
					}
				};
			}
			finally
			{
				AppContext.SetSwitch(FlexLayout2Switch, _useFlexLayout2);
			}
		}
	}

	static FlexLayout Preview(bool wrap) => new()
	{
		WidthRequest = 220,
		HorizontalOptions = LayoutOptions.Start,
		Wrap = wrap ? FlexWrap.Wrap : FlexWrap.NoWrap,
		AlignContent = FlexAlignContent.Start,
		AlignItems = FlexAlignItems.Start,
		BackgroundColor = Color.FromArgb("#F1F4F8")
	};

	static FlexLayout TilePreview(string tiles, int wrapBefore = -1)
	{
		var preview = Preview(wrap: true);
		for (int i = 0; i < tiles.Length; i++)
		{
			var tile = Tile(tiles[i].ToString(), i);
			tile.WidthRequest = 56;
			tile.HeightRequest = 36;
			if (i == wrapBefore)
				FlexLayout.SetWrapBefore(tile, true);
			preview.Add(tile);
		}
		return preview;
	}

	static Label Tile(string text, int index) => new()
	{
		Text = text,
		BackgroundColor = Color.FromArgb(index % 2 == 0 ? "#B7D7FA" : "#B8E5D7"),
		TextColor = Color.FromArgb("#102A43"),
		Padding = 4,
		HorizontalTextAlignment = TextAlignment.Center,
		VerticalTextAlignment = TextAlignment.Center
	};
}
