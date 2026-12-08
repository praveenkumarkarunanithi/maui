namespace Maui.Controls.Sample;

public partial class MainPage : ContentPage
{
	public MainPage()
	{
		InitializeComponent();
		Console.WriteLine("SANDBOX 41296: MainPage ready");
	}

	void OnRunBugLeg(object? sender, EventArgs e)
	{
		Console.WriteLine("SANDBOX 41296: Run original bug leg tapped");
		var report = Issue41296Repro.Run("bug");
		WeakResult.Text = report.Rows[0];
		CommandResult.Text = report.Rows[1];
		VisualResult.Text = report.Rows[2];
		BindingResult.Text = report.Rows[3];
		BugResult.Text = report.Summary;
	}

	void OnRunControlLeg(object? sender, EventArgs e)
	{
		Console.WriteLine("SANDBOX 41296: Run original control leg tapped");
		var report = Issue41296Repro.Run("control");
		ControlResult.Text = report.Rows[0] + " | " + report.Summary;
	}
}