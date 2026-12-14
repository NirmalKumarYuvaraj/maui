#nullable disable
using CoreGraphics;
using Foundation;
using UIKit;

namespace Microsoft.Maui.Controls.Handlers.Items2
{
	internal sealed class StaggeredDefaultCell2 : DefaultCell2
	{
		internal static readonly NSString ReuseId = new NSString("Microsoft.Maui.Controls.StaggeredDefaultCell2");

		[Export("initWithFrame:")]
		[Microsoft.Maui.Controls.Internals.Preserve(Conditional = true)]
		public StaggeredDefaultCell2(CGRect frame) : base(frame)
		{
		}

		public override UICollectionViewLayoutAttributes PreferredLayoutAttributesFittingAttributes(UICollectionViewLayoutAttributes layoutAttributes)
		{
			bool horizontal = StaggeredScrollDirection == UICollectionViewScrollDirection.Horizontal;
			var allocatedSize = layoutAttributes.Size;
			var measured = Label.SizeThatFits(horizontal
				? new CGSize(double.MaxValue, allocatedSize.Height)
				: new CGSize(allocatedSize.Width, double.MaxValue));
			var preferred = (UICollectionViewLayoutAttributes)layoutAttributes.Copy();
			preferred.Size = horizontal
				? new CGSize(measured.Width, allocatedSize.Height)
				: new CGSize(allocatedSize.Width, measured.Height);
			return preferred;
		}
	}
}
