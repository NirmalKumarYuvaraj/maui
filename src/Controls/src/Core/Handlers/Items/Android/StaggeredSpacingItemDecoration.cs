#nullable disable
using System;
using Android.Content;
using Android.Views;
using AndroidX.RecyclerView.Widget;
using ARect = Android.Graphics.Rect;
using AView = Android.Views.View;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	internal sealed class StaggeredSpacingItemDecoration : RecyclerView.ItemDecoration
	{
		readonly int _horizontalSpacing;
		readonly int _verticalSpacing;

		internal StaggeredSpacingItemDecoration(Context context, StaggeredItemsLayout layout)
		{
			_horizontalSpacing = (int)Math.Round(context.ToPixels(layout.HorizontalItemSpacing));
			_verticalSpacing = (int)Math.Round(context.ToPixels(layout.VerticalItemSpacing));
		}

		public override void GetItemOffsets(ARect outRect, AView view, RecyclerView parent, RecyclerView.State state)
		{
			outRect.Set(0, 0, 0, 0);
			if (parent.GetLayoutManager() is not StaggeredGridLayoutManager manager
				|| view.LayoutParameters is not StaggeredGridLayoutManager.LayoutParams parameters
				|| parent.GetAdapter() is not IItemsViewAdapter adapter)
			{
				return;
			}

			var source = adapter.ItemsSource;
			int position = parent.GetChildAdapterPosition(view);
			if (position < 0 || position >= source.Count)
			{
				return;
			}

			bool vertical = manager.Orientation == StaggeredGridLayoutManager.Vertical;
			int firstData = source.HasHeader ? 1 : 0;
			int dataEnd = source.Count - (source.HasFooter ? 1 : 0);
			int leading = 0;
			if (source.IsFooter(position))
			{
				// Full-span footers begin after the longest lane, including its final gap.
				leading = dataEnd > firstData || source.HasHeader
					? (vertical ? _verticalSpacing : _horizontalSpacing) : 0;
			}
			else if (!parameters.FullSpan)
			{
				int lane = parameters.SpanIndex;
				if (lane >= 0)
				{
					SpacingItemDecoration.GetCrossAxisOffsets(vertical ? _horizontalSpacing : _verticalSpacing,
						lane, 1, manager.SpanCount, out int start, out int end);
					if (vertical)
					{
						// Native staggered span indexes are physical columns, including in RTL.
						outRect.Left = start;
						outRect.Right = end;
					}
					else
					{
						outRect.Top = start;
						outRect.Bottom = end;
					}
				}

				// Native fills the initially empty lanes before appending to a lane.
				// The first item in each lane has no leading inset unless a header precedes it.
				if (source.HasHeader || position - firstData >= manager.SpanCount)
				{
					leading = vertical ? _verticalSpacing : _horizontalSpacing;
				}
			}

			if (vertical)
			{
				outRect.Top = leading;
			}
			else if (parent.LayoutDirection == LayoutDirection.Rtl)
			{
				outRect.Right = leading;
			}
			else
			{
				outRect.Left = leading;
			}
		}
	}
}
