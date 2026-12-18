using System;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Layouts;
using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public partial class Maui20837 : ContentPage
{
	public Maui20837() => InitializeComponent();

	[Collection("Issue")]
	public class Tests : IDisposable
	{
		const string FlexLayout2Switch = "Microsoft.Maui.RuntimeFeature.IsFlexLayout2Enabled";
		readonly bool _previousFlexLayout2Enabled = RuntimeFeature.IsFlexLayout2Enabled;

		public Tests() => AppContext.SetSwitch(FlexLayout2Switch, true);

		public void Dispose() => AppContext.SetSwitch(FlexLayout2Switch, _previousFlexLayout2Enabled);

		[Theory]
		[XamlInflatorData]
		internal void GapsBindAndFlexLineOptionsInflate(XamlInflator inflator)
		{
			var page = new Maui20837(inflator) { BindingContext = new { Row = 7d, Column = 5d } };

			Assert.Equal(7, page.layout.RowGap);
			Assert.Equal(5, page.layout.ColumnGap);
			Assert.Equal(1, FlexLayout.GetGrow(page.child));
			Assert.True(FlexLayout.GetWrapBefore(page.child));
			Assert.Equal(FlexJustify.Start, page.layout.JustifyLastLine);
			Assert.Equal(2, page.layout.MaxItemsPerLine);
			Assert.Equal(FlexAlignItems.Baseline, page.baselineLayout.AlignItems);
			Assert.Equal(FlexAlignSelf.Baseline, FlexLayout.GetAlignSelf(page.baselineChild));

			page.BindingContext = new { Row = 9d, Column = 10d };
			Assert.Equal(9, page.layout.RowGap);
			Assert.Equal(10, page.layout.ColumnGap);
		}

		[Theory]
		[XamlInflatorData]
		internal void ShorthandsRespectOverridesIndependentlyOfAttributeOrder(XamlInflator inflator)
		{
			var page = new Maui20837(inflator) { BindingContext = new { Uniform = 8d } };
			foreach (var layout in new[] { page.shorthandFirst, page.overridesFirst })
				AssertFrames(layout, new Point(28, 0), 10);

			page.BindingContext = new { Uniform = 12d };
			foreach (var layout in new[] { page.shorthandFirst, page.overridesFirst })
			{
				AssertFrames(layout, new Point(32, 0), 10);
				layout.ClearValue(FlexLayout.RowGapProperty);
				((BindableObject)layout[0]).ClearValue(FlexLayout.GrowProperty);
				AssertFrames(layout, new Point(80, 0), 22);
			}

			static void AssertFrames(FlexLayout layout, Point second, double thirdY)
			{
				layout.CrossPlatformMeasure(100, 100);
				layout.CrossPlatformArrange(new Rect(0, 0, 100, 100));
				Assert.Equal(second, layout.GetFlexFrame(layout[1]).Location);
				Assert.Equal(thirdY, layout.GetFlexFrame(layout[2]).Y);
			}
		}

		[Theory]
		[XamlInflatorData]
		internal void OptOutRejectsFlexLayout2Markup(XamlInflator inflator)
		{
			AppContext.SetSwitch(FlexLayout2Switch, false);
			var error = Record.Exception(() => new Maui20837(inflator));
			while (error?.InnerException is { } inner)
				error = inner;
			Assert.Contains("<UseFlexLayout2>true</UseFlexLayout2>", Assert.IsType<InvalidOperationException>(error).Message, StringComparison.Ordinal);
		}
	}
}
