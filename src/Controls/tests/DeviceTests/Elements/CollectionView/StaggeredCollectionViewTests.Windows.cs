using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Items2;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.Foundation;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests;

[Collection(ControlsHandlerTestBase.RunInNewWindowCollection)]
[Category(TestCategory.CollectionView)]
public class StaggeredCollectionViewWindowsTests : ControlsHandlerTestBase
{
	void SetupHandlers() => EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
	{
		handlers.AddHandler<CollectionView, CollectionViewHandler2>();
		handlers.AddHandler<Controls.Grid, LayoutHandler>();
		handlers.AddHandler<Label, LabelHandler>();
	}));

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task UnevenItemsUseShortestLaneAndRemeasure(bool horizontal)
	{
		SetupHandlers();
		var source = new ObservableCollection<Tile>
		{
			new(120), new(40), new(60), new(80), new(40)
		};
		var collection = CreateCollection(source, horizontal);
		await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collection, async handler =>
		{
			var native = Assert.IsType<MauiItemsView>(handler.PlatformView);
			Assert.IsType<MauiStaggeredLayout>(native.Layout);
			await AssertEventually(() => native.ItemsRepeaterControl?.TryGetElement(4) is FrameworkElement { ActualWidth: > 0 });
			var repeater = native.ItemsRepeaterControl!;
			var first = Bounds(repeater, 0);
			var second = Bounds(repeater, 1);
			var third = Bounds(repeater, 2);
			Assert.Equal(Main(first, horizontal), Main(second, horizontal), 1);
			Assert.True(Main(third, horizontal) < End(first, horizontal));
			Assert.Equal(Cross(second, horizontal), Cross(third, horizontal), 1);
			Assert.Equal(8, Main(third, horizontal) - End(second, horizontal), 1);
			Assert.Equal(CrossExtent(first, horizontal), CrossExtent(second, horizontal), 1);

			source[1].Extent = 160;
			await AssertEventually(() => Math.Abs(Extent(Bounds(repeater, 1), horizontal) - 160) < 1 &&
				Math.Abs(Cross(Bounds(repeater, 2), horizontal) - Cross(Bounds(repeater, 0), horizontal)) < 1);

			var layout = (StaggeredItemsLayout)collection.ItemsLayout;
			layout.Span = 3;
			await AssertEventually(() => CrossExtent(Bounds(repeater, 0), horizontal) < CrossExtent(first, horizontal) * 0.8);
			collection.FlowDirection = Controls.FlowDirection.RightToLeft;
			await AssertEventually(() => native.FlowDirection == Microsoft.UI.Xaml.FlowDirection.RightToLeft);
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task DistantScrollRealizesBoundedItemsAndPreservesSourceIndexes(bool horizontal)
	{
		SetupHandlers();
		var source = new ObservableCollection<Tile>();
		for (int i = 0; i < 2000; i++)
			source.Add(new Tile(40 + i % 5 * 20));
		var collection = CreateCollection(source, horizontal);
		collection.SelectionMode = SelectionMode.Single;
		collection.Header = new Label { Text = "Header", WidthRequest = 50, HeightRequest = 50 };
		collection.Footer = new Label { Text = "Footer", WidthRequest = 50, HeightRequest = 50 };
		ItemsViewScrolledEventArgs? scrolled = null;
		collection.Scrolled += (_, args) => scrolled = args;
		bool thresholdReached = false;
		collection.RemainingItemsThreshold = 2;
		collection.RemainingItemsThresholdReached += (_, _) => thresholdReached = true;

		await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collection, async handler =>
		{
			var native = Assert.IsType<MauiItemsView>(handler.PlatformView);
			await AssertEventually(() => native.ItemsRepeaterControl?.TryGetElement(0) is not null);
			var repeater = native.ItemsRepeaterControl!;
			collection.ScrollTo(1500, position: ScrollToPosition.Center, animate: false);
			await AssertEventually(() => repeater.TryGetElement(1500) is FrameworkElement { ActualWidth: > 0 } &&
				scrolled is { FirstVisibleItemIndex: > 1400, LastVisibleItemIndex: < 1600 });
			var target = Assert.IsType<ItemContainer>(repeater.TryGetElement(1500));
			Assert.Equal(1501, AutomationProperties.GetPositionInSet(target));
			Assert.Equal(2000, AutomationProperties.GetSizeOfSet(target));
			var viewport = native.ScrollViewerControl!;
			var viewportBounds = target.TransformToVisual(viewport).TransformBounds(new Rect(0, 0, target.ActualWidth, target.ActualHeight));
			double viewportExtent = horizontal ? viewport.ViewportWidth : viewport.ViewportHeight;
			Assert.InRange(Main(viewportBounds, horizontal) + Extent(viewportBounds, horizontal) / 2,
				viewportExtent / 2 - 2, viewportExtent / 2 + 2);
			Assert.True(Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(repeater) < 150);
			Assert.Null(repeater.TryGetElement(0));
			Assert.False(thresholdReached);
			Assert.True(target.Focus(FocusState.Programmatic));
			Assert.True(FocusManager.TryMoveFocus(horizontal ? FocusNavigationDirection.Right : FocusNavigationDirection.Down,
				new FindNextElementOptions { SearchRoot = native }));
			Assert.NotSame(target, FocusManager.GetFocusedElement(native.XamlRoot));

			collection.SelectedItem = source[1500];
			await AssertEventually(() => native.SelectedItem is ItemTemplateContext2 context &&
				ReferenceEquals(context.Item, source[1500]));
			collection.ScrollTo(1999, position: ScrollToPosition.End, animate: false);
			await AssertEventually(() => thresholdReached);
			collection.ScrollTo(0, position: ScrollToPosition.Start, animate: false);
			await AssertEventually(() => scrolled is { FirstVisibleItemIndex: 0 });

			source.Insert(0, new Tile(100));
			source.Move(2, 4);
			source[1] = new Tile(70);
			source.RemoveAt(3);
			await AssertEventually(() => repeater.ItemsSourceView.Count == source.Count &&
				repeater.TryGetElement(0) is FrameworkElement { ActualWidth: > 0 });
			source.Clear();
			await AssertEventually(() => repeater.ItemsSourceView.Count == 0);
			source.Add(new Tile(90));
			await AssertEventually(() => repeater.TryGetElement(0) is FrameworkElement { ActualWidth: > 0 });
		});
	}

	[Fact]
	public async Task AppendingAndRemovingAtCheckpointBoundaryUpdatesExtent()
	{
		SetupHandlers();
		var source = new ObservableCollection<Tile>();
		for (int i = 0; i < 64; i++)
			source.Add(new Tile(40 + i % 3 * 20));
		var collection = CreateCollection(source, false);
		await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collection, async handler =>
		{
			var native = Assert.IsType<MauiItemsView>(handler.PlatformView);
			await AssertEventually(() => native.ItemsRepeaterControl?.TryGetElement(0) is not null);
			var repeater = native.ItemsRepeaterControl!;
			source.Add(new Tile(150));
			collection.ScrollTo(64, position: ScrollToPosition.End, animate: false);
			await AssertEventually(() => repeater.TryGetElement(64) is FrameworkElement { ActualHeight: > 0 });
			double oldExtent = native.ScrollViewerControl!.ExtentHeight;
			source.RemoveAt(64);
			await AssertEventually(() => native.ScrollViewerControl!.ExtentHeight < oldExtent);
			Assert.Equal(64, repeater.ItemsSourceView.Count);
		});
	}

	[Fact]
	public async Task RuntimeUnsupportedChangesRejectBeforeReplacingNativeLayout()
	{
		SetupHandlers();
		var collection = CreateCollection(new ObservableCollection<Tile> { new(80), new(40) }, false);
		await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collection, async handler =>
		{
			await AssertEventually(() => ((MauiItemsView)handler.PlatformView).ItemsRepeaterControl?.TryGetElement(0) is not null);
			var original = handler.PlatformView.Layout;
			Assert.Throws<NotSupportedException>(() => collection.IsGrouped = true);
			Assert.Same(original, handler.PlatformView.Layout);
			collection.IsGrouped = false;
			Assert.Throws<NotSupportedException>(() => collection.ItemSizingStrategy = ItemSizingStrategy.MeasureFirstItem);
			collection.ItemSizingStrategy = ItemSizingStrategy.MeasureAllItems;
			Assert.Throws<NotSupportedException>(() => collection.CanReorderItems = true);
			collection.CanReorderItems = false;
			var specification = (StaggeredItemsLayout)collection.ItemsLayout;
			Assert.Throws<NotSupportedException>(() => specification.SnapPointsType = SnapPointsType.Mandatory);
			specification.SnapPointsType = SnapPointsType.None;
			collection.ItemsLayout = new GridItemsLayout(2, ItemsLayoutOrientation.Vertical);
			Assert.IsType<UniformGridLayout>(handler.PlatformView.Layout);
			collection.ItemsLayout = specification;
			Assert.IsType<MauiStaggeredLayout>(handler.PlatformView.Layout);
		});
	}

	static CollectionView CreateCollection(ObservableCollection<Tile> source, bool horizontal) => new()
	{
		WidthRequest = 360,
		HeightRequest = 300,
		ItemsSource = source,
		ItemSizingStrategy = ItemSizingStrategy.MeasureAllItems,
		ItemsLayout = new StaggeredItemsLayout(2, horizontal ? ItemsLayoutOrientation.Horizontal : ItemsLayoutOrientation.Vertical)
		{
			HorizontalItemSpacing = 8,
			VerticalItemSpacing = 8
		},
		ItemTemplate = new Controls.DataTemplate(() =>
		{
			var tile = new Controls.Grid();
			tile.SetBinding(horizontal ? VisualElement.WidthRequestProperty : VisualElement.HeightRequestProperty, nameof(Tile.Extent));
			return tile;
		})
	};

	static Rect Bounds(ItemsRepeater repeater, int index)
	{
		var element = (FrameworkElement)repeater.TryGetElement(index)!;
		return element.TransformToVisual(repeater).TransformBounds(new Rect(0, 0, element.ActualWidth, element.ActualHeight));
	}

	static double Main(Rect rect, bool horizontal) => horizontal ? rect.X : rect.Y;
	static double End(Rect rect, bool horizontal) => horizontal ? rect.Right : rect.Bottom;
	static double Extent(Rect rect, bool horizontal) => horizontal ? rect.Width : rect.Height;
	static double Cross(Rect rect, bool horizontal) => horizontal ? rect.Y : rect.X;
	static double CrossExtent(Rect rect, bool horizontal) => horizontal ? rect.Height : rect.Width;

	sealed class Tile(double extent) : BindableObject
	{
		double _extent = extent;
		public double Extent
		{
			get => _extent;
			set
			{
				_extent = value;
				OnPropertyChanged();
			}
		}
	}
}
