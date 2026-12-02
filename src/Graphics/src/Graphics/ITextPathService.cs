#nullable enable
namespace Microsoft.Maui.Graphics
{
	/// <summary>
	/// Defines a service that converts text into a vector <see cref="PathF"/> made of the glyph outlines.
	/// </summary>
	/// <remarks>
	/// The resulting path can be used anywhere a <see cref="PathF"/> is accepted, for example with
	/// <see cref="ICanvas.ClipPath(PathF, WindingMode)"/>, <see cref="ICanvas.FillPath(PathF, WindingMode)"/>
	/// or <see cref="ICanvas.DrawPath(PathF)"/>. Glyph outlines should be filled or clipped using
	/// <see cref="WindingMode.NonZero"/>.
	/// Native font resolution and shaping differ by platform. Apple and Android select bold and italic faces;
	/// intermediate numeric weights may resolve to the regular face. Android before API 34 returns
	/// flattened outlines; rational quadratic segments on newer Android versions are approximated.
	/// </remarks>
	public interface ITextPathService
	{
		/// <summary>
		/// Creates a path containing the outlines of the glyphs used to render <paramref name="value"/>
		/// with the specified font and font size.
		/// </summary>
		/// <param name="value">The text to convert. Explicit line breaks start a new line; text is not wrapped.</param>
		/// <param name="font">The font to use, or <see langword="null"/> to use the platform default font.</param>
		/// <param name="fontSize">The font size, in the same units used by <see cref="ICanvas.FontSize"/>.</param>
		/// <returns>
		/// A new path whose origin (0,0) is the top-left corner of the native text layout box,
		/// with lines left-aligned. Glyphs may extend outside the layout box.
		/// Returns an empty path when <paramref name="value"/> is <see langword="null"/> or empty, or
		/// <paramref name="fontSize"/> is not positive. Glyphs without vector outlines (for example bitmap
		/// color emoji) contribute no geometry.
		/// </returns>
		/// <exception cref="System.ArgumentOutOfRangeException">
		/// <paramref name="fontSize"/> is NaN or infinite.
		/// </exception>
		PathF GetTextPath(string? value, IFont? font, float fontSize);
	}
}
