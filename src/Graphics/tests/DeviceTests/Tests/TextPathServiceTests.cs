using System;
using Microsoft.Maui.Graphics.Platform;
using Xunit;

namespace Microsoft.Maui.Graphics.DeviceTests;

public class TextPathServiceTests
{
	[Theory]
	[InlineData(float.NaN)]
	[InlineData(float.PositiveInfinity)]
	[InlineData(float.NegativeInfinity)]
	public void RejectsNonFiniteFontSize(float fontSize)
	{
		Assert.Throws<ArgumentOutOfRangeException>(() => new PlatformTextPathService().GetTextPath("Text", null, fontSize));
	}

	[Theory]
	[InlineData(null, 24f)]
	[InlineData("", 24f)]
	[InlineData("Text", 0f)]
	[InlineData("Text", -5f)]
	public void ReturnsEmptyPathForEmptyInput(string value, float fontSize)
	{
		var path = new PlatformTextPathService().GetTextPath(value, null, fontSize);

		Assert.NotNull(path);
		Assert.Equal(0, path.Count);
	}

	[Fact]
	public void WhitespaceProducesNoGeometry()
	{
		var path = new PlatformTextPathService().GetTextPath("   ", null, 24);

		Assert.Equal(0, path.Count);
	}

	[Fact]
	public void TextOutlineFitsWithinMeasuredStringSize()
	{
		const float fontSize = 40;
		const string text = "MAUI";

		var path = new PlatformTextPathService().GetTextPath(text, null, fontSize);
		var size = new PlatformStringSizeService().GetStringSize(text, null, fontSize);
		var bounds = path.GetBoundsByFlattening();

		Assert.True(path.SubPathCount >= text.Length, $"Expected at least {text.Length} contours, got {path.SubPathCount}.");
		Assert.True(bounds.Width > 0 && bounds.Height > 0, $"Unexpected bounds {bounds}.");

		// The path uses a top-left origin aligned with the measured layout box.
		const float tolerance = 2;
		Assert.True(bounds.Left >= -tolerance, $"Bounds {bounds} start left of the layout box.");
		Assert.True(bounds.Top >= -tolerance, $"Bounds {bounds} start above the layout box.");
		Assert.True(bounds.Right <= size.Width + tolerance, $"Bounds {bounds} exceed measured width {size.Width}.");
		Assert.True(bounds.Bottom <= size.Height + tolerance, $"Bounds {bounds} exceed measured height {size.Height}.");
	}

	[Fact]
	public void LineBreaksStartNewLines()
	{
		var service = new PlatformTextPathService();

		var singleLine = service.GetTextPath("AB", null, 30).GetBoundsByFlattening();
		var twoLines = service.GetTextPath("A\nB", null, 30).GetBoundsByFlattening();

		Assert.True(twoLines.Height > singleLine.Height * 1.5f, $"Single line {singleLine}, two lines {twoLines}.");
		Assert.True(twoLines.Width < singleLine.Width, $"Single line {singleLine}, two lines {twoLines}.");
	}

	[Fact]
	public void OutlineScalesWithFontSize()
	{
		var service = new PlatformTextPathService();

		var small = service.GetTextPath("Hello", null, 20).GetBoundsByFlattening();
		var large = service.GetTextPath("Hello", null, 40).GetBoundsByFlattening();

		Assert.InRange(large.Width / small.Width, 1.7f, 2.3f);
		Assert.InRange(large.Height / small.Height, 1.7f, 2.3f);
	}
}
