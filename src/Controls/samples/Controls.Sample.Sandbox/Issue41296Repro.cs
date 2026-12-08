/*
Ported from https://github.com/TheCodeTraveler/maui-weakeventmanager-wraps-exceptions-repro
at c23d688082527bdd12f1210c1b1823ebd25f7fcd, src/Repro/Program.cs.

MIT License

Copyright (c) 2026 Brandon Minnick

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
*/
#nullable disable
using System.Reflection;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Xaml.Diagnostics;

namespace Maui.Controls.Sample;

static class Issue41296Repro
{
	public sealed record Report(List<string> Rows, string Summary);

	public static Report Run(string leg)
	{
		var scenarios = leg switch
		{
			"bug" => new[]
			{
				new Scenario("WeakEventManager.HandleEvent", Expect.Wrapped, RaiseWeakEventManager),
				new Scenario("Command.CanExecuteChanged", Expect.Wrapped, RaiseCommandCanExecuteChanged),
				new Scenario("VisualDiagnostics.VisualTreeChanged", Expect.Wrapped, RaiseVisualTreeChanged),
				new Scenario("BindingDiagnostics.BindingFailed", Expect.Wrapped, RaiseBindingFailed),
			},
			"control" => new[] { new Scenario("plain event", Expect.Raw, RaisePlainEvent) },
			_ => throw new ArgumentException("Expected bug or control", nameof(leg))
		};

		var mauiVersion = typeof(Command).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "unknown";
		Console.WriteLine($"SANDBOX 41296: C31 runtime={Environment.Version} maui={mauiVersion} leg={leg}");

		var allMatch = true;
		var rows = new List<string>();
		foreach (var scenario in scenarios)
		{
			ThrowingSubscriber.HandlerCallCount = 0;
			Exception caught = null;
			try
			{
				scenario.Raise();
			}
			catch (Exception exception)
			{
				caught = exception;
			}

			var observed = Describe(caught);
			var matches = ThrowingSubscriber.HandlerCallCount == 1 && scenario.Expect switch
			{
				Expect.Wrapped => caught is TargetInvocationException { InnerException: InvalidOperationException { Message: ThrowingSubscriber.Message } },
				_ => caught is InvalidOperationException { Message: ThrowingSubscriber.Message }
			};
			allMatch &= matches;
			var handlerMessage = caught?.InnerException?.Message ?? caught?.Message ?? "<none>";
			var row = $"C31 scenario={scenario.Name} observed={observed} handlerCalls={ThrowingSubscriber.HandlerCallCount} matches={matches} handlerMessage={handlerMessage}";
			rows.Add(row);
			Console.WriteLine($"SANDBOX 41296: {row} outerMessage={caught?.Message ?? "<none>"}");
		}

		var summary = $"C31 REPRO RESULT leg={leg} ok={allMatch} scenarios={scenarios.Length}";
		Console.WriteLine($"SANDBOX 41296: {summary}");
		return new Report(rows, summary);
	}

	static string Describe(Exception exception) => exception switch
	{
		null => "no exception",
		{ InnerException: not null } => $"{exception.GetType().Name} (inner {exception.InnerException.GetType().Name})",
		_ => exception.GetType().Name
	};

	static void RaiseWeakEventManager()
	{
		var manager = new WeakEventManager();
		manager.AddEventHandler<EventArgs>(ThrowingSubscriber.OnEvent, "Raised");
		manager.HandleEvent(null, EventArgs.Empty, "Raised");
	}

	static void RaiseCommandCanExecuteChanged()
	{
		var command = new Command(() => { });
		command.CanExecuteChanged += ThrowingSubscriber.OnEvent;
		command.ChangeCanExecute();
	}

	static void RaiseVisualTreeChanged()
	{
		VisualDiagnostics.VisualTreeChanged += ThrowingSubscriber.OnVisualTreeChanged;
		try
		{
			VisualDiagnostics.OnChildAdded(new Grid(), new Label(), 0);
		}
		finally
		{
			VisualDiagnostics.VisualTreeChanged -= ThrowingSubscriber.OnVisualTreeChanged;
		}
	}

	static void RaiseBindingFailed()
	{
		// SendBindingFailure returns early unless this switch is on.
		AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics", true);
		BindingDiagnostics.BindingFailed += ThrowingSubscriber.OnBindingFailed;
		try
		{
			var label = new Label();
			label.SetBinding(Label.TextProperty, new Binding("DoesNotExist"));
			label.BindingContext = new object();
		}
		finally
		{
			BindingDiagnostics.BindingFailed -= ThrowingSubscriber.OnBindingFailed;
		}
	}

	static void RaisePlainEvent()
	{
		EventHandler<EventArgs> plainEvent = null;
		plainEvent += ThrowingSubscriber.OnEvent;
		plainEvent(null, EventArgs.Empty);
	}

	enum Expect { Wrapped, Raw }
	record Scenario(string Name, Expect Expect, Action Raise);

	static class ThrowingSubscriber
	{
		public const string Message = "thrown by the subscriber";

		public static int HandlerCallCount;

		public static void OnEvent(object sender, EventArgs args)
		{
			HandlerCallCount++;
			throw new InvalidOperationException(Message);
		}

		public static void OnVisualTreeChanged(object sender, VisualTreeChangeEventArgs args) => OnEvent(sender, args);

		public static void OnBindingFailed(object sender, BindingBaseErrorEventArgs args) => OnEvent(sender, args);
	}
}
