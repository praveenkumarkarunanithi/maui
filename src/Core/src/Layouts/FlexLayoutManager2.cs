#nullable enable
using System;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Primitives;

namespace Microsoft.Maui.Layouts
{
	internal sealed class FlexLayoutManager2(IFlexLayout layout) : LayoutManager(layout)
	{
		Item[] _items = [];
		Line[] _lines = [];
		Measurement[] _measurements = [];
		Rect[] _frames = [];
		ShrinkWeight[] _shrinkWeights = [];
		int _frameCount;
		int _measurementCount;
		int _childrenVersion;
		int _pendingMeasureLines;
		bool _measuredVertically;
		Size _measuredGaps;

		public double RowGap { get; set; }
		public double ColumnGap { get; set; }

		public override Size Measure(double widthConstraint, double heightConstraint)
		{
			var padding = layout.Padding;
			double width = layout.Width;
			double height = layout.Height;
			double minWidth = layout.MinimumWidth;
			double minHeight = layout.MinimumHeight;
			double maxWidth = layout.MaximumWidth;
			double maxHeight = layout.MaximumHeight;
			double availableWidth = ResolveConstraints(widthConstraint, width, widthConstraint, minWidth, maxWidth);
			double availableHeight = ResolveConstraints(heightConstraint, height, heightConstraint, minHeight, maxHeight);
			var content = Calculate(availableWidth - padding.HorizontalThickness,
				availableHeight - padding.VerticalThickness, measure: true);

			return new Size(
				ResolveConstraints(widthConstraint, width, content.Width + padding.HorizontalThickness, minWidth, maxWidth),
				ResolveConstraints(heightConstraint, height, content.Height + padding.VerticalThickness, minHeight, maxHeight));
		}

		public override Size ArrangeChildren(Rect bounds)
		{
			var padding = layout.Padding;
			int version = _childrenVersion;
			Calculate(bounds.Width - padding.HorizontalThickness, bounds.Height - padding.VerticalThickness, measure: false);
			double left = bounds.X + padding.Left;
			double top = bounds.Y + padding.Top;
			for (int i = 0; i < _frameCount && version == _childrenVersion; i++)
			{
				var child = layout[i];
				if (child.Visibility != Visibility.Collapsed)
					child.Arrange(_frames[i].Offset(left, top));
			}

			return bounds.Size;
		}

		internal void ChildrenChanged()
		{
			_childrenVersion++;
			_frameCount = 0;
			_measurementCount = 0;
			_pendingMeasureLines = 0;
		}

		internal Rect GetFrame(IView view)
		{
			if (_pendingMeasureLines > 0)
			{
				PlaceItems(_pendingMeasureLines, 0, 0, _measuredGaps.Width, _measuredGaps.Height,
					0, _measuredVertically, FlexWrap.NoWrap, measure: true);
				_pendingMeasureLines = 0;
			}

			for (int i = 0; i < _frameCount; i++)
			{
				if (ReferenceEquals(layout[i], view))
					return _frames[i];
			}
			return Rect.Zero;
		}

		internal Size Calculate(double width, double height, bool measure)
		{
			bool vertical = layout.Direction is FlexDirection.Column or FlexDirection.ColumnReverse;
			double mainLimit = Math.Max(0, vertical ? height : width);
			double crossLimit = Math.Max(0, vertical ? width : height);
			double mainGap = vertical ? RowGap : ColumnGap;
			double crossGap = vertical ? ColumnGap : RowGap;
			var wrapMode = layout.Wrap;
			bool wrap = wrapMode != FlexWrap.NoWrap && !double.IsPositiveInfinity(mainLimit);
			int count = layout.Count;
			EnsureCapacity(ref _items, count);
			EnsureCapacity(ref _frames, count);
			EnsureCapacity(ref _measurements, count);
			if (measure)
				_measurementCount = 0;

			int itemCount = CollectItems(count, mainLimit, crossLimit, vertical, measure);
			int lineCount = 0;
			double desiredMain = 0;
			double desiredCross = 0;
			int first = 0;
			Line line = default;
#if ANDROID || WINDOWS
			// Keep the legacy sub-pixel allowance for platform DPI rounding.
			const double wrapTolerance = 0.1;
#else
			const double wrapTolerance = 0;
#endif
			for (int i = 0; i < itemCount; i++)
			{
				ref var item = ref _items[i];
				double outerMain = item.Main + item.MainLeading + item.MainTrailing;
				if (wrap && i > first && line.Main + mainGap + outerMain > mainLimit + wrapTolerance)
				{
					FinishLine(first, i, line, mainLimit, vertical, ref lineCount, ref desiredMain, ref desiredCross);
					first = i;
					line = default;
				}
				line.Main += outerMain + (i == first ? 0 : mainGap);
				line.Grow += item.Grow;
				line.Shrink += item.Shrink * item.Main;
				if (item.Main > 0)
					line.MaxShrink = Math.Max(line.MaxShrink, item.Shrink);
			}
			if (itemCount > first)
				FinishLine(first, itemCount, line, mainLimit, vertical, ref lineCount, ref desiredMain, ref desiredCross);
			desiredCross += Math.Max(0, lineCount - 1) * crossGap;

			if (measure)
			{
				// Desired size comes from line extents. Build measurement frames only for IFlexLayout callers that ask for them.
				_pendingMeasureLines = lineCount;
				_measuredVertically = vertical;
				_measuredGaps = new Size(mainGap, crossGap);
			}
			else
			{
				_pendingMeasureLines = 0;
				PlaceItems(lineCount, mainLimit, crossLimit, mainGap, crossGap, desiredCross, vertical, wrapMode, measure: false);
			}
			_frameCount = count;
			_measurementCount = count;
			return vertical ? new Size(desiredCross, desiredMain) : new Size(desiredMain, desiredCross);
		}

		int CollectItems(int count, double mainLimit, double crossLimit, bool vertical, bool measure)
		{
			int itemCount = 0;
			int previousOrder = int.MinValue;
			bool sorted = true;
			var alignItems = measure ? FlexAlignItems.Start : layout.AlignItems;
			for (int i = 0; i < count; i++)
			{
				var child = layout[i];
				if (child.Visibility == Visibility.Collapsed)
				{
					_frames[i] = Rect.Zero;
					_measurements[i] = default;
					continue;
				}

				double width = child.Width;
				double height = child.Height;
				if (child is IFlexLayout { Position: FlexPosition.Absolute })
				{
					_frames[i] = new Rect(0, 0, IsExplicit(width) ? width : 0, IsExplicit(height) ? height : 0);
					_measurements[i] = default;
					continue;
				}

				double mainRequest = vertical ? height : width;
				double crossRequest = vertical ? width : height;
				double explicitCross = IsExplicit(crossRequest) ? crossRequest : double.NaN;
				var margin = child.Margin;
				double mainOffer = Math.Max(0, mainLimit - (vertical ? margin.VerticalThickness : margin.HorizontalThickness));
				double crossOffer = Math.Max(0, crossLimit - (vertical ? margin.HorizontalThickness : margin.VerticalThickness));
				if (!double.IsNaN(explicitCross))
					crossOffer = Math.Min(crossOffer, explicitCross);

				ref var cache = ref _measurements[i];
				bool hasMeasurement = i < _measurementCount && cache.Valid;
				bool isImage = child is IImage;
				double offerMain = isImage ? double.PositiveInfinity : mainOffer;
				double offerCross = isImage ? double.PositiveInfinity : crossOffer;
				if (measure || (hasMeasurement && NeedsNewBasis(cache, vertical, offerMain, offerCross)))
				{
					// Preserve the intrinsic first measurement used by the legacy image path.
					var natural = MeasureChild(child, vertical, offerMain, offerCross);
					cache = new Measurement(natural, offerMain, offerCross, vertical);
				}
				else if (!hasMeasurement)
				{
					// An arrange-only pass can still use a request or the child's last desired size.
					cache = new Measurement(child.DesiredSize, double.NaN, double.NaN, vertical);
				}

				double naturalMain = vertical ? cache.Natural.Height : cache.Natural.Width;
				double naturalCross = vertical ? cache.Natural.Width : cache.Natural.Height;
				double main = IsExplicit(mainRequest) ? mainRequest : naturalMain;
				var basis = layout.GetBasis(child);
				bool hasBasis = !basis.IsAuto && (!basis.IsRelative || !double.IsPositiveInfinity(mainLimit));
				if (hasBasis)
				{
					double length = basis.IsRelative ? mainLimit * basis.Length : basis.Length;
					main = length - (vertical ? margin.VerticalThickness : margin.HorizontalThickness);
				}

				int order = layout.GetOrder(child);
				sorted &= order >= previousOrder;
				previousOrder = order;
				var align = measure ? FlexAlignSelf.Auto : layout.GetAlignSelf(child);
				_items[itemCount++] = new Item
				{
					Index = i,
					Order = order,
					Main = Math.Max(0, main),
					Cross = Math.Max(0, double.IsNaN(explicitCross) ? naturalCross : explicitCross),
					NaturalMain = naturalMain,
					CrossOffer = crossOffer,
					ExplicitCross = !double.IsNaN(explicitCross),
					HasBasis = hasBasis,
					Grow = Weight(layout.GetGrow(child)),
					Shrink = Weight(layout.GetShrink(child)),
					MainLeading = vertical ? margin.Top : margin.Left,
					MainTrailing = vertical ? margin.Bottom : margin.Right,
					CrossLeading = vertical ? margin.Left : margin.Top,
					CrossTrailing = vertical ? margin.Right : margin.Bottom,
					Align = align == FlexAlignSelf.Auto ? alignItems : (FlexAlignItems)align
				};
			}

			if (!sorted)
				Array.Sort(_items, 0, itemCount);
			return itemCount;
		}

		static bool NeedsNewBasis(in Measurement previous, bool vertical, double main, double cross)
		{
			if (previous.Vertical != vertical)
				return true;

			double measuredMain = vertical ? previous.Natural.Height : previous.Natural.Width;
			double measuredCross = vertical ? previous.Natural.Width : previous.Natural.Height;
			return (main != previous.InitialMainOffer && measuredMain >= Math.Min(main, previous.InitialMainOffer))
				|| (cross != previous.InitialCrossOffer && measuredCross >= Math.Min(cross, previous.InitialCrossOffer));
		}

		void FinishLine(int first, int end, Line line, double mainLimit, bool vertical,
			ref int lineCount, ref double desiredMain, ref double desiredCross)
		{
			double free = double.IsPositiveInfinity(mainLimit) ? 0 : mainLimit - line.Main;
			double growth = free > 0 && line.Grow > 0 ? free / line.Grow : 0;
			double reduction = free < 0 && line.Shrink > 0 ? ShrinkRatio(first, end, line, -free) : 0;
			line.First = first;
			line.End = end;

			for (int i = first; i < end; i++)
			{
				ref var item = ref _items[i];
				double basis = item.Main;
				item.Main = Math.Max(0, basis + growth * item.Grow - basis * Math.Min(1, reduction * item.Shrink));
				line.Main += item.Main - basis;
				ref var cache = ref _measurements[item.Index];
				bool needsAllocation = item.Main != basis || (item.HasBasis && item.Main != item.NaturalMain) || cache.UsedAllocation;
				if (needsAllocation)
				{
					if (cache.MainOffer != item.Main || cache.CrossOffer != item.CrossOffer)
					{
						cache.Last = MeasureChild(layout[item.Index], vertical, item.Main, item.CrossOffer);
						cache.MainOffer = item.Main;
						cache.CrossOffer = item.CrossOffer;
					}
					cache.UsedAllocation = true;
					if (!item.ExplicitCross)
						item.Cross = Math.Max(0, vertical ? cache.Last.Width : cache.Last.Height);
				}

				line.Cross = Math.Max(line.Cross, item.Cross + item.CrossLeading + item.CrossTrailing);
			}

			EnsureCapacity(ref _lines, lineCount + 1);
			_lines[lineCount++] = line;
			desiredMain = Math.Max(desiredMain, line.Main);
			desiredCross += line.Cross;
		}

		double ShrinkRatio(int first, int end, Line line, double deficit)
		{
			double ratio = deficit / line.Shrink;
			if (ratio * line.MaxShrink <= 1)
				return ratio;

			// When a child reaches zero, remove it from the weighted distribution.
			// Visit saturation thresholds in order instead of repeatedly rescanning the line.
			EnsureCapacity(ref _shrinkWeights, end - first);
			int count = 0;
			for (int i = first; i < end; i++)
			{
				ref var item = ref _items[i];
				if (item.Shrink > 0 && item.Main > 0)
					_shrinkWeights[count++] = new ShrinkWeight(item.Shrink, item.Main);
			}
			Array.Sort(_shrinkWeights, 0, count);
			double weight = line.Shrink;
			for (int i = 0; i < count; i++)
			{
				var item = _shrinkWeights[i];
				if (ratio * item.Factor <= 1)
					return ratio;
				deficit -= item.Size;
				weight -= item.Size * item.Factor;
				if (weight <= 0 || i == count - 1)
					return double.MaxValue;
				ratio = deficit / weight;
			}
			return ratio;
		}

		void PlaceItems(int lineCount, double mainLimit, double crossLimit, double mainGap, double crossGap,
			double desiredCross, bool vertical, FlexWrap wrap, bool measure)
		{
			bool boundedMain = !double.IsPositiveInfinity(mainLimit);
			bool boundedCross = !double.IsPositiveInfinity(crossLimit);
			bool reverse = !measure && layout.Direction is FlexDirection.RowReverse or FlexDirection.ColumnReverse;
			bool crossReverse = !measure && wrap == FlexWrap.Reverse;
			bool singleLine = wrap == FlexWrap.NoWrap;
			double lineGrowth = 0;
			double crossOffset = 0;
			double lineSpacing = 0;
			if (!measure && !singleLine && boundedCross && lineCount != 0)
			{
				double free = Math.Max(0, crossLimit - desiredCross);
				var align = layout.AlignContent;
				if (align == FlexAlignContent.Stretch)
					lineGrowth = free / lineCount;
				else
					(crossOffset, lineSpacing) = Distribute((FlexJustify)align, free, lineCount);
			}

			double cross = crossReverse ? (boundedCross ? crossLimit : desiredCross) - crossOffset : crossOffset;
			var justify = layout.JustifyContent;
			for (int l = 0; l < lineCount; l++)
			{
				var line = _lines[l];
				double lineCross = !measure && singleLine && boundedCross ? crossLimit : line.Cross + lineGrowth;
				double crossStart = crossReverse ? cross - lineCross : cross;
				double main = 0;
				double spacing = 0;
				if (!measure && boundedMain)
					(main, spacing) = Distribute(justify, Math.Max(0, mainLimit - line.Main), line.End - line.First);
				if (reverse)
					main = (boundedMain ? mainLimit : line.Main) - main;

				for (int i = line.First; i < line.End; i++)
				{
					ref var item = ref _items[i];
					double crossSize = item.Cross;
					double crossPosition = crossStart + item.CrossLeading;
					if (!measure)
					{
						double extra = lineCross - crossSize - item.CrossLeading - item.CrossTrailing;
						switch (item.Align)
						{
							case FlexAlignItems.Stretch when !item.ExplicitCross:
								crossSize = Math.Max(0, crossSize + extra);
								if (!singleLine || !boundedCross)
									break;
								ref var cache = ref _measurements[item.Index];
								if (cache.CrossOffer != crossSize)
								{
									cache.Last = MeasureChild(layout[item.Index], vertical, item.Main, crossSize);
									cache.MainOffer = item.Main;
									cache.CrossOffer = crossSize;
								}
								break;
							case FlexAlignItems.Center:
								crossPosition += extra / 2;
								break;
							case FlexAlignItems.End:
								crossPosition += extra;
								break;
						}
					}

					double mainPosition = reverse ? main - item.MainTrailing - item.Main : main + item.MainLeading;
					_frames[item.Index] = vertical
						? new Rect(crossPosition, mainPosition, crossSize, item.Main)
						: new Rect(mainPosition, crossPosition, item.Main, crossSize);
					double stride = item.MainLeading + item.Main + item.MainTrailing + mainGap + spacing;
					main += reverse ? -stride : stride;
				}

				double crossStride = lineCross + crossGap + lineSpacing;
				cross += crossReverse ? -crossStride : crossStride;
			}
		}

		static (double Offset, double Spacing) Distribute(FlexJustify align, double space, int count) => align switch
		{
			FlexJustify.Start => (0, 0),
			FlexJustify.Center => (space / 2, 0),
			FlexJustify.End => (space, 0),
			FlexJustify.SpaceBetween => (0, count > 1 ? space / (count - 1) : 0),
			FlexJustify.SpaceAround => (space / count / 2, space / count),
			FlexJustify.SpaceEvenly => (space / (count + 1), space / (count + 1)),
			_ => throw new ArgumentOutOfRangeException(nameof(align))
		};

		static Size MeasureChild(IView view, bool vertical, double main, double cross) =>
			vertical ? view.Measure(cross, main) : view.Measure(main, cross);

		static bool IsExplicit(double size) => Dimension.IsExplicitSet(size) && size >= 0;

		static double Weight(float value) => value > 0 ? Math.Min(float.MaxValue, value) : 0;

		static void EnsureCapacity<T>(ref T[] buffer, int length)
		{
			if (buffer.Length < length)
				Array.Resize(ref buffer, Math.Max(length, Math.Max(4, buffer.Length * 2)));
		}

		struct Item : IComparable<Item>
		{
			public int Index, Order;
			public double Main, Cross, NaturalMain, CrossOffer, Grow, Shrink;
			public double MainLeading, MainTrailing, CrossLeading, CrossTrailing;
			public bool ExplicitCross, HasBasis;
			public FlexAlignItems Align;

			public readonly int CompareTo(Item other) => Order == other.Order ? Index.CompareTo(other.Index) : Order.CompareTo(other.Order);
		}

		struct Line
		{
			public int First, End;
			public double Main, Cross, Grow, Shrink, MaxShrink;
		}

		struct Measurement(Size natural, double mainOffer, double crossOffer, bool vertical)
		{
			public readonly Size Natural = natural;
			public readonly bool Valid = true;
			public readonly bool Vertical = vertical;
			public readonly double InitialMainOffer = mainOffer;
			public readonly double InitialCrossOffer = crossOffer;
			public Size Last = natural;
			public double MainOffer = mainOffer;
			public double CrossOffer = crossOffer;
			public bool UsedAllocation;
		}

		readonly record struct ShrinkWeight(double Factor, double Size) : IComparable<ShrinkWeight>
		{
			public int CompareTo(ShrinkWeight other) => other.Factor.CompareTo(Factor);
		}
	}
}
