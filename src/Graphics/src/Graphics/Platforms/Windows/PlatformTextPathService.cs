#nullable enable
using System;
using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.Graphics.Canvas.Text;

#if MAUI_GRAPHICS_WIN2D
namespace Microsoft.Maui.Graphics.Win2D
#else
namespace Microsoft.Maui.Graphics.Platform
#endif
{
	/// <summary>
	/// A Windows platform implementation of <see cref="ITextPathService"/> based on
	/// <see cref="CanvasGeometry.CreateText(CanvasTextLayout)"/>.
	/// </summary>
#if MAUI_GRAPHICS_WIN2D
	public partial class W2DTextPathService
#else
	public partial class PlatformTextPathService
#endif
		: ITextPathService
	{
		/// <inheritdoc/>
		public PathF GetTextPath(string? value, IFont? font, float fontSize)
		{
			var path = new PathF();

			if (float.IsNaN(fontSize) || float.IsInfinity(fontSize))
				throw new ArgumentOutOfRangeException(nameof(fontSize), "Font size must be finite.");

			if (string.IsNullOrEmpty(value) || fontSize <= 0)
				return path;

			// Use the same layout settings as the string size service so the outline matches the measured size.
			using var format = font.ToCanvasTextFormat(fontSize);
			format.WordWrapping = CanvasWordWrapping.NoWrap;

			var device = CanvasDevice.GetSharedDevice();

			using var textLayout = new CanvasTextLayout(device, value, format, float.MaxValue, float.MaxValue)
			{
				HorizontalAlignment = CanvasHorizontalAlignment.Left,
				VerticalAlignment = CanvasVerticalAlignment.Top
			};

			using var geometry = CanvasGeometry.CreateText(textLayout);

			// Reduce the geometry to lines and cubic Béziers, which map directly onto PathF segments.
			using var simplified = geometry.Simplify(CanvasGeometrySimplification.CubicsAndLines);
			simplified.SendPathTo(new PathFReceiver(path));

			return path;
		}

		sealed partial class PathFReceiver : ICanvasPathReceiver
		{
			readonly PathF _path;

			public PathFReceiver(PathF path) => _path = path;

			public void BeginFigure(Vector2 startPoint, CanvasFigureFill figureFill)
			{
				_path.MoveTo(startPoint.X, startPoint.Y);
			}

			public void AddLine(Vector2 endPoint)
			{
				_path.LineTo(endPoint.X, endPoint.Y);
			}

			public void AddQuadraticBezier(Vector2 controlPoint, Vector2 endPoint)
			{
				_path.QuadTo(controlPoint.X, controlPoint.Y, endPoint.X, endPoint.Y);
			}

			public void AddCubicBezier(Vector2 controlPoint1, Vector2 controlPoint2, Vector2 endPoint)
			{
				_path.CurveTo(controlPoint1.X, controlPoint1.Y, controlPoint2.X, controlPoint2.Y, endPoint.X, endPoint.Y);
			}

			// Simplify(CubicsAndLines) must remove all arcs before calling this receiver.
			public void AddArc(Vector2 endPoint, float radiusX, float radiusY, float rotationAngle, CanvasSweepDirection sweepDirection, CanvasArcSize arcSize)
			{
				throw new InvalidOperationException("Simplified text geometry unexpectedly contains an arc.");
			}

			public void EndFigure(CanvasFigureLoop figureLoop)
			{
				if (figureLoop == CanvasFigureLoop.Closed)
					_path.Close();
			}

			public void SetFilledRegionDetermination(CanvasFilledRegionDetermination filledRegionDetermination)
			{
			}

			public void SetSegmentOptions(CanvasFigureSegmentOptions figureSegmentOptions)
			{
			}
		}
	}
}
