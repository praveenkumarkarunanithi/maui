namespace Maui.Controls.Sample;

public partial class Flex2XamlProbe : ContentView
{
	public Flex2XamlProbe()
	{
		InitializeComponent();
		BindingContext = new Flex2XamlProbeModel();
	}

	internal FlexLayout[] Layouts => [StyledLayout, BoundLayout, OrderLayout, AlignSelfLayout];
}

public class Flex2XamlProbeModel
{
	public double ColumnGap { get; set; } = 4;

	public List<Flex2XamlItem> Items { get; } =
	[
		new("Aa", 14, false),
		new("Bb", 24, false),
		new("Cc", 18, false),
		new("Dd", 14, false),
		new("Ee", 20, true),
		new("Ff", 12, false)
	];
}

public record Flex2XamlItem(string Text, double Size, bool Break);
