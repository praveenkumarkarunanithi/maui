namespace Microsoft.Maui.Layouts
{
	internal interface IFlexBaselineProvider
	{
		bool TryGetFirstBaseline(double width, double height, out double baseline);
	}
}
