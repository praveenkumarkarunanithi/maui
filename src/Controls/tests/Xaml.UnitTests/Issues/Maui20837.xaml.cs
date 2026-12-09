using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public partial class Maui20837 : ContentPage
{
	public Maui20837() => InitializeComponent();

	[Collection("Issue")]
	public class Tests
	{
		[Theory]
		[XamlInflatorData]
		internal void GapsBindAndInheritedFlexPropertiesWork(XamlInflator inflator)
		{
			var page = new Maui20837(inflator) { BindingContext = new { Row = 7d, Column = 5d } };

			Assert.Equal(7, page.layout.RowGap);
			Assert.Equal(5, page.layout.ColumnGap);
			Assert.Equal(1, FlexLayout.GetGrow(page.child));

			page.BindingContext = new { Row = 9d, Column = 10d };
			Assert.Equal(9, page.layout.RowGap);
			Assert.Equal(10, page.layout.ColumnGap);
		}
	}
}
