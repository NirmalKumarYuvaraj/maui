using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public partial class StaggeredLayout : ContentPage
{
	public StaggeredLayout() => InitializeComponent();

	[Collection("Xaml Inflation")]
	public class Tests
	{
		[Theory]
		[XamlInflatorData]
		internal void InflatesObjectAndShortcutSyntax(XamlInflator inflator)
		{
			var page = new StaggeredLayout(inflator);
			var vertical = Assert.IsType<StaggeredItemsLayout>(page.vertical.ItemsLayout);
			Assert.Equal(ItemsLayoutOrientation.Vertical, vertical.Orientation);
			Assert.Equal(3, vertical.Span);
			Assert.Equal(4, vertical.HorizontalItemSpacing);
			Assert.Equal(8, vertical.VerticalItemSpacing);

			var horizontal = Assert.IsType<StaggeredItemsLayout>(page.horizontal.ItemsLayout);
			Assert.Equal(ItemsLayoutOrientation.Horizontal, horizontal.Orientation);
			Assert.Equal(2, horizontal.Span);
		}
	}
}
