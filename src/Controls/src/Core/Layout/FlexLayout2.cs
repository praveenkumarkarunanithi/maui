#nullable disable
using System;
using Microsoft.Maui.Layouts;

namespace Microsoft.Maui.Controls
{
	/// <summary>An opt-in flex layout with updated measurement and gap behavior.</summary>
	/// <remarks><see cref="FlexLayout"/> remains the default. Use this type explicitly to opt in.</remarks>
	public class FlexLayout2 : FlexLayout
	{
		readonly FlexLayoutManager2 _manager;

		/// <summary>Initializes a new <see cref="FlexLayout2"/>.</summary>
		public FlexLayout2()
		{
			_manager = new(this);
		}

		/// <summary>Bindable property for <see cref="RowGap"/>.</summary>
		public static readonly BindableProperty RowGapProperty = BindableProperty.Create(
			nameof(RowGap), typeof(double), typeof(FlexLayout2), 0d,
			validateValue: IsValidGap, propertyChanged: OnGapChanged);

		/// <summary>Bindable property for <see cref="ColumnGap"/>.</summary>
		public static readonly BindableProperty ColumnGapProperty = BindableProperty.Create(
			nameof(ColumnGap), typeof(double), typeof(FlexLayout2), 0d,
			validateValue: IsValidGap, propertyChanged: OnGapChanged);

		/// <summary>Gets or sets the minimum spacing between adjacent rows, in device-independent units.</summary>
		/// <remarks>The default is 0. Values must be between 0 and <see cref="float.MaxValue"/>.</remarks>
		public double RowGap
		{
			get => (double)GetValue(RowGapProperty);
			set => SetValue(RowGapProperty, value);
		}

		/// <summary>Gets or sets the minimum spacing between adjacent columns, in device-independent units.</summary>
		/// <remarks>The default is 0. Values must be between 0 and <see cref="float.MaxValue"/>.</remarks>
		public double ColumnGap
		{
			get => (double)GetValue(ColumnGapProperty);
			set => SetValue(ColumnGapProperty, value);
		}

		internal override FlexLayoutManager2 IndependentManager => _manager;

		/// <inheritdoc/>
		protected override ILayoutManager CreateLayoutManager() => _manager;

		static bool IsValidGap(BindableObject bindable, object value)
		{
			var gap = (double)value;
			return gap >= 0 && gap <= float.MaxValue && !double.IsNaN(gap);
		}

		static void OnGapChanged(BindableObject bindable, object oldValue, object newValue)
		{
			var layout = (FlexLayout2)bindable;
			layout._manager.RowGap = layout.RowGap;
			layout._manager.ColumnGap = layout.ColumnGap;
			layout.InvalidateMeasure();
		}
	}
}
