using Microsoft.Maui.Graphics.Platform;
using GFont = Microsoft.Maui.Graphics.Font;

namespace Maui.Controls.Sample;

public partial class MainPage : ContentPage
{

	readonly TextPathDrawable _drawable = new();

	public MainPage()
	{
		InitializeComponent();
		Grid root = new Grid();
		Border border = new Border
		{
			Stroke = Colors.LightGray,
			StrokeThickness = 1
		};

		ScrollView scrollView = new ScrollView
		{
			Orientation = ScrollOrientation.Both
		};
		root.Children.Add(scrollView);

		GraphicsView TextPathView = new GraphicsView();
		TextPathView.Drawable = _drawable;
		_drawable.BuildPath();
		scrollView.Content = TextPathView;

		root.Children.Add(border);
		Content = root;
	}


	sealed class TextPathDrawable : IDrawable
	{
		const float Margin = 12;
		readonly ITextPathService _textPathService = new PlatformTextPathService();
		readonly IStringSizeService _stringSizeService = new PlatformStringSizeService();

		PathF _path = new();

		public string Text { get; set; } = "Hello World";
		public float FontSize { get; set; } = 72;
		public IFont Font { get; set; } = GFont.Default;
		public int Mode { get; set; }
		public SizeF MeasuredSize { get; private set; }

		public PathF BuildPath()
		{
			_path = _textPathService.GetTextPath(Text, Font, FontSize);
			MeasuredSize = string.IsNullOrEmpty(Text) ? SizeF.Zero : _stringSizeService.GetStringSize(Text, Font, FontSize);
			return _path;
		}

		public void Draw(ICanvas canvas, RectF dirtyRect)
		{
			canvas.FillColor = Colors.White;
			canvas.FillRectangle(dirtyRect);

			// Top: the generated path, positioned at the margin.
			var path = new PathF(_path);
			path.Move(Margin, Margin);
			DrawMeasuredBox(canvas, Margin, Margin);


			canvas.SaveState();
			canvas.ClipPath(path, WindingMode.NonZero);
			var bounds = path.Count > 0 ? path.GetBoundsByFlattening() : new RectF(Margin, Margin, 1, 1);
			var area = new RectF(bounds.Left, bounds.Top, Math.Max(1, bounds.Width), Math.Max(1, bounds.Height));
			canvas.SetFillPaint(new LinearGradientPaint(
				[
							new(0f, Colors.OrangeRed),
							new(0.5f, Colors.MediumPurple),
							new(1f, Colors.DeepSkyBlue),
				],
				new Point(0, 0),
				new Point(1, 1)), area);
			canvas.FillRectangle(area);

			canvas.StrokeColor = Colors.White.WithAlpha(0.6f);
			canvas.StrokeSize = 2;
			for (var x = area.Left - area.Height; x < area.Right; x += 10)
				canvas.DrawLine(x, area.Bottom, x + area.Height, area.Top);
			canvas.RestoreState();
		}

		void DrawMeasuredBox(ICanvas canvas, float x, float y)
		{
			canvas.StrokeColor = Colors.LightGray;
			canvas.StrokeSize = 1;
			canvas.StrokeDashPattern = new float[] { 4, 4 };
			canvas.DrawRectangle(x, y, MeasuredSize.Width, MeasuredSize.Height);
			canvas.StrokeDashPattern = null;
		}
	}
}
