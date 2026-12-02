#nullable enable
using System;
using CoreGraphics;
using CoreText;
using Foundation;

namespace Microsoft.Maui.Graphics.Platform
{
	/// <summary>
	/// An Apple platform implementation of <see cref="ITextPathService"/> based on CoreText glyph outlines.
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

			using var requestedFont = font?.ToCTFont(fontSize) ?? FontExtensions.GetDefaultCTFont(fontSize);
			var traits = (CTFontSymbolicTraits)0;
			if (font?.Weight >= FontWeights.Bold)
				traits |= CTFontSymbolicTraits.Bold;
			if (font?.StyleType == FontStyleType.Italic || font?.StyleType == FontStyleType.Oblique)
				traits |= CTFontSymbolicTraits.Italic;

			using var styledFont = traits == 0 ? null : requestedFont.WithSymbolicTraits(fontSize, traits, traits);
			var baseFont = styledFont ?? requestedFont;

			// Force left alignment so the generous frame width below never shifts lines horizontally.
			using var paragraphStyle = new CTParagraphStyle(new CTParagraphStyleSettings { Alignment = CTTextAlignment.Left });

			var attributes = new CTStringAttributes
			{
				Font = baseFont,
				ParagraphStyle = paragraphStyle
			};

			using var attributedString = new NSAttributedString(value, attributes);
			using var framesetter = new CTFramesetter(attributedString);

			var range = new NSRange(0, attributedString.Length);
			var measuredSize = framesetter.SuggestFrameSize(range, null, new CGSize(float.MaxValue, float.MaxValue), out _);

			// Pad the frame so rounding never causes wrapping or drops the last line. Lines are laid out
			// from the top of the frame, so the padding does not affect the resulting coordinates.
			nfloat frameWidth = (nfloat)Math.Ceiling(measuredSize.Width) + 2;
			nfloat frameHeight = (nfloat)Math.Ceiling(measuredSize.Height) + 2;

			using var framePath = new CGPath();
			framePath.AddRect(new CGRect(0, 0, frameWidth, frameHeight));

			using var frame = framesetter.GetFrame(range, framePath, null);
			if (frame is null)
				throw new InvalidOperationException("CoreText could not create a text frame.");

			var lines = frame.GetLines();
			if (lines.Length == 0)
				return path;

			var lineOrigins = new CGPoint[lines.Length];
			frame.GetLineOrigins(new NSRange(0, 0), lineOrigins);

			var converter = new GraphicsExtensions.PathConverter(path);

			for (var lineIndex = 0; lineIndex < lines.Length; lineIndex++)
			{
				using var line = lines[lineIndex];

				// CoreText uses a bottom-left origin; convert the baseline to a top-left origin.
				var baselineX = lineOrigins[lineIndex].X;
				var baselineY = frameHeight - lineOrigins[lineIndex].Y;

				foreach (var run in line.GetGlyphRuns())
				{
					using (run)
					{
						AppendRun(run, baseFont, baselineX, baselineY, converter);
					}
				}
			}

			return path;
		}

		static void AppendRun(CTRun run, CTFont baseFont, nfloat baselineX, nfloat baselineY, GraphicsExtensions.PathConverter converter)
		{
			var glyphs = run.GetGlyphs();
			if (glyphs.Length == 0)
				return;

			var positions = run.GetPositions();

			// Runs may use a fallback font (e.g. for characters missing from the requested font).
			var attributedFont = run.GetAttributes()?.Font;
			var runFont = attributedFont ?? baseFont;

			try
			{
				for (var i = 0; i < glyphs.Length && i < positions.Length; i++)
				{
					// Flip the glyph vertically (glyph outlines are y-up) and move it to its position on the baseline.
					var transform = new CGAffineTransform(1, 0, 0, -1, baselineX + positions[i].X, baselineY - positions[i].Y);

					using var glyphPath = runFont.GetPathForGlyph(glyphs[i], ref transform);
					if (glyphPath is null || glyphPath.IsEmpty)
						continue;

					glyphPath.Apply(converter.ApplyCGPathFunction);
				}
			}
			finally
			{
				// The attribute getter returns a new managed wrapper; never dispose the caller-owned base font.
				if (attributedFont is not null && !ReferenceEquals(attributedFont, baseFont))
					attributedFont.Dispose();
			}
		}
	}
}
