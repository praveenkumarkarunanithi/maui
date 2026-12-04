namespace Maui.Controls.Sample;

public partial class XamlImageCase : ContentView
{
	public XamlImageCase()
	{
		InitializeComponent();
	}

	public Image Image => TestImage;
}

public class XamlImageCaseViewModel
{
	public string ImageUrl { get; set; } = "https://invalid.invalid/xaml-case.png";

	public ImageSource ErrorImage { get; set; } = "groceries.png";
}
