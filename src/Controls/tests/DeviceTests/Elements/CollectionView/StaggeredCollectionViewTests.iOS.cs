using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Items2;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using UIKit;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	[Collection(RunInNewWindowCollection)]
	[Category(TestCategory.CollectionView)]
	public class StaggeredCollectionViewTests : ControlsHandlerTestBase
	{
		void SetupBuilder()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<CollectionView, CollectionViewHandler2>();
				handlers.AddHandler<Label, LabelHandler>();
				handlers.AddHandler<Grid, LayoutHandler>();
				handlers.AddHandler<ContentPage, PageHandler>();
				handlers.AddHandler<Window, WindowHandlerStub>();
			}));
		}

		[Theory]
		[InlineData(ItemsLayoutOrientation.Vertical)]
		[InlineData(ItemsLayoutOrientation.Horizontal)]
		public Task PreferredSizeRepositionsDownstreamItemsAndKeepsLaneConstraint(ItemsLayoutOrientation orientation)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				bool horizontal = orientation == ItemsLayoutOrientation.Horizontal;
				using var layout = new StaggeredItemsViewLayout2(new StaggeredItemsLayout(2, orientation)
				{
					HorizontalItemSpacing = 8,
					VerticalItemSpacing = 8
				}, new LayoutHeaderFooterInfo());
				using var source = new CountSource(1000);
				using var native = new UICollectionView(new CGRect(0, 0, 300, 300), layout) { DataSource = source };
				layout.PrepareLayout();

				var path = NSIndexPath.FromItemSection(0, 0);
				var original = layout.LayoutAttributesForItem(path);
				var preferred = (UICollectionViewLayoutAttributes)original.Copy();
				preferred.Size = horizontal ? new CGSize(120, 146) : new CGSize(146, 120);
				Assert.True(layout.ShouldInvalidateLayout(preferred, original));
				layout.InvalidateLayout(layout.GetInvalidationContext(preferred, original));
				layout.PrepareLayout();

				var first = layout.LayoutAttributesForItem(path).Frame;
				var third = layout.LayoutAttributesForItem(NSIndexPath.FromItemSection(2, 0)).Frame;
				Assert.Equal(120, horizontal ? first.Width : first.Height, 2);
				Assert.Equal(146, horizontal ? first.Height : first.Width, 2);
				Assert.Equal(154, horizontal ? third.Y : third.X, 2);
				Assert.Equal(52, horizontal ? third.X : third.Y, 2);
				Assert.InRange(layout.LayoutAttributesForElementsInRect(new CGRect(0, 0, 300, 300)).Length, 1, 30);
			});
		}

		[Theory]
		[InlineData(ItemsLayoutOrientation.Vertical)]
		[InlineData(ItemsLayoutOrientation.Horizontal)]
		public Task SupplementaryViewsSpanTheCrossAxisEvenWithNoItems(ItemsLayoutOrientation orientation)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				bool horizontal = orientation == ItemsLayoutOrientation.Horizontal;
				using var layout = new StaggeredItemsViewLayout2(new StaggeredItemsLayout(3, orientation),
					new LayoutHeaderFooterInfo { HasHeader = true, HasFooter = true });
				using var source = new CountSource(0);
				using var native = new UICollectionView(new CGRect(0, 0, 300, 300), layout) { DataSource = source };
				layout.PrepareLayout();
				var path = NSIndexPath.FromItemSection(0, 0);
				var header = layout.LayoutAttributesForSupplementaryView(UICollectionElementKindSectionKey.Header, path);
				var footer = layout.LayoutAttributesForSupplementaryView(UICollectionElementKindSectionKey.Footer, path);
				Assert.Equal(300, horizontal ? header.Size.Height : header.Size.Width, 2);
				Assert.Equal(horizontal ? header.Frame.Right : header.Frame.Bottom,
					horizontal ? footer.Frame.X : footer.Frame.Y);
				Assert.Equal(2, layout.LayoutAttributesForElementsInRect(new CGRect(0, 0, 300, 300)).Length);
			});
		}

		[Theory]
		[InlineData(ItemsLayoutOrientation.Vertical, FlowDirection.LeftToRight)]
		[InlineData(ItemsLayoutOrientation.Horizontal, FlowDirection.LeftToRight)]
		[InlineData(ItemsLayoutOrientation.Vertical, FlowDirection.RightToLeft)]
		[InlineData(ItemsLayoutOrientation.Horizontal, FlowDirection.RightToLeft)]
		public async Task CurrentHandlerSelfSizesVirtualizesAndScrollsAfterSourceUpdates(ItemsLayoutOrientation orientation, FlowDirection flowDirection)
		{
			SetupBuilder();
			bool horizontal = orientation == ItemsLayoutOrientation.Horizontal;
			var items = new ObservableCollection<double>();
			for (int i = 0; i < 400; i++)
				items.Add(40 + i % 3 * 40);
			int created = 0;
			var collection = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 300,
				FlowDirection = flowDirection,
				ItemSizingStrategy = ItemSizingStrategy.MeasureAllItems,
				ItemsLayout = new StaggeredItemsLayout(2, orientation),
				ItemsSource = items,
				ItemTemplate = new DataTemplate(() =>
				{
					created++;
					var label = new Label { Text = "Tile" };
					label.SetBinding(horizontal ? VisualElement.WidthRequestProperty : VisualElement.HeightRequestProperty, ".");
					return label;
				})
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collection, async handler =>
			{
				var native = handler.Controller.CollectionView;
				await AssertEventually(() =>
				{
					var first = native.CellForItem(NSIndexPath.FromItemSection(0, 0));
					var second = native.CellForItem(NSIndexPath.FromItemSection(1, 0));
					return first is not null && second is not null &&
						Math.Abs((horizontal ? first.Frame.Width : first.Frame.Height) - 40) < 1 &&
						Math.Abs((horizontal ? second.Frame.Width : second.Frame.Height) - 80) < 1;
				});
				Assert.InRange(created, 1, 100);
				Assert.Equal(horizontal ? UICollectionViewScrollDirection.Horizontal : UICollectionViewScrollDirection.Vertical,
					handler.Controller.GetScrollDirection());

				items.Insert(0, 110);
				items.RemoveAt(2);
				items.Move(3, 5);
				items[1] = 90;
				collection.ScrollTo(300, position: ScrollToPosition.Start, animate: false);
				await AssertEventually(() => native.CellForItem(NSIndexPath.FromItemSection(300, 0)) is not null);
				Assert.True(created < items.Count);
				collection.ScrollTo(302, position: ScrollToPosition.End, animate: true);
				await AssertEventually(() =>
				{
					var target = native.CellForItem(NSIndexPath.FromItemSection(302, 0));
					return target is not null && Math.Abs(horizontal
						? target.Frame.Right - native.Bounds.Right
						: target.Frame.Bottom - native.Bounds.Bottom) < 1;
				});
				collection.ScrollTo(200, position: ScrollToPosition.Center, animate: false);
				await AssertEventually(() =>
				{
					var target = native.CellForItem(NSIndexPath.FromItemSection(200, 0));
					return target is not null && Math.Abs(horizontal
						? target.Frame.GetMidX() - native.Bounds.GetMidX()
						: target.Frame.GetMidY() - native.Bounds.GetMidY()) < 1;
				});

				var spec = (StaggeredItemsLayout)collection.ItemsLayout;
				spec.Span = 3;
				spec.HorizontalItemSpacing = 6;
				spec.VerticalItemSpacing = 10;
				await AssertEventually(() => native.VisibleCells.Length > 0);
				Assert.IsType<StaggeredItemsViewLayout2>(native.CollectionViewLayout);
			});
		}

		[Fact]
		public async Task UnsupportedRuntimeChangesAreRejectedAndCanBeRepaired()
		{
			SetupBuilder();
			var layout = new StaggeredItemsLayout(2, ItemsLayoutOrientation.Vertical);
			var collection = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 300,
				ItemSizingStrategy = ItemSizingStrategy.MeasureAllItems,
				ItemsLayout = layout,
				ItemsSource = new[] { "One", "Two" }
			};
			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collection, handler =>
			{
				Assert.Throws<NotSupportedException>(() => collection.IsGrouped = true);
				collection.IsGrouped = false;
				Assert.Throws<NotSupportedException>(() => collection.CanReorderItems = true);
				collection.CanReorderItems = false;
				Assert.Throws<NotSupportedException>(() => collection.ItemSizingStrategy = ItemSizingStrategy.MeasureFirstItem);
				collection.ItemSizingStrategy = ItemSizingStrategy.MeasureAllItems;
				Assert.Throws<NotSupportedException>(() => layout.SnapPointsType = SnapPointsType.Mandatory);
				layout.SnapPointsType = SnapPointsType.None;
				Assert.Same(layout, collection.ItemsLayout);
				Assert.IsType<StaggeredItemsViewLayout2>(handler.Controller.CollectionView.CollectionViewLayout);
			});
		}

		[Fact]
		public async Task RejectedLayoutReplacementCanRecoverThroughItsOwnProperties()
		{
			SetupBuilder();
			var collection = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 300,
				ItemSizingStrategy = ItemSizingStrategy.MeasureAllItems,
				ItemsSource = new[] { "One", "Two" }
			};
			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collection, handler =>
			{
				var layout = new StaggeredItemsLayout(2, ItemsLayoutOrientation.Vertical)
				{
					SnapPointsType = SnapPointsType.Mandatory
				};
				var previous = handler.Controller.CollectionView.CollectionViewLayout;
				Assert.Throws<NotSupportedException>(() => collection.ItemsLayout = layout);
				Assert.Same(previous, handler.Controller.CollectionView.CollectionViewLayout);
				layout.SnapPointsType = SnapPointsType.None;
				Assert.IsType<StaggeredItemsViewLayout2>(handler.Controller.CollectionView.CollectionViewLayout);
				previous = handler.Controller.CollectionView.CollectionViewLayout;
				layout.Span = 3;
				Assert.NotSame(previous, handler.Controller.CollectionView.CollectionViewLayout);
			});
		}

		[Fact]
		public Task ExplicitLegacyHandlerRejectsStaggeredLayout()
		{
			SetupBuilder();
			return InvokeOnMainThreadAsync(() =>
			{
				var collection = new CollectionView
				{
					ItemSizingStrategy = ItemSizingStrategy.MeasureAllItems,
					ItemsLayout = new StaggeredItemsLayout(2, ItemsLayoutOrientation.Vertical)
				};
#pragma warning disable CS0618 // This verifies the opt-in legacy-handler guard.
				var error = Assert.Throws<NotSupportedException>(() =>
					CreateHandler<Microsoft.Maui.Controls.Handlers.Items.CollectionViewHandler>(collection));
#pragma warning restore CS0618
				Assert.Contains("current CollectionView handler", error.Message);
			});
		}

		[Theory]
		[InlineData(ItemsLayoutOrientation.Vertical)]
		[InlineData(ItemsLayoutOrientation.Horizontal)]
		public Task UnboundedCrossAxisFailsClearlyButInitialZeroSizeIsAllowed(ItemsLayoutOrientation orientation)
		{
			SetupBuilder();
			return InvokeOnMainThreadAsync(() =>
			{
				bool horizontal = orientation == ItemsLayoutOrientation.Horizontal;
				var collection = new CollectionView
				{
					ItemSizingStrategy = ItemSizingStrategy.MeasureAllItems,
					ItemsLayout = new StaggeredItemsLayout(2, orientation),
					ItemsSource = new[] { "One", "Two" }
				};
				var handler = CreateHandler<CollectionViewHandler2>(collection);
				var error = Assert.Throws<NotSupportedException>(() => handler.GetDesiredSize(
					horizontal ? 300 : double.PositiveInfinity, horizontal ? double.PositiveInfinity : 300));
				Assert.Contains("finite cross-axis", error.Message);
				handler.GetDesiredSize(0, 0);
				((IElementHandler)handler).DisconnectHandler();
			});
		}

		sealed class CountSource : UICollectionViewDataSource
		{
			readonly int _count;
			internal CountSource(int count) => _count = count;
			public override nint GetItemsCount(UICollectionView collectionView, nint section) => _count;
			public override UICollectionViewCell GetCell(UICollectionView collectionView, NSIndexPath indexPath)
				=> throw new InvalidOperationException("Geometry queries must not realize a cell.");
		}
	}
}
