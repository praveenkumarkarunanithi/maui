#nullable enable
using System;
using System.ComponentModel;
using System.Globalization;
using Microsoft.Maui.Converters;
using Microsoft.Maui.Layouts;

namespace Microsoft.Maui.Controls;

/// <summary>Specifies the grow factor, shrink factor, and basis of a FlexLayout child.</summary>
[TypeConverter(typeof(FlexTypeConverter))]
public readonly struct Flex : IEquatable<Flex>
{
	readonly float? _shrink;

	/// <summary>Initializes the sizing shorthand with nonnegative, finite factors and basis.</summary>
	public Flex(float grow, float shrink, FlexBasis basis)
	{
		if (!float.IsFinite(grow) || grow < 0)
			throw new ArgumentOutOfRangeException(nameof(grow));
		if (!float.IsFinite(shrink) || shrink < 0)
			throw new ArgumentOutOfRangeException(nameof(shrink));
		if (!float.IsFinite(basis.Length))
			throw new ArgumentOutOfRangeException(nameof(basis));

		Grow = grow;
		_shrink = shrink;
		Basis = basis;
	}

	/// <summary>Gets the factor for distributing available space. The default is zero.</summary>
	public float Grow { get; }

	/// <summary>Gets the factor for shrinking when space is limited. The default is one.</summary>
	public float Shrink => _shrink ?? 1f;

	/// <summary>Gets the initial size along the main axis. The default is <see cref="FlexBasis.Auto"/>.</summary>
	public FlexBasis Basis { get; }

	/// <inheritdoc/>
	public bool Equals(Flex other) => Grow == other.Grow && Shrink == other.Shrink && Basis == other.Basis;

	/// <inheritdoc/>
	public override bool Equals(object? obj) => obj is Flex other && Equals(other);

	/// <inheritdoc/>
	public override int GetHashCode() => HashCode.Combine(Grow, Shrink, Basis);

	/// <summary>Returns whether both values specify the same sizing parameters.</summary>
	public static bool operator ==(Flex left, Flex right) => left.Equals(right);

	/// <summary>Returns whether the values specify different sizing parameters.</summary>
	public static bool operator !=(Flex left, Flex right) => !(left == right);

	/// <summary>Returns the sizing parameters in grow, shrink, basis order.</summary>
	public override string ToString() =>
		FormattableString.Invariant($"{Grow} {Shrink} {FlexTypeConverter.BasisConverter.ConvertToInvariantString(Basis)}");
}

/// <summary>Converts a whitespace-separated <c>grow shrink basis</c> value to <see cref="Flex"/>.</summary>
public class FlexTypeConverter : TypeConverter
{
	internal static readonly FlexBasisTypeConverter BasisConverter = new();

	/// <inheritdoc/>
	public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType) =>
		sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);

	/// <inheritdoc/>
	public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
	{
		if (value is not string text)
			return base.ConvertFrom(context, culture, value);

		var remaining = text.AsSpan().Trim();
		var growText = ReadComponent(ref remaining);
		var shrinkText = ReadComponent(ref remaining);
		var basisText = ReadComponent(ref remaining);
		if (!remaining.IsEmpty || basisText.IsEmpty || !TryReadFactor(growText, out float grow) || !TryReadFactor(shrinkText, out float shrink))
			throw new FormatException("Expected three flex sizing components: nonnegative finite grow and shrink factors, followed by a flex basis.");

		return new Flex(grow, shrink, (FlexBasis)BasisConverter.ConvertFromInvariantString(basisText.ToString())!);
	}

	static bool TryReadFactor(ReadOnlySpan<char> component, out float value) =>
		float.TryParse(component, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && float.IsFinite(value) && value >= 0;

	static ReadOnlySpan<char> ReadComponent(ref ReadOnlySpan<char> remaining)
	{
		int length = 0;
		while (length < remaining.Length && !char.IsWhiteSpace(remaining[length]))
			length++;

		var component = remaining[..length];
		remaining = remaining[length..].TrimStart();
		return component;
	}
}
