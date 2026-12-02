#nullable enable
using System;
using Android.Graphics;
using Android.Text;
using APath = Android.Graphics.Path;

namespace Microsoft.Maui.Graphics.Platform
{
	/// <summary>
	/// An Android implementation of <see cref="ITextPathService"/> based on <c>Paint.GetTextPath</c>.
	/// </summary>
	public class PlatformTextPathService : ITextPathService
	{
		/// <inheritdoc/>
		public PathF GetTextPath(string? value, IFont? font, float fontSize)
		{
			var path = new PathF();

			if (float.IsNaN(fontSize) || float.IsInfinity(fontSize))
				throw new ArgumentOutOfRangeException(nameof(fontSize), "Font size must be finite.");

			if (string.IsNullOrEmpty(value) || fontSize <= 0)
				return path;

			using var textPaint = new TextPaint(PaintFlags.AntiAlias) { TextSize = fontSize };
			textPaint.SetTypeface(font?.ToTypeface() ?? Typeface.Default);

			// Use the same layout as PlatformStringSizeService so that line positions match the measured size.
			using var layout = TextLayoutUtils.CreateLayout(value, textPaint, null, Layout.Alignment.AlignNormal);

			// On older API levels the layout text may contain an extra direction mark, so offsets
			// must be resolved against the layout text rather than the original value.
			var layoutText = layout.Text ?? value;

			using var nativePath = new APath();
			using var linePath = new APath();

			for (var line = 0; line < layout.LineCount; line++)
			{
				var start = layout.GetLineStart(line);
				var end = layout.GetLineEnd(line);

				while (end > start && IsLineTerminator(layoutText[end - 1]))
					end--;

				if (end <= start)
					continue;

				linePath.Reset();
				textPaint.GetTextPath(layoutText, start, end, layout.GetLineLeft(line), layout.GetLineBaseline(line), linePath);
				nativePath.AddPath(linePath);
			}

			if (OperatingSystem.IsAndroidVersionAtLeast(34))
				AppendCurves(nativePath, path);
			else
				AppendFlattened(nativePath, path, fontSize);

			return path;
		}

		static bool IsLineTerminator(char c)
			=> c == '\n' || c == '\r' || c == '\u2028' || c == '\u2029';

		[System.Runtime.Versioning.SupportedOSPlatform("android34.0")]
		static void AppendCurves(APath source, PathF target)
		{
			using var iterator = source.PathIterator;
			var points = new float[8];
			var hasOpenFigure = false;
			PointF figureStart = default;

			while (iterator.HasNext)
			{
				var verb = (PathVerb)iterator.Next(points, 0);

				// Points include the current point at index 0-1 for every verb except Move.
				switch (verb)
				{
					case PathVerb.Move:
						figureStart = new PointF(points[0], points[1]);
						target.MoveTo(figureStart);
						hasOpenFigure = true;
						break;
					case PathVerb.Line:
						EnsureFigure(target, ref hasOpenFigure, figureStart);
						target.LineTo(points[2], points[3]);
						break;
					case PathVerb.Quad:
						EnsureFigure(target, ref hasOpenFigure, figureStart);
						target.QuadTo(points[2], points[3], points[4], points[5]);
						break;
					case PathVerb.Conic:
						EnsureFigure(target, ref hasOpenFigure, figureStart);
						AppendConic(target, points[0], points[1], points[2], points[3], points[4], points[5], points[6]);
						break;
					case PathVerb.Cubic:
						EnsureFigure(target, ref hasOpenFigure, figureStart);
						target.CurveTo(points[2], points[3], points[4], points[5], points[6], points[7]);
						break;
					case PathVerb.Close:
						if (hasOpenFigure)
						{
							target.Close();
							hasOpenFigure = false;
						}
						break;
					case PathVerb.Done:
						return;
				}
			}
		}

		// A segment that follows Close without an explicit Move continues from the start of the closed figure.
		static void EnsureFigure(PathF target, ref bool hasOpenFigure, PointF figureStart)
		{
			if (hasOpenFigure)
				return;

			target.MoveTo(figureStart);
			hasOpenFigure = true;
		}

		// Approximates a rational quadratic (conic) segment with a cubic. Exact when the weight is 1.
		static void AppendConic(PathF target, float x0, float y0, float cx, float cy, float x1, float y1, float weight)
		{
			var k = 4f * weight / (3f * (1f + weight));
			target.CurveTo(
				x0 + k * (cx - x0), y0 + k * (cy - y0),
				x1 + k * (cx - x1), y1 + k * (cy - y1),
				x1, y1);
		}

		static void AppendFlattened(APath source, PathF target, float fontSize)
		{
			// Sample roughly every 1/32 of an em, but never finer than half a unit.
			var step = Math.Max(0.5f, fontSize / 32f);
			var position = new float[2];

			using var measure = new PathMeasure(source, false);

			do
			{
				var length = measure.Length;
				if (length <= 0)
					continue;

				var steps = Math.Max(2, (int)Math.Ceiling(length / step));

				if (!measure.GetPosTan(0, position, null))
					throw new InvalidOperationException("Android could not measure the glyph contour.");
				target.MoveTo(position[0], position[1]);

				for (var i = 1; i <= steps; i++)
				{
					var distance = i == steps ? length : length * (i / (float)steps);
					if (!measure.GetPosTan(distance, position, null))
						throw new InvalidOperationException("Android could not measure the glyph contour.");
					target.LineTo(position[0], position[1]);
				}

				if (measure.IsClosed)
					target.Close();
			}
			while (measure.NextContour());
		}
	}
}
