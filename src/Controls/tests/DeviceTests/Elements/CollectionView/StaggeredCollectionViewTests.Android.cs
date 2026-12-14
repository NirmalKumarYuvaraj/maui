using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using Android.Views;
using AndroidX.RecyclerView.Widget;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Items;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Xunit;
using AView = Android.Views.View;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	[Collection(RunInNewWindowCollection)]
	[Category(TestCategory.CollectionView)]
	public class StaggeredCollectionViewTests : ControlsHandlerTestBase
	{
		void SetupBuilder() => EnsureHandlerCreated(builder =>
			builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<CollectionView, CollectionViewHandler>();
				handlers.AddHandler<Grid, LayoutHandler>();
				handlers.AddHandler<Label, LabelHandler>();
			}));

		[Theory]
		[InlineData(ItemsLayoutOrientation.Vertical, FlowDirection.LeftToRight)]
		[InlineData(ItemsLayoutOrientation.Vertical, FlowDirection.RightToLeft)]
		[InlineData(ItemsLayoutOrientation.Horizontal, FlowDirection.LeftToRight)]
		[InlineData(ItemsLayoutOrientation.Horizontal, FlowDirection.RightToLeft)]
		public Task VariableTilesUseShortestLaneAndFullSpanSupplementaryViews(ItemsLayoutOrientation orientation, FlowDirection direction)
		{
			SetupBuilder();
			return InvokeOnMainThreadAsync(() =>
			{
				var layout = new StaggeredItemsLayout(2, orientation)
				{
					HorizontalItemSpacing = 7.5,
					VerticalItemSpacing = 7.5
				};
				var collectionView = CreateCollectionView(layout);
				collectionView.FlowDirection = direction;
				collectionView.Header = new Label { Text = "Header", HeightRequest = 20, WidthRequest = 20 };
				collectionView.Footer = "Footer";
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var recycler = handler.PlatformView;
				int size = MeasureAndLayout(recycler);
				var manager = Assert.IsAssignableFrom<StaggeredGridLayoutManager>(recycler.GetLayoutManager());
				Assert.Equal(2, manager.SpanCount);

				AView Child(int position) => Assert.IsAssignableFrom<AView>(recycler.FindViewHolderForAdapterPosition(position)?.ItemView);
				var header = Child(0);
				var first = Child(1);
				var second = Child(2);
				var third = Child(3);
				var fourth = Child(4);
				var footer = Child(5);
				int gap = (int)Math.Round(recycler.Context.ToPixels(7.5));
				bool vertical = orientation == ItemsLayoutOrientation.Vertical;
				bool reverse = !vertical && direction == FlowDirection.RightToLeft;
				int MainStart(AView child) => vertical ? child.Top : reverse ? size - child.Right : child.Left;
				int MainEnd(AView child) => vertical ? child.Bottom : reverse ? size - child.Left : child.Right;
				int CrossStart(AView child) => vertical ? child.Left : child.Top;
				int CrossEnd(AView child) => vertical ? child.Right : child.Bottom;

				Assert.True(Assert.IsType<StaggeredGridLayoutManager.LayoutParams>(header.LayoutParameters).FullSpan);
				Assert.True(Assert.IsType<StaggeredGridLayoutManager.LayoutParams>(footer.LayoutParameters).FullSpan);
				Assert.False(Assert.IsType<StaggeredGridLayoutManager.LayoutParams>(first.LayoutParameters).FullSpan);
				Assert.Equal(0, CrossStart(header));
				Assert.Equal(size, CrossEnd(header));
				Assert.Equal(size, CrossEnd(footer));
				Assert.Equal(MainEnd(header) + gap, MainStart(first));
				Assert.Equal(MainEnd(header) + gap, MainStart(second));
				Assert.Equal(MainEnd(first) + gap, MainStart(third));
				Assert.Equal(MainEnd(third) + gap, MainStart(fourth));
				Assert.Equal(CrossStart(first), CrossStart(third));
				Assert.Equal(CrossStart(third), CrossStart(fourth));
				Assert.Equal(gap, Math.Max(CrossStart(first), CrossStart(second)) - Math.Min(CrossEnd(first), CrossEnd(second)));
				Assert.Equal(Math.Max(MainEnd(second), MainEnd(fourth)) + gap, MainStart(footer));
				Assert.True(MainEnd(second) - MainStart(second) > MainEnd(first) - MainStart(first));
				using var nodeInfo = recycler.CreateAccessibilityNodeInfo();
				var collectionInfo = nodeInfo.GetCollectionInfo();
				Assert.Equal(vertical ? 4 : 2, collectionInfo.RowCount);
				Assert.Equal(vertical ? 2 : 4, collectionInfo.ColumnCount);
				using var firstNodeInfo = first.CreateAccessibilityNodeInfo();
				var itemInfo = firstNodeInfo.GetCollectionItemInfo();
				Assert.Equal(0, vertical ? itemInfo.RowIndex : itemInfo.ColumnIndex);
				collectionView.DisconnectHandlers();
			});
		}

		[Theory]
		[InlineData(ItemsLayoutOrientation.Vertical)]
		[InlineData(ItemsLayoutOrientation.Horizontal)]
		public Task SpacingAndSpanChangesRemeasureRealizedItems(ItemsLayoutOrientation orientation)
		{
			SetupBuilder();
			return InvokeOnMainThreadAsync(() =>
			{
				var layout = new StaggeredItemsLayout(2, orientation);
				var collectionView = CreateCollectionView(layout);
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var recycler = handler.PlatformView;
				int size = MeasureAndLayout(recycler);
				var first = recycler.FindViewHolderForAdapterPosition(0).ItemView;
				int originalCross = orientation == ItemsLayoutOrientation.Vertical ? first.Width : first.Height;

				layout.Span = 3;
				layout.HorizontalItemSpacing = 9;
				layout.VerticalItemSpacing = 9;
				MeasureAndLayout(recycler);
				first = recycler.FindViewHolderForAdapterPosition(0).ItemView;
				int actualCross = orientation == ItemsLayoutOrientation.Vertical ? first.Width : first.Height;
				int spacing = (int)Math.Round(recycler.Context.ToPixels(9));
				Assert.Equal(3, Assert.IsAssignableFrom<StaggeredGridLayoutManager>(recycler.GetLayoutManager()).SpanCount);
				Assert.True(actualCross < originalCross);
				Assert.InRange(actualCross, (size - spacing * 2) / 3 - 1, (size - spacing * 2) / 3 + 1);
				collectionView.DisconnectHandlers();
			});
		}

		[Theory]
		[InlineData(ItemsLayoutOrientation.Vertical)]
		[InlineData(ItemsLayoutOrientation.Horizontal)]
		public Task EmptyViewUsesFullCrossAxisAndHasNoVisibleDataIndexes(ItemsLayoutOrientation orientation)
		{
			SetupBuilder();
			return InvokeOnMainThreadAsync(() =>
			{
				var collectionView = CreateCollectionView(new StaggeredItemsLayout(3, orientation));
				var source = new ObservableCollection<double>();
				collectionView.ItemsSource = source;
				collectionView.EmptyView = new Label { Text = "No items" };
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var recycler = handler.PlatformView;
				int size = MeasureAndLayout(recycler);
				Assert.IsType<EmptyViewAdapter>(recycler.GetAdapter());
				var empty = recycler.FindViewHolderForAdapterPosition(0).ItemView;
				Assert.True(Assert.IsType<StaggeredGridLayoutManager.LayoutParams>(empty.LayoutParameters).FullSpan);
				Assert.Equal(size, orientation == ItemsLayoutOrientation.Vertical ? empty.Width : empty.Height);
				Assert.Equal((-1, -1, -1), StaggeredLayoutManager.GetVisibleItems(recycler));

				source.Add(40);
				MeasureAndLayout(recycler);
				Assert.IsNotType<EmptyViewAdapter>(recycler.GetAdapter());
				Assert.False(Assert.IsType<StaggeredGridLayoutManager.LayoutParams>(
					recycler.FindViewHolderForAdapterPosition(0).ItemView.LayoutParameters).FullSpan);
				Assert.Equal((0, 0, 0), StaggeredLayoutManager.GetVisibleItems(recycler));
				collectionView.DisconnectHandlers();
			});
		}

		[Theory]
		[InlineData(ItemsLayoutOrientation.Vertical, FlowDirection.LeftToRight)]
		[InlineData(ItemsLayoutOrientation.Horizontal, FlowDirection.LeftToRight)]
		[InlineData(ItemsLayoutOrientation.Horizontal, FlowDirection.RightToLeft)]
		public Task UnrealizedScrollTargetsHonorAllNonAnimatedAlignments(ItemsLayoutOrientation orientation, FlowDirection direction)
		{
			SetupBuilder();
			return InvokeOnMainThreadAsync(() =>
			{
				var collectionView = CreateCollectionView(new StaggeredItemsLayout(2, orientation));
				collectionView.FlowDirection = direction;
				var values = new double[200];
				for (int i = 0; i < values.Length; i++)
				{
					values[i] = 40 + i % 4 * 13;
				}
				collectionView.ItemsSource = values;
				collectionView.Header = "Header";
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var recycler = handler.PlatformView;
				int size = MeasureAndLayout(recycler);
				Assert.Null(recycler.FindViewHolderForAdapterPosition(101));
				foreach (var alignment in new[] { ScrollToPosition.Start, ScrollToPosition.Center, ScrollToPosition.End, ScrollToPosition.MakeVisible })
				{
					collectionView.ScrollTo(100, position: alignment, animate: false);
					MeasureAndLayout(recycler);
					MeasureAndLayout(recycler);
					var target = recycler.FindViewHolderForAdapterPosition(101).ItemView;
					bool vertical = orientation == ItemsLayoutOrientation.Vertical;
					int start = vertical ? target.Top : target.Left;
					int end = vertical ? target.Bottom : target.Right;
					bool reverse = !vertical && direction == FlowDirection.RightToLeft;
					if (alignment == ScrollToPosition.Center)
					{
						Assert.InRange((start + end) / 2, size / 2 - 1, size / 2 + 1);
					}
					else if (alignment == ScrollToPosition.Start)
					{
						Assert.Equal(reverse ? size : 0, reverse ? end : start);
					}
					else if (alignment == ScrollToPosition.End)
					{
						Assert.Equal(reverse ? 0 : size, reverse ? start : end);
					}
					else
					{
						Assert.InRange(start, 0, size);
						Assert.InRange(end, 0, size);
					}
					var indexes = StaggeredLayoutManager.GetVisibleItems(recycler);
					Assert.InRange(100, indexes.First, indexes.Last);
					Assert.InRange(indexes.Center, indexes.First, indexes.Last);
				}
				collectionView.DisconnectHandlers();
			});
		}

		[Fact]
		public Task LateTileResizingRelayoutsFollowingItems()
		{
			SetupBuilder();
			return InvokeOnMainThreadAsync(() =>
			{
				var collectionView = CreateCollectionView(new StaggeredItemsLayout(2, ItemsLayoutOrientation.Vertical));
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var recycler = handler.PlatformView;
				MeasureAndLayout(recycler);
				var holder = Assert.IsType<TemplatedItemViewHolder>(recycler.FindViewHolderForAdapterPosition(0));
				int oldBottom = holder.ItemView.Bottom;
				holder.View.HeightRequest = 80;
				MeasureAndLayout(recycler);
				Assert.True(holder.ItemView.Bottom > oldBottom);
				var third = recycler.FindViewHolderForAdapterPosition(2).ItemView;
				Assert.True(third.Top >= holder.ItemView.Bottom);
				collectionView.DisconnectHandlers();
			});
		}

		[Theory]
		[InlineData(ItemsLayoutOrientation.Vertical)]
		[InlineData(ItemsLayoutOrientation.Horizontal)]
		public async Task AnimatedScrollCentersAnUnrealizedTile(ItemsLayoutOrientation orientation)
		{
			SetupBuilder();
			var collectionView = CreateCollectionView(new StaggeredItemsLayout(2, orientation));
			var values = new double[200];
			for (int i = 0; i < values.Length; i++)
			{
				values[i] = 40 + i % 4 * 13;
			}
			collectionView.ItemsSource = values;
			collectionView.HeightRequest = 400;
			collectionView.WidthRequest = 320;
			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var recycler = handler.PlatformView;
				await AssertEventually(() => recycler.ChildCount > 0);
				collectionView.ScrollTo(100, position: ScrollToPosition.Center, animate: true);
				await AssertEventually(() =>
				{
					var child = recycler.FindViewHolderForAdapterPosition(100)?.ItemView;
					if (child is null || recycler.ScrollState != RecyclerView.ScrollStateIdle)
					{
						return false;
					}
					int center = orientation == ItemsLayoutOrientation.Vertical
						? (child.Top + child.Bottom) / 2 : (child.Left + child.Right) / 2;
					int viewportCenter = orientation == ItemsLayoutOrientation.Vertical ? recycler.Height / 2 : recycler.Width / 2;
					return Math.Abs(center - viewportCenter) <= 2;
				});
			});
		}

		[Fact]
		public Task SupplementaryOnlyViewportDoesNotTriggerIncrementalLoading()
		{
			SetupBuilder();
			return InvokeOnMainThreadAsync(() =>
			{
				var collectionView = CreateCollectionView(new StaggeredItemsLayout(2, ItemsLayoutOrientation.Vertical));
				collectionView.Header = new Grid { HeightRequest = 800 };
				collectionView.RemainingItemsThreshold = 10;
				int reached = 0;
				collectionView.RemainingItemsThresholdReached += (_, _) => reached++;
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var recycler = handler.PlatformView;
				MeasureAndLayout(recycler);
				using var adapter = new StructuredItemsViewAdapter<CollectionView, IItemsViewSource>(collectionView);
				using var listener = new RecyclerViewScrollListener<CollectionView, IItemsViewSource>(collectionView, adapter);
				listener.OnScrolled(recycler, 0, 0);
				listener.OnScrollStateChanged(recycler, RecyclerView.ScrollStateIdle);
				Assert.Equal(0, reached);
				Assert.Equal((-1, -1, -1), StaggeredLayoutManager.GetVisibleItems(recycler));

				collectionView.ScrollTo(0, position: ScrollToPosition.Start, animate: false);
				MeasureAndLayout(recycler);
				listener.OnScrolled(recycler, 0, 0);
				listener.OnScrollStateChanged(recycler, RecyclerView.ScrollStateIdle);
				Assert.True(reached > 0);
				collectionView.DisconnectHandlers();
			});
		}

		[Theory]
		[InlineData(ItemsLayoutOrientation.Vertical)]
		[InlineData(ItemsLayoutOrientation.Horizontal)]
		public Task SourceChangesAndSpanUpdatesPreserveAVisibleAnchor(ItemsLayoutOrientation orientation)
		{
			SetupBuilder();
			return InvokeOnMainThreadAsync(() =>
			{
				var layout = new StaggeredItemsLayout(2, orientation);
				var collectionView = CreateCollectionView(layout);
				var source = new ObservableCollection<double>();
				for (int i = 0; i < 100; i++)
				{
					source.Add(40 + i % 4 * 13);
				}
				collectionView.ItemsSource = source;
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var recycler = handler.PlatformView;
				MeasureAndLayout(recycler);
				collectionView.ScrollTo(50, position: ScrollToPosition.Start, animate: false);
				MeasureAndLayout(recycler);
				var anchor = StaggeredLayoutManager.CaptureAnchor(recycler);
				Assert.True(anchor.Position > 0);

				source.Insert(0, 90);
				MeasureAndLayout(recycler);
				AssertAnchor(anchor.Position + 1, anchor.Offset);
				source.RemoveAt(0);
				MeasureAndLayout(recycler);
				AssertAnchor(anchor.Position, anchor.Offset);
				source[0] = 100;
				source.Move(0, 3);
				MeasureAndLayout(recycler);
				AssertAnchor(anchor.Position, anchor.Offset);
				layout.Span = 3;
				MeasureAndLayout(recycler);
				AssertAnchor(anchor.Position, anchor.Offset);

				source.Clear();
				MeasureAndLayout(recycler);
				Assert.Equal((-1, -1, -1), StaggeredLayoutManager.GetVisibleItems(recycler));
				source.Add(60);
				MeasureAndLayout(recycler);
				Assert.Equal((0, 0, 0), StaggeredLayoutManager.GetVisibleItems(recycler));
				collectionView.DisconnectHandlers();

				void AssertAnchor(int position, int expectedOffset)
				{
					var child = recycler.FindViewHolderForAdapterPosition(position)?.ItemView;
					Assert.NotNull(child);
					int offset = orientation == ItemsLayoutOrientation.Vertical ? child.Top : child.Left;
					Assert.InRange(offset, expectedOffset - 1, expectedOffset + 1);
				}
			});
		}

		[Fact]
		public Task InfiniteCrossAxisIsRejectedButInitialZeroSizeIsAllowed()
		{
			SetupBuilder();
			return InvokeOnMainThreadAsync(() =>
			{
				foreach (var orientation in new[] { ItemsLayoutOrientation.Vertical, ItemsLayoutOrientation.Horizontal })
				{
					var collectionView = CreateCollectionView(new StaggeredItemsLayout(2, orientation));
					var handler = CreateHandler<CollectionViewHandler>(collectionView);
					var recycler = handler.PlatformView;
					int zero = AView.MeasureSpec.MakeMeasureSpec(0, MeasureSpecMode.Exactly);
					recycler.Measure(zero, zero);
					int unconstrained = AView.MeasureSpec.MakeMeasureSpec(0, MeasureSpecMode.Unspecified);
					Assert.Throws<NotSupportedException>(() => recycler.Measure(
						orientation == ItemsLayoutOrientation.Vertical ? unconstrained : zero,
						orientation == ItemsLayoutOrientation.Horizontal ? unconstrained : zero));
					MeasureAndLayout(recycler);
					collectionView.DisconnectHandlers();
				}
			});
		}

		[Fact]
		public Task UnsupportedRuntimeChangesRejectBeforeReplacingNativeStateAndRecover()
		{
			SetupBuilder();
			return InvokeOnMainThreadAsync(() =>
			{
				var layout = new StaggeredItemsLayout(2, ItemsLayoutOrientation.Vertical);
				var collectionView = CreateCollectionView(layout);
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var recycler = handler.PlatformView;
				MeasureAndLayout(recycler);
				var manager = recycler.GetLayoutManager();
				var adapter = recycler.GetAdapter();
				Assert.Throws<NotSupportedException>(() => collectionView.IsGrouped = true);
				Assert.Same(adapter, recycler.GetAdapter());
				collectionView.IsGrouped = false;
				Assert.Throws<NotSupportedException>(() => collectionView.ItemSizingStrategy = ItemSizingStrategy.MeasureFirstItem);
				collectionView.ItemSizingStrategy = ItemSizingStrategy.MeasureAllItems;
				Assert.Throws<NotSupportedException>(() => collectionView.CanReorderItems = true);
				collectionView.CanReorderItems = false;
				Assert.Throws<NotSupportedException>(() => layout.SnapPointsType = SnapPointsType.Mandatory);
				layout.SnapPointsType = SnapPointsType.None;
				MeasureAndLayout(recycler);
				Assert.Same(manager, recycler.GetLayoutManager());

				collectionView.ItemsLayout = new GridItemsLayout(2, ItemsLayoutOrientation.Vertical);
				collectionView.ItemSizingStrategy = ItemSizingStrategy.MeasureFirstItem;
				var gridManager = recycler.GetLayoutManager();
				Assert.Throws<NotSupportedException>(() => collectionView.ItemsLayout = layout);
				Assert.Same(gridManager, recycler.GetLayoutManager());
				collectionView.ItemSizingStrategy = ItemSizingStrategy.MeasureAllItems;
				MeasureAndLayout(recycler);
				Assert.IsAssignableFrom<StaggeredGridLayoutManager>(recycler.GetLayoutManager());
				var first = recycler.FindViewHolderForAdapterPosition(0).ItemView;
				var second = recycler.FindViewHolderForAdapterPosition(1).ItemView;
				Assert.True(second.Height > first.Height);
				collectionView.DisconnectHandlers();
			});
		}

		static CollectionView CreateCollectionView(StaggeredItemsLayout layout)
		{
			return new CollectionView
			{
				ItemSizingStrategy = ItemSizingStrategy.MeasureAllItems,
				ItemsLayout = layout,
				ItemsSource = new[] { 40d, 150d, 30d, 60d },
				ItemTemplate = new DataTemplate(() =>
				{
					var tile = new Grid();
					tile.SetBinding(layout.Orientation == ItemsLayoutOrientation.Vertical
						? VisualElement.HeightRequestProperty : VisualElement.WidthRequestProperty, ".");
					return tile;
				})
			};
		}

		static int MeasureAndLayout(RecyclerView recycler)
		{
			int size = (int)recycler.Context.ToPixels(400);
			int spec = AView.MeasureSpec.MakeMeasureSpec(size, MeasureSpecMode.Exactly);
			recycler.Measure(spec, spec);
			recycler.Layout(0, 0, size, size);
			return size;
		}
	}
}
