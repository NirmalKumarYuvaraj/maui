using System;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// Arranges CollectionView items in equal-width columns or equal-height rows with independently measured lengths.
	/// </summary>
	/// <remarks>
	/// Each item is placed in the shortest lane. Requires <see cref="ItemSizingStrategy.MeasureAllItems"/>
	/// and a finite cross-axis constraint. Grouping, snapping, interactive reordering, and legacy
	/// CollectionView handlers are not supported. Native measurement corrections can change lane assignments.
	/// </remarks>
	public class StaggeredItemsLayout : ItemsLayout
	{
		/// <summary>Bindable property for <see cref="Span"/>.</summary>
		public static readonly BindableProperty SpanProperty =
			BindableProperty.Create(nameof(Span), typeof(int), typeof(StaggeredItemsLayout), 1,
				validateValue: static (bindable, value) => (int)value >= 1);

		/// <summary>Bindable property for <see cref="HorizontalItemSpacing"/>.</summary>
		public static readonly BindableProperty HorizontalItemSpacingProperty =
			BindableProperty.Create(nameof(HorizontalItemSpacing), typeof(double), typeof(StaggeredItemsLayout), 0d,
				validateValue: static (bindable, value) => IsValidSpacing((double)value));

		/// <summary>Bindable property for <see cref="VerticalItemSpacing"/>.</summary>
		public static readonly BindableProperty VerticalItemSpacingProperty =
			BindableProperty.Create(nameof(VerticalItemSpacing), typeof(double), typeof(StaggeredItemsLayout), 0d,
				validateValue: static (bindable, value) => IsValidSpacing((double)value));

		/// <summary>Initializes a staggered layout with the specified scrolling orientation.</summary>
		/// <param name="orientation">The scrolling orientation.</param>
		public StaggeredItemsLayout([Parameter("Orientation")] ItemsLayoutOrientation orientation) : base(orientation)
		{
		}

		/// <summary>Initializes a staggered layout with the specified span and scrolling orientation.</summary>
		/// <param name="span">The number of columns or rows. Must be at least one.</param>
		/// <param name="orientation">The scrolling orientation.</param>
		/// <exception cref="ArgumentOutOfRangeException"><paramref name="span"/> is less than one.</exception>
		public StaggeredItemsLayout(int span, [Parameter("Orientation")] ItemsLayoutOrientation orientation) : base(orientation)
		{
			if (span < 1)
				throw new ArgumentOutOfRangeException(nameof(span), span, "Span must be at least one.");

			Span = span;
		}

		/// <summary>Gets or sets the number of columns for vertical scrolling, or rows for horizontal scrolling.</summary>
		/// <value>A value of at least one. The default is one.</value>
		public int Span
		{
			get => (int)GetValue(SpanProperty);
			set => SetValue(SpanProperty, value);
		}

		/// <summary>Gets or sets the horizontal gap between items, in device-independent units.</summary>
		/// <value>A finite, nonnegative value. The default is zero.</value>
		public double HorizontalItemSpacing
		{
			get => (double)GetValue(HorizontalItemSpacingProperty);
			set => SetValue(HorizontalItemSpacingProperty, value);
		}

		/// <summary>Gets or sets the vertical gap between items, in device-independent units.</summary>
		/// <value>A finite, nonnegative value. The default is zero.</value>
		public double VerticalItemSpacing
		{
			get => (double)GetValue(VerticalItemSpacingProperty);
			set => SetValue(VerticalItemSpacingProperty, value);
		}

		static bool IsValidSpacing(double value) => value >= 0 && !double.IsInfinity(value);

		internal static void ValidateConfiguration(ItemsView? itemsView, bool legacyHandler = false)
		{
			if (itemsView is not StructuredItemsView { ItemsLayout: StaggeredItemsLayout layout } structured)
				return;

			if (legacyHandler)
				throw new NotSupportedException("StaggeredItemsLayout requires the current CollectionView handler. Remove the legacy handler registration.");

			if (structured is GroupableItemsView { IsGrouped: true })
				throw new NotSupportedException("StaggeredItemsLayout does not support grouping. Set IsGrouped to false.");

			if (structured.ItemSizingStrategy != ItemSizingStrategy.MeasureAllItems)
				throw new NotSupportedException("StaggeredItemsLayout requires ItemSizingStrategy.MeasureAllItems.");

			if (layout.SnapPointsType != SnapPointsType.None)
				throw new NotSupportedException("StaggeredItemsLayout does not support snapping. Set SnapPointsType to None.");

			if (structured is ReorderableItemsView { CanReorderItems: true })
				throw new NotSupportedException("StaggeredItemsLayout does not support interactive reordering. Set CanReorderItems to false.");
		}
	}
}
