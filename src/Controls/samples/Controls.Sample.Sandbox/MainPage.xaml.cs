namespace Maui.Controls.Sample;

public partial class MainPage : ContentPage
{
	int _count;
	double _scale = 1;

	public MainPage()
	{
		InitializeComponent();
	}

	void OnPointerWheelChanged(object? sender, PointerWheelChangedEventArgs e)
	{
		_count++;

		if (e.DeltaY != 0)
		{
			_scale = Math.Clamp(_scale * (e.DeltaY > 0 ? 1.1 : 1 / 1.1), 0.25, 5);
			ZoomLabel.Scale = _scale;
		}

		var position = e.GetPosition(ZoomTarget);
		DeltaLabel.Text = $"DeltaX: {e.DeltaX:0.##} | DeltaY: {e.DeltaY:0.##}";
		PositionLabel.Text = $"Position: {position?.X:0},{position?.Y:0}";
		CountLabel.Text = $"Events: {_count}";
		Console.WriteLine($"SANDBOX: PointerWheelChanged DeltaX={e.DeltaX} DeltaY={e.DeltaY} Position={position}");

		e.Handled = HandledCheckBox.IsChecked;
	}
}
