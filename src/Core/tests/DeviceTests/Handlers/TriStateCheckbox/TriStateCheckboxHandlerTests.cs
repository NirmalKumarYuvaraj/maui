using System.Threading.Tasks;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Xunit;
#if IOS || MACCATALYST
using CoreGraphics;
using UIKit;
#endif

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.CheckBox)]
	public class TriStateCheckboxHandlerTests : CoreHandlerTestBase<TriStateCheckboxHandler, TriStateCheckboxStub>
	{
		Task AssertContainsColor(TriStateCheckboxHandler handler, Color color) =>
#if IOS || MACCATALYST
			AssertImageColor(handler, color, contains: true);
#else
			handler.PlatformView.AssertContainsColor(color, MauiContext);
#endif

		Task AssertDoesNotContainColor(TriStateCheckboxHandler handler, Color color) =>
#if IOS || MACCATALYST
			AssertImageColor(handler, color, contains: false);
#else
			handler.PlatformView.AssertDoesNotContainColor(color, MauiContext);
#endif

#if IOS || MACCATALYST
		static async Task AssertImageColor(TriStateCheckboxHandler handler, Color color, bool contains)
		{
			var view = handler.PlatformView;
			view.LayoutIfNeeded();
			// A 1x snapshot can antialias every pixel of the thin glyph; render at 3x.
			using var format = new UIGraphicsImageRendererFormat { Scale = 1 };
			using var renderer = new UIGraphicsImageRenderer(new CGSize(view.Bounds.Width * 3, view.Bounds.Height * 3), format);
			using var image = renderer.CreateImage(context =>
			{
				context.CGContext.ScaleCTM(3, 3);
				view.Layer.RenderInContext(context.CGContext);
			});
			if (contains)
				await image.AssertContainsColor(color);
			else
				await image.AssertDoesNotContainColor(color.ToPlatform());
		}
#endif

		[Theory]
		[InlineData(true)]
		[InlineData(null)]
		public async Task CheckColorInitializesAndUpdatesIndependently(bool? state)
		{
			var checkbox = new TriStateCheckboxStub
			{
				IsChecked = state,
				Foreground = new SolidPaint(Colors.Green),
				CheckColor = Colors.Red,
			};

			await InvokeOnMainThreadAsync(async () =>
			{
				var handler = CreateHandler(checkbox);
				await AssertContainsColor(handler, Colors.Red);
				await AssertContainsColor(handler, Colors.Green);

				checkbox.CheckColor = Colors.Blue;
				handler.UpdateValue(nameof(ITriStateCheckbox.CheckColor));
				await AssertContainsColor(handler, Colors.Blue);
				await AssertContainsColor(handler, Colors.Green);
				await AssertDoesNotContainColor(handler, Colors.Red);

				checkbox.Foreground = new SolidPaint(Colors.Purple);
				handler.UpdateValue(nameof(ITriStateCheckbox.Foreground));
				await AssertContainsColor(handler, Colors.Blue);
				await AssertContainsColor(handler, Colors.Purple);
			});
		}

		[Theory]
		[InlineData(true)]
		[InlineData(null)]
		public async Task ClearingCheckColorRestoresDefaultGlyph(bool? state)
		{
			var checkbox = new TriStateCheckboxStub
			{
				IsChecked = state,
				Foreground = new SolidPaint(Colors.Green),
			};

			await InvokeOnMainThreadAsync(async () =>
			{
				var handler = CreateHandler(checkbox);
				await AssertDoesNotContainColor(handler, Colors.Red);

				for (int i = 0; i < 2; i++)
				{
					checkbox.CheckColor = Colors.Red;
					handler.UpdateValue(nameof(ITriStateCheckbox.CheckColor));
					await AssertContainsColor(handler, Colors.Red);

					checkbox.CheckColor = null;
					handler.UpdateValue(nameof(ITriStateCheckbox.CheckColor));
					await AssertDoesNotContainColor(handler, Colors.Red);
					await AssertContainsColor(handler, Colors.Green);
				}
			});
		}

		[Theory]
		[InlineData(true)]
		[InlineData(null)]
		public async Task DisabledGlyphUsesCheckColor(bool? state)
		{
			var checkbox = new TriStateCheckboxStub
			{
				IsChecked = state,
				CheckColor = Colors.Red,
				IsEnabled = false,
			};

			await InvokeOnMainThreadAsync(() => AssertContainsColor(CreateHandler(checkbox), Colors.Red));
		}

		[Fact]
		public async Task CheckColorRemainsCorrectAcrossStateChanges()
		{
			var checkbox = new TriStateCheckboxStub
			{
				CheckColor = Colors.Red,
				Foreground = new SolidPaint(Colors.Green),
			};

			await InvokeOnMainThreadAsync(async () =>
			{
				var handler = CreateHandler(checkbox);
				await AssertDoesNotContainColor(handler, Colors.Red);

				checkbox.IsChecked = true;
				handler.UpdateValue(nameof(ITriStateCheckbox.IsChecked));
				await AssertContainsColor(handler, Colors.Red);

				checkbox.IsChecked = null;
				handler.UpdateValue(nameof(ITriStateCheckbox.IsChecked));
				await AssertContainsColor(handler, Colors.Red);

				checkbox.IsChecked = false;
				handler.UpdateValue(nameof(ITriStateCheckbox.IsChecked));
				await AssertDoesNotContainColor(handler, Colors.Red);
			});
		}
	}
}
