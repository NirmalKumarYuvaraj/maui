#nullable disable
using System;
using Android.Views;
using AndroidX.RecyclerView.Widget;
using AView = Android.Views.View;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	internal sealed class StaggeredLayoutManager : StaggeredGridLayoutManager
	{
		internal StaggeredLayoutManager(StaggeredItemsLayout layout)
			: base(layout.Span, layout.Orientation == ItemsLayoutOrientation.Vertical ? Vertical : Horizontal)
		{
		}

		internal static void UpdateLayoutParameters(AView view, StaggeredItemsLayout layout, bool fullSpan)
		{
			if (layout is null)
			{
				return;
			}

			var parameters = view.LayoutParameters as StaggeredGridLayoutManager.LayoutParams
				?? new StaggeredGridLayoutManager.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent);

			parameters.FullSpan = fullSpan;
			parameters.Width = layout.Orientation == ItemsLayoutOrientation.Vertical
				? ViewGroup.LayoutParams.MatchParent : ViewGroup.LayoutParams.WrapContent;
			parameters.Height = layout.Orientation == ItemsLayoutOrientation.Horizontal
				? ViewGroup.LayoutParams.MatchParent : ViewGroup.LayoutParams.WrapContent;
			view.LayoutParameters = parameters;
		}

		internal static (int First, int Center, int Last) GetVisibleItems(RecyclerView recyclerView)
		{
			if (recyclerView.GetAdapter() is not IItemsViewAdapter adapter
				|| recyclerView.GetLayoutManager() is not StaggeredGridLayoutManager manager)
			{
				return (-1, -1, -1);
			}

			var source = adapter.ItemsSource;
			int start = source.HasHeader ? 1 : 0;
			int end = source.Count - (source.HasFooter ? 1 : 0);
			int first = int.MaxValue;
			int last = -1;
			int center = -1;
			double nearest = double.MaxValue;
			double centerX = (recyclerView.PaddingLeft + recyclerView.Width - recyclerView.PaddingRight) / 2.0;
			double centerY = (recyclerView.PaddingTop + recyclerView.Height - recyclerView.PaddingBottom) / 2.0;

			// A lane can contain several visible items; inspect attached children, not adapter order
			// or uniform-row arithmetic. Supplementary-only viewports have no visible data indexes.
			for (int i = 0; i < manager.ChildCount; i++)
			{
				var child = manager.GetChildAt(i);
				int position = recyclerView.GetChildAdapterPosition(child);
				if (position < start || position >= end || !IsVisible(recyclerView, manager, child))
				{
					continue;
				}

				first = Math.Min(first, position);
				last = Math.Max(last, position);
				double x = (manager.GetDecoratedLeft(child) + manager.GetDecoratedRight(child)) / 2.0 - centerX;
				double y = (manager.GetDecoratedTop(child) + manager.GetDecoratedBottom(child)) / 2.0 - centerY;
				double distance = x * x + y * y;
				if (distance < nearest || (distance == nearest && position < center))
				{
					nearest = distance;
					center = position;
				}
			}

			return last < 0 ? (-1, -1, -1) : (first - start, center - start, last - start);
		}

		internal static (int Position, int Offset) CaptureAnchor(RecyclerView recyclerView)
		{
			var manager = recyclerView.GetLayoutManager();
			if (manager is null || recyclerView.GetAdapter() is not IItemsViewAdapter adapter)
			{
				return (-1, 0);
			}

			int position = int.MaxValue;
			AView anchor = null;
			int start = adapter.ItemsSource.HasHeader ? 1 : 0;
			int end = adapter.ItemsSource.Count - (adapter.ItemsSource.HasFooter ? 1 : 0);
			for (int i = 0; i < manager.ChildCount; i++)
			{
				var child = manager.GetChildAt(i);
				int candidate = recyclerView.GetChildAdapterPosition(child);
				if (candidate >= start && candidate < end && candidate < position && IsVisible(recyclerView, manager, child))
				{
					position = candidate;
					anchor = child;
				}
			}

			if (anchor is null)
			{
				return (-1, 0);
			}

			var parameters = anchor.LayoutParameters as ViewGroup.MarginLayoutParams;
			int offset = manager.CanScrollVertically()
				? manager.GetDecoratedTop(anchor) - (parameters?.TopMargin ?? 0) - recyclerView.PaddingTop
				: recyclerView.LayoutDirection == global::Android.Views.LayoutDirection.Rtl
					? recyclerView.Width - recyclerView.PaddingRight - manager.GetDecoratedRight(anchor) - (parameters?.RightMargin ?? 0)
					: manager.GetDecoratedLeft(anchor) - (parameters?.LeftMargin ?? 0) - recyclerView.PaddingLeft;
			return (position, offset);
		}

		internal static void RestoreAnchor(RecyclerView recyclerView, (int Position, int Offset) anchor)
		{
			if (anchor.Position < 0 || anchor.Position >= (recyclerView.GetAdapter()?.ItemCount ?? 0))
			{
				return;
			}

			switch (recyclerView.GetLayoutManager())
			{
				case StaggeredGridLayoutManager staggered:
					staggered.ScrollToPositionWithOffset(anchor.Position, anchor.Offset);
					break;
				case LinearLayoutManager linear:
					linear.ScrollToPositionWithOffset(anchor.Position, anchor.Offset);
					break;
			}
		}

		static bool IsVisible(RecyclerView recyclerView, RecyclerView.LayoutManager manager, AView child) =>
			manager.GetDecoratedRight(child) > recyclerView.PaddingLeft
			&& manager.GetDecoratedLeft(child) < recyclerView.Width - recyclerView.PaddingRight
			&& manager.GetDecoratedBottom(child) > recyclerView.PaddingTop
			&& manager.GetDecoratedTop(child) < recyclerView.Height - recyclerView.PaddingBottom;
	}
}
