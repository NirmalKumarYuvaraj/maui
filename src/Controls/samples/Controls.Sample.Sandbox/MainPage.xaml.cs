namespace Maui.Controls.Sample;

public partial class MainPage : ContentPage
{
	public MainPage()
	{
		InitializeComponent();

		// if (Application.Current is Application app)
		// 	app.RequestedThemeChanged += (_, _) => UpdateStatus();

		VerticalStackLayout root = new VerticalStackLayout() { Spacing = 10 };
		HorizontalStackLayout themeLayout = new HorizontalStackLayout(){ Spacing = 10 };
		root.Children.Add(themeLayout);
		Content = root;
		themeLayout.Children.Add(CreateButton("Light", OnLightClicked));
		themeLayout.Children.Add(CreateButton("Dark", OnDarkClicked));
		themeLayout.Children.Add(CreateButton("System", OnSystemClicked));

		Entry entry = new Entry();
		root.Children.Add(entry);
	}

	Button CreateButton(string text, EventHandler clicked)
{
	var button = new Button { Text = text };
	button.Clicked += clicked;
	return button;
}

	protected override void OnAppearing()
	{
		base.OnAppearing();
		UpdateStatus();
	}

	void OnLightClicked(object? sender, EventArgs e) => SetTheme(AppTheme.Light);

	void OnDarkClicked(object? sender, EventArgs e) => SetTheme(AppTheme.Dark);

	void OnSystemClicked(object? sender, EventArgs e) => SetTheme(AppTheme.Unspecified);

	static void SetTheme(AppTheme theme)
	{
		if (Application.Current is Application app)
			app.UserAppTheme = theme;
	}

	async void OnPushClicked(object? sender, EventArgs e)
	{
		var page = new ContentPage
		{
			Title = "Detached refresh",
			Content = new VerticalStackLayout
			{
				Padding = 16,
				Spacing = 12,
				Children =
				{
					new Label { Text = "Change the theme here, then go back." },
					new Button { Text = "Toggle theme", AutomationId = "ToggleThemeButton", Command = new Command(ToggleTheme) },
					new Entry { Placeholder = "Entry on pushed page" },
				}
			}
		};

		await Navigation.PushAsync(page);
	}

	static void ToggleTheme()
	{
		if (Application.Current is Application app)
			app.UserAppTheme = app.RequestedTheme == AppTheme.Dark ? AppTheme.Light : AppTheme.Dark;
	}

	void UpdateStatus()
	{
		var app = Application.Current;
		StatusLabel.Text = $"UserAppTheme: {app?.UserAppTheme}, RequestedTheme: {app?.RequestedTheme}";
		Console.WriteLine($"[ThemeRepro] {StatusLabel.Text}");
	}
}
