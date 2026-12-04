using System.Collections.ObjectModel;

namespace Maui.Controls.Sample;

public partial class MainPage : ContentPage
{
	public MainPage()
	{
		InitializeComponent();

		var gallery = new VerticalStackLayout
		{
			Padding = 16,
			Spacing = 12,
			Children =
			{
				new Label
				{
					Text = "dotnet/maui#37832 - Grid shared sizing",
					FontSize = 22,
					FontAttributes = FontAttributes.Bold
				},
				new Label
				{
					Text = "Shared Auto tracks align within the nearest Grid.IsSharedSizeScope. Blue cells show grouped tracks; yellow cells show content in the remaining space."
				}
			}
		};

		AddScenario(gallery, "Grouped key-value details", "GroupedDetails", CreateGroupedDetails);
		AddScenario(gallery, "BindableLayout templates", "BindableTemplates", CreateBindableTemplates);
		AddScenario(gallery, "Nested scope boundaries", "NestedScopes", CreateNestedScopes);
		AddScenario(gallery, "Shared row heights", "RowHeights", CreateRowHeights);
		AddScenario(gallery, "CollectionView recycling", "CollectionItems", CreateCollectionItems);
		Content = new ScrollView { Content = gallery };
	}

	void AddScenario(VerticalStackLayout gallery, string title, string id, Func<ContentPage> createPage)
	{
		var button = new Button { Text = title, AutomationId = id };
		button.Clicked += async (_, _) =>
		{
			Console.WriteLine($"SANDBOX: Opening shared-size scenario {id}");
			await Navigation.PushAsync(createPage());
		};
		gallery.Add(button);
	}

	static ContentPage CreateGroupedDetails()
	{
		var description = new Label { Text = "Very Long Description Field" };
		var longest = CreateDetailRow(description, "A longer value can wrap in the remaining star column.");
		var details = new VerticalStackLayout
		{
			Spacing = 8,
			Children =
			{
				Heading("General information"),
				CreateDetailRow(new Label { Text = "Name" }, "Ada"),
				longest,
				Heading("Contact details"),
				CreateDetailRow(new Label { Text = "Email" }, "ada@example.com"),
				CreateDetailRow(new Label { Text = "Phone" }, "+1 555 0100")
			}
		};

		var toggle = new Button { Text = "Show / hide longest row", AutomationId = "ToggleLongestRow" };
		toggle.Clicked += (_, _) =>
		{
			longest.IsVisible = !longest.IsVisible;
			Console.WriteLine($"SANDBOX: Longest row visible = {longest.IsVisible}");
		};
		var translate = new Button { Text = "Change longest caption", AutomationId = "ChangeCaption" };
		translate.Clicked += (_, _) =>
		{
			description.Text = description.Text == "Very Long Description Field"
				? "Ausfuehrliche Beschreibung"
				: "Very Long Description Field";
			Console.WriteLine("SANDBOX: Longest caption changed");
		};
		var font = new Button { Text = "Toggle caption font size", AutomationId = "ChangeCaptionFont" };
		font.Clicked += (_, _) =>
		{
			description.FontSize = description.FontSize == 24 ? 14 : 24;
			Console.WriteLine($"SANDBOX: Caption font size = {description.FontSize}");
		};
		var rtl = new Button { Text = "Toggle flow direction", AutomationId = "ToggleFlowDirection" };
		rtl.Clicked += (_, _) =>
		{
			details.FlowDirection = details.FlowDirection == FlowDirection.RightToLeft
				? FlowDirection.LeftToRight
				: FlowDirection.RightToLeft;
			Console.WriteLine($"SANDBOX: Flow direction = {details.FlowDirection}");
		};

		return CreatePage("Grouped details",
			"One scope on this page, DescriptionColumn on each blue Auto column. Value edges align across both sections and shrink when the longest row is hidden.",
			new VerticalStackLayout { Spacing = 8, Children = { toggle, translate, font, rtl, details } });
	}

	static ContentPage CreateBindableTemplates()
	{
		const string longest = "Preferred notification destination";
		var captions = new ObservableCollection<string> { "Name", longest, "Email" };
		var items = new VerticalStackLayout { Spacing = 8 };
		BindableLayout.SetItemTemplate(items, CreateDetailTemplate());
		BindableLayout.SetItemsSource(items, captions);

		var toggle = new Button { Text = "Add / remove longest item", AutomationId = "ToggleTemplateItem" };
		toggle.Clicked += (_, _) =>
		{
			if (captions.Contains(longest))
				captions.Remove(longest);
			else
				captions.Add(longest);
			Console.WriteLine("SANDBOX: BindableLayout membership changed");
		};

		return CreatePage("BindableLayout",
			"One scope above the template host lets each generated Grid join DescriptionColumn. Removing the widest item releases its contribution.",
			new VerticalStackLayout { Spacing = 8, Children = { toggle, items } });
	}

	static ContentPage CreateNestedScopes()
	{
		var nestedScope = new Border
		{
			Padding = 12,
			Stroke = Colors.DarkOrange,
			Content = new VerticalStackLayout
			{
				Spacing = 8,
				Children =
				{
					Heading("Nested scope"),
					CreateDetailRow(new Label { Text = "Independent description" }, "Nested value"),
					CreateDetailRow(new Label { Text = "ID" }, "42")
				}
			}
		};
		Grid.SetIsSharedSizeScope(nestedScope, true);

		return CreatePage("Scope boundaries",
			"The outer page and orange inset each declare a scope. Both use DescriptionColumn, but the nested scope is isolated.",
			new VerticalStackLayout
			{
				Spacing = 12,
				Children =
				{
					Heading("Outer scope"),
					CreateDetailRow(new Label { Text = "Name" }, "Outer value"),
					nestedScope,
					CreateDetailRow(new Label { Text = "Email address" }, "Outer value")
				}
			});
	}

	static ContentPage CreateRowHeights()
	{
		static Grid Card(string header)
		{
			var grid = new Grid
			{
				RowDefinitions =
				{
					new RowDefinition(GridLength.Auto) { SharedSizeGroup = "HeaderRow" },
					new RowDefinition(GridLength.Auto)
				},
				RowSpacing = 8
			};
			grid.Add(new Label { Text = header, BackgroundColor = Colors.LightBlue, TextColor = Colors.Black });
			var footer = new Label { Text = "Content starts here", BackgroundColor = Colors.LightGoldenrodYellow, TextColor = Colors.Black };
			Grid.SetRow(footer, 1);
			grid.Add(footer);
			return grid;
		}

		var cards = new Grid
		{
			ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
			ColumnSpacing = 12,
			VerticalOptions = LayoutOptions.Start
		};
		cards.Add(Card("Short heading"));
		var second = Card("A deliberately longer heading\nwith several lines\nof information");
		Grid.SetColumn(second, 1);
		cards.Add(second);
		return CreatePage("Row heights",
			"HeaderRow is shared by the first Auto row of each card. Blue headers share the greater height and yellow content starts at the same vertical offset.",
			cards);
	}

	static ContentPage CreateCollectionItems()
	{
		var captions = new ObservableCollection<string>();
		for (int i = 0; i < 80; i++)
			captions.Add(i == 45 ? "Longest caption discovered after scrolling" : $"Field {i + 1}");

		var collection = new CollectionView
		{
			AutomationId = "SharedSizeCollection",
			ItemsSource = captions,
			ItemTemplate = CreateDetailTemplate(),
			ItemSizingStrategy = ItemSizingStrategy.MeasureAllItems,
			SelectionMode = SelectionMode.None
		};
		return CreatePage("CollectionView",
			"The scope is above the CollectionView. Scroll to item 46, then away. Only attached, measured item views contribute; unseen data is not premeasured. Widths may change as views are realized or recycled. MeasureAllItems does not disable virtualization.",
			collection, scroll: false);
	}

	static DataTemplate CreateDetailTemplate() => new DataTemplate(() =>
	{
		var caption = new Label();
		caption.SetBinding(Label.TextProperty, ".");
		return CreateDetailRow(caption, "Value");
	});

	static Grid CreateDetailRow(Label caption, string value)
	{
		caption.BackgroundColor = Colors.LightBlue;
		caption.TextColor = Colors.Black;
		var grid = new Grid
		{
			ColumnDefinitions =
			{
				new ColumnDefinition(GridLength.Auto) { SharedSizeGroup = "DescriptionColumn" },
				new ColumnDefinition(GridLength.Star)
			},
			ColumnSpacing = 12,
			RowDefinitions = { new RowDefinition(GridLength.Auto) }
		};
		grid.Add(caption);
		var valueLabel = new Label { Text = value, BackgroundColor = Colors.LightGoldenrodYellow, TextColor = Colors.Black };
		Grid.SetColumn(valueLabel, 1);
		grid.Add(valueLabel);
		return grid;
	}

	static Label Heading(string text) => new Label { Text = text, FontSize = 18, FontAttributes = FontAttributes.Bold };

	static ContentPage CreatePage(string title, string expectation, View scenario, bool scroll = true)
	{
		var root = new Grid
		{
			Padding = 16,
			RowSpacing = 12,
			RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) }
		};
		Grid.SetIsSharedSizeScope(root, true);
		root.Add(new Label { Text = expectation });
		View body = scroll ? new ScrollView { Content = scenario } : scenario;
		Grid.SetRow(body, 1);
		root.Add(body);
		return new ContentPage { Title = title, Content = root };
	}
}