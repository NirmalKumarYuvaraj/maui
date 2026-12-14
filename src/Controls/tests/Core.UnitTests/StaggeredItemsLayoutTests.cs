using System;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class StaggeredItemsLayoutTests : BaseTestFixture
	{
		[Theory]
		[InlineData("VerticalStaggered", ItemsLayoutOrientation.Vertical, 1)]
		[InlineData("HorizontalStaggered", ItemsLayoutOrientation.Horizontal, 1)]
		[InlineData("VerticalStaggered, 3", ItemsLayoutOrientation.Vertical, 3)]
		[InlineData("HorizontalStaggered,\t2", ItemsLayoutOrientation.Horizontal, 2)]
		public void ConvertsAndRoundTrips(string value, ItemsLayoutOrientation orientation, int span)
		{
			var converter = new ItemsLayoutTypeConverter();
			var layout = Assert.IsType<StaggeredItemsLayout>(converter.ConvertFromInvariantString(value));
			Assert.Equal(orientation, layout.Orientation);
			Assert.Equal(span, layout.Span);
			Assert.Equal($"{orientation}Staggered,{span}", converter.ConvertToInvariantString(layout));
		}

		[Theory]
		[InlineData("VerticalStaggered,")]
		[InlineData("HorizontalStaggered;2")]
		[InlineData("VerticalStaggeredSuffix")]
		public void RejectsMalformedShortcuts(string value)
		{
			Assert.Throws<InvalidOperationException>(() => new ItemsLayoutTypeConverter().ConvertFromInvariantString(value));
		}

		[Theory]
		[InlineData("VerticalStaggered,two")]
		[InlineData("HorizontalStaggered,1.5")]
		[InlineData("VerticalStaggered,2,3")]
		[InlineData("HorizontalStaggered,-1")]
		public void RejectsMalformedSpan(string value)
		{
			Assert.Throws<FormatException>(() => new ItemsLayoutTypeConverter().ConvertFromInvariantString(value));
		}

		[Theory]
		[InlineData(0)]
		[InlineData(-1)]
		public void RejectsInvalidSpanWithoutChangingLayout(int span)
		{
			var layout = new StaggeredItemsLayout(2, ItemsLayoutOrientation.Vertical);
			layout.Span = span;
			Assert.Equal(2, layout.Span);
			Assert.Throws<ArgumentOutOfRangeException>(() => new StaggeredItemsLayout(span, ItemsLayoutOrientation.Vertical));
		}

		[Theory]
		[InlineData(-1d)]
		[InlineData(double.NaN)]
		[InlineData(double.PositiveInfinity)]
		[InlineData(double.NegativeInfinity)]
		public void RejectsInvalidSpacingWithoutChangingLayout(double spacing)
		{
			var layout = new StaggeredItemsLayout(ItemsLayoutOrientation.Vertical)
			{
				HorizontalItemSpacing = 4,
				VerticalItemSpacing = 8
			};
			layout.HorizontalItemSpacing = spacing;
			layout.VerticalItemSpacing = spacing;
			Assert.Equal(4, layout.HorizontalItemSpacing);
			Assert.Equal(8, layout.VerticalItemSpacing);
		}

		[Fact]
		public void RejectsUnsupportedConfigurationAndAllowsRecovery()
		{
			var layout = new StaggeredItemsLayout(2, ItemsLayoutOrientation.Vertical);
			var collection = new CollectionView { ItemsLayout = layout };
			StaggeredItemsLayout.ValidateConfiguration(collection);

			collection.IsGrouped = true;
			Assert.Throws<NotSupportedException>(() => StaggeredItemsLayout.ValidateConfiguration(collection));
			collection.IsGrouped = false;

			collection.ItemSizingStrategy = ItemSizingStrategy.MeasureFirstItem;
			Assert.Throws<NotSupportedException>(() => StaggeredItemsLayout.ValidateConfiguration(collection));
			collection.ItemSizingStrategy = ItemSizingStrategy.MeasureAllItems;

			layout.SnapPointsType = SnapPointsType.Mandatory;
			Assert.Throws<NotSupportedException>(() => StaggeredItemsLayout.ValidateConfiguration(collection));
			layout.SnapPointsType = SnapPointsType.None;

			collection.CanReorderItems = true;
			Assert.Throws<NotSupportedException>(() => StaggeredItemsLayout.ValidateConfiguration(collection));
			collection.CanReorderItems = false;

			Assert.Throws<NotSupportedException>(() => StaggeredItemsLayout.ValidateConfiguration(collection, legacyHandler: true));
			StaggeredItemsLayout.ValidateConfiguration(collection);
		}

		[Fact]
		public void DoesNotRestrictExistingLayouts()
		{
			var collection = new CollectionView
			{
				ItemsLayout = new GridItemsLayout(2, ItemsLayoutOrientation.Vertical) { SnapPointsType = SnapPointsType.Mandatory },
				IsGrouped = true,
				CanReorderItems = true,
				ItemSizingStrategy = ItemSizingStrategy.MeasureFirstItem
			};
			StaggeredItemsLayout.ValidateConfiguration(collection, legacyHandler: true);
		}
	}
}
