using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace Maui.Controls.Sample.StartupProbe;

sealed class ProbeApp : Application
{
	protected override Window CreateWindow(IActivationState? activationState) =>
		new(new ContentPage
		{
			BackgroundColor = Colors.Teal,
			Content = new Label
			{
				Text = "MAUI startup probe",
				TextColor = Colors.White,
				HorizontalOptions = LayoutOptions.Center,
				VerticalOptions = LayoutOptions.Center,
			},
		});
}
