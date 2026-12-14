using System.Collections.ObjectModel;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace Maui.Controls.Sample.Pages.CollectionViewGalleries;

internal class StaggeredItemsGallery : ContentPage
{
	readonly ObservableCollection<Item> _items = new();
	readonly CollectionView _collection;
	StaggeredItemsLayout _layout;
	int _nextId;

	public StaggeredItemsGallery()
	{
		Title = "Staggered Items";
		_layout = CreateLayout(ItemsLayoutOrientation.Vertical);
		_collection = new CollectionView
		{
			ItemsSource = _items,
			ItemsLayout = _layout,
			ItemSizingStrategy = ItemSizingStrategy.MeasureAllItems,
			SelectionMode = SelectionMode.Single,
			Header = "Variable-size masonry",
			Footer = "End of collection",
			EmptyView = "Add items to begin",
			ItemTemplate = CreateTemplate()
		};

		var orientation = new Button { Text = "Toggle orientation" };
		orientation.Clicked += (_, _) =>
		{
			_layout = CreateLayout(_layout.Orientation == ItemsLayoutOrientation.Vertical
				? ItemsLayoutOrientation.Horizontal : ItemsLayoutOrientation.Vertical);
			_collection.ItemsLayout = _layout;
			_collection.ItemTemplate = CreateTemplate();
		};
		var span = new Button { Text = "Cycle span" };
		span.Clicked += (_, _) => _layout.Span = _layout.Span == 4 ? 1 : _layout.Span + 1;
		var spacing = new Button { Text = "Toggle spacing" };
		spacing.Clicked += (_, _) =>
		{
			_layout.HorizontalItemSpacing = _layout.HorizontalItemSpacing == 8 ? 0 : 8;
			_layout.VerticalItemSpacing = _layout.VerticalItemSpacing == 8 ? 0 : 8;
		};
		var add = new Button { Text = "Add" };
		add.Clicked += (_, _) => _items.Add(CreateItem());
		var remove = new Button { Text = "Remove first" };
		remove.Clicked += (_, _) =>
		{
			if (_items.Count > 0)
				_items.RemoveAt(0);
		};
		var replace = new Button { Text = "Replace first" };
		replace.Clicked += (_, _) =>
		{
			if (_items.Count > 0)
				_items[0] = CreateItem();
		};
		var move = new Button { Text = "Move last to first" };
		move.Clicked += (_, _) =>
		{
			if (_items.Count > 1)
				_items.Move(_items.Count - 1, 0);
		};
		var clear = new Button { Text = "Clear" };
		clear.Clicked += (_, _) => _items.Clear();
		var scroll = new Button { Text = "Scroll to last" };
		scroll.Clicked += (_, _) =>
		{
			if (_items.Count > 0)
				_collection.ScrollTo(_items.Count - 1, position: ScrollToPosition.End);
		};
		var controls = new FlexLayout
		{
			Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
			Children = { orientation, span, spacing, add, remove, replace, move, clear, scroll }
		};
		var host = new Grid
		{
			RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) },
			Children = { controls, _collection }
		};
		Grid.SetRow(_collection, 1);
		Content = host;
		for (int i = 0; i < 100; i++)
			_items.Add(CreateItem());
	}

	static StaggeredItemsLayout CreateLayout(ItemsLayoutOrientation orientation) => new(2, orientation)
	{
		HorizontalItemSpacing = 8,
		VerticalItemSpacing = 8
	};

	DataTemplate CreateTemplate()
	{
		bool vertical = _layout.Orientation == ItemsLayoutOrientation.Vertical;
		return new DataTemplate(() =>
		{
			var label = new Label { Margin = 8, TextColor = Colors.Black };
			label.SetBinding(Label.TextProperty, nameof(Item.Text));
			var card = new Grid { BackgroundColor = Colors.LightBlue, Children = { label } };
			card.SetBinding(vertical ? HeightRequestProperty : WidthRequestProperty, nameof(Item.Extent));
			var tap = new TapGestureRecognizer();
			tap.Tapped += (_, _) =>
			{
				var property = vertical ? HeightRequestProperty : WidthRequestProperty;
				card.SetValue(property, (double)card.GetValue(property) + 32);
			};
			card.GestureRecognizers.Add(tap);
			return card;
		});
	}

	Item CreateItem()
	{
		int id = _nextId++;
		return new Item($"Item {id}: tap to grow", 72 + id % 7 * 23);
	}

	sealed record Item(string Text, double Extent);
}
