#nullable disable
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using CoreGraphics;
using Foundation;
using UIKit;

namespace Microsoft.Maui.Controls.Handlers.Items2
{
	// Only geometry is cached for unrealized items; UIKit remains responsible for creating cells.
	internal sealed class StaggeredItemsViewLayout2 : UICollectionViewLayout
	{
		const double EstimatedExtent = 44;
		readonly int _span;
		readonly double _crossSpacing;
		readonly double _mainSpacing;
		readonly bool _hasHeader;
		readonly bool _hasFooter;
		readonly List<Entry> _items = new();
		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The lanes contain only managed lists of integer indices and cannot form a native retain cycle.")]
		readonly List<int>[] _lanes;
		double _crossExtent;
		double _laneExtent;
		double _headerExtent;
		double _footerExtent;
		double _contentExtent;
		int _dirtyFrom;
		int _anchorIndex = -1;
		double _anchorOffset;
		bool _updating;
		bool _preferredInvalidation;
		int _scrollTarget = -1;
		ScrollToPosition _scrollPosition;
		bool _scrollAnimating;

		struct Entry
		{
			internal CGRect Frame;
			internal double? MeasuredExtent;
		}

		internal StaggeredItemsViewLayout2(StaggeredItemsLayout layout, LayoutHeaderFooterInfo supplementary)
		{
			ScrollDirection = layout.Orientation == ItemsLayoutOrientation.Horizontal
				? UICollectionViewScrollDirection.Horizontal : UICollectionViewScrollDirection.Vertical;
			_span = layout.Span;
			_crossSpacing = IsHorizontal ? layout.VerticalItemSpacing : layout.HorizontalItemSpacing;
			_mainSpacing = IsHorizontal ? layout.HorizontalItemSpacing : layout.VerticalItemSpacing;
			_hasHeader = supplementary.HasHeader;
			_hasFooter = supplementary.HasFooter;
			_headerExtent = _hasHeader ? EstimatedExtent : 0;
			_footerExtent = _hasFooter ? EstimatedExtent : 0;
			_lanes = new List<int>[_span];
			for (int lane = 0; lane < _span; lane++)
				_lanes[lane] = new List<int>();
		}

		internal UICollectionViewScrollDirection ScrollDirection { get; }
		internal void BeginScrollTo(NSIndexPath indexPath, ScrollToPosition position, bool animated)
		{
			_scrollTarget = (int)indexPath.Item;
			_scrollPosition = position;
			_scrollAnimating = animated;
			_anchorIndex = -1;
		}

		internal void CancelScrollTo()
		{
			_scrollTarget = -1;
			_scrollAnimating = false;
		}

		internal void CompleteScrollAnimation()
		{
			_scrollAnimating = false;
			if (_scrollTarget >= 0 && CollectionView is { } collectionView)
			{
				PrepareLayout();
				collectionView.SetContentOffset(ScrollTargetOffset(collectionView.ContentOffset), false);
			}
		}

		bool IsHorizontal => ScrollDirection == UICollectionViewScrollDirection.Horizontal;
		public override bool FlipsHorizontallyInOppositeLayoutDirection => true;
		public override UIUserInterfaceLayoutDirection DevelopmentLayoutDirection => UIUserInterfaceLayoutDirection.LeftToRight;
		bool IsRightToLeft => CollectionView?.EffectiveUserInterfaceLayoutDirection == UIUserInterfaceLayoutDirection.RightToLeft;
		double Start(CGRect frame) => IsHorizontal ? frame.X : frame.Y;
		double End(CGRect frame) => IsHorizontal ? frame.Right : frame.Bottom;
		double Extent(CGSize size) => IsHorizontal ? size.Width : size.Height;
		CGRect Frame(double main, double cross, double mainExtent, double crossExtent) => IsHorizontal
			? new CGRect(main, cross, mainExtent, crossExtent)
			: new CGRect(cross, main, crossExtent, mainExtent);
		CGRect Mirror(CGRect frame) => IsRightToLeft
			? new CGRect((IsHorizontal ? _contentExtent : _crossExtent) - frame.Right, frame.Y, frame.Width, frame.Height)
			: frame;

		public override CGSize CollectionViewContentSize => IsHorizontal
			? new CGSize(_contentExtent, _crossExtent) : new CGSize(_crossExtent, _contentExtent);

		public override void PrepareLayout()
		{
			base.PrepareLayout();
			var collectionView = CollectionView;
			if (collectionView is null)
				return;

			var insets = collectionView.AdjustedContentInset;
			double cross = IsHorizontal
				? collectionView.Bounds.Height - insets.Top - insets.Bottom
				: collectionView.Bounds.Width - insets.Left - insets.Right;
			if (!double.IsFinite(cross))
				throw new NotSupportedException("StaggeredItemsLayout requires a finite cross-axis viewport.");

			cross = Math.Max(0, cross);
			if (Math.Abs(cross - _crossExtent) > 0.01)
			{
				CaptureAnchor();
				_crossExtent = cross;
				_laneExtent = Math.Max(0, (cross - (_span - 1) * _crossSpacing) / _span);
				ClearMeasurements(0);
				_headerExtent = _hasHeader ? EstimatedExtent : 0;
				_footerExtent = _hasFooter ? EstimatedExtent : 0;
			}

			int count = collectionView.NumberOfSections() > 0 ? (int)collectionView.NumberOfItemsInSection(0) : 0;
			if (_items.Count != count)
			{
				_dirtyFrom = Math.Min(_dirtyFrom, Math.Min(_items.Count, count));
				if (_items.Count > count)
					_items.RemoveRange(count, _items.Count - count);
				while (_items.Count < count)
					_items.Add(default);
			}

			RebuildGeometry();
		}

		void ClearMeasurements(int from)
		{
			from = Math.Max(0, from);
			for (int i = from; i < _items.Count; i++)
			{
				var entry = _items[i];
				entry.MeasuredExtent = null;
				_items[i] = entry;
			}
			_dirtyFrom = Math.Min(_dirtyFrom, from);
		}

		void RebuildGeometry()
		{
			if (_dirtyFrom > _items.Count)
				return;

			// Each lane is ordered on the scrolling axis. Truncating its suffix also restores its
			// placement checkpoint, without revisiting the unaffected prefix of the source.
			for (int lane = 0; lane < _span; lane++)
			{
				var indices = _lanes[lane];
				int low = 0, high = indices.Count;
				while (low < high)
				{
					int mid = low + (high - low) / 2;
					if (indices[mid] < _dirtyFrom)
						low = mid + 1;
					else
						high = mid;
				}
				if (low < indices.Count)
					indices.RemoveRange(low, indices.Count - low);
			}

			for (int i = _dirtyFrom; i < _items.Count; i++)
			{
				int shortest = 0;
				double main = NextStart(0);
				for (int lane = 1; lane < _span; lane++)
				{
					double candidate = NextStart(lane);
					if (candidate < main)
					{
						main = candidate;
						shortest = lane;
					}
				}

				var entry = _items[i];
				entry.Frame = Frame(main, shortest * (_laneExtent + _crossSpacing),
					entry.MeasuredExtent ?? EstimatedExtent, _laneExtent);
				_items[i] = entry;
				_lanes[shortest].Add(i);
			}

			double last = _headerExtent;
			for (int lane = 0; lane < _span; lane++)
			{
				var indices = _lanes[lane];
				if (indices.Count > 0)
					last = Math.Max(last, End(_items[indices[indices.Count - 1]].Frame));
			}
			_contentExtent = last + _footerExtent;
			_dirtyFrom = _items.Count + 1;
		}

		double NextStart(int lane)
		{
			var indices = _lanes[lane];
			return indices.Count == 0 ? _headerExtent : End(_items[indices[indices.Count - 1]].Frame) + _mainSpacing;
		}

		public override UICollectionViewLayoutAttributes LayoutAttributesForItem(NSIndexPath indexPath)
		{
			if (indexPath.Section != 0 || indexPath.Item < 0 || indexPath.Item >= _items.Count)
				return null;
			var attributes = UICollectionViewLayoutAttributes.CreateForCell(indexPath);
			attributes.Frame = _items[(int)indexPath.Item].Frame;
			return attributes;
		}

		public override UICollectionViewLayoutAttributes LayoutAttributesForSupplementaryView(NSString kind, NSIndexPath indexPath)
		{
			bool header = kind == UICollectionElementKindSectionKey.Header;
			if (indexPath.Section != 0 || indexPath.Item != 0 ||
				(!header && kind != UICollectionElementKindSectionKey.Footer) || (header ? !_hasHeader : !_hasFooter))
				return null;
			var attributes = UICollectionViewLayoutAttributes.CreateForSupplementaryView<UICollectionViewLayoutAttributes>(kind, indexPath);
			attributes.Frame = Frame(header ? 0 : _contentExtent - _footerExtent, 0,
				header ? _headerExtent : _footerExtent, _crossExtent);
			return attributes;
		}

		public override UICollectionViewLayoutAttributes[] LayoutAttributesForElementsInRect(CGRect rect)
		{
			var result = new List<UICollectionViewLayoutAttributes>();
			for (int lane = 0; lane < _span; lane++)
			{
				var indices = _lanes[lane];
				int low = 0, high = indices.Count;
				while (low < high)
				{
					int mid = low + (high - low) / 2;
					if (End(_items[indices[mid]].Frame) < Start(rect))
						low = mid + 1;
					else
						high = mid;
				}
				for (int i = low; i < indices.Count; i++)
				{
					int item = indices[i];
					var frame = _items[item].Frame;
					if (Start(frame) > End(rect))
						break;
					if (frame.IntersectsWith(rect))
						result.Add(LayoutAttributesForItem(NSIndexPath.FromItemSection(item, 0)));
				}
			}
			AddSupplementary(result, UICollectionElementKindSectionKey.Header, rect);
			AddSupplementary(result, UICollectionElementKindSectionKey.Footer, rect);
			return result.ToArray();
		}

		void AddSupplementary(List<UICollectionViewLayoutAttributes> result, NSString kind, CGRect rect)
		{
			var attributes = LayoutAttributesForSupplementaryView(kind, NSIndexPath.FromItemSection(0, 0));
			if (attributes is not null && attributes.Frame.IntersectsWith(rect))
				result.Add(attributes);
		}

		public override bool ShouldInvalidateLayout(
			UICollectionViewLayoutAttributes preferredAttributes, UICollectionViewLayoutAttributes originalAttributes)
			=> Math.Abs(Extent(preferredAttributes.Size) - Extent(originalAttributes.Size)) > 0.01;

		public override UICollectionViewLayoutInvalidationContext GetInvalidationContext(
			UICollectionViewLayoutAttributes preferredAttributes, UICollectionViewLayoutAttributes originalAttributes)
		{
			var context = base.GetInvalidationContext(preferredAttributes, originalAttributes);
			double extent = Extent(preferredAttributes.Size);
			if (!double.IsFinite(extent) || extent < 0)
				return context;

			var visiblePaths = CollectionView.IndexPathsForVisibleItems;
			CaptureAnchor(visiblePaths);
			int firstChanged = _items.Count;
			if (preferredAttributes.RepresentedElementCategory == UICollectionElementCategory.Cell)
			{
				int index = (int)preferredAttributes.IndexPath.Item;
				if (index >= 0 && index < _items.Count)
				{
					var entry = _items[index];
					entry.MeasuredExtent = extent;
					_items[index] = entry;
					_dirtyFrom = Math.Min(_dirtyFrom, index);
					firstChanged = index;
				}
			}
			else if (preferredAttributes.RepresentedElementKind == UICollectionElementKindSectionKey.Header)
			{
				_headerExtent = extent;
				_dirtyFrom = 0;
				firstChanged = 0;
			}
			else
			{
				_footerExtent = extent;
				_dirtyFrom = Math.Min(_dirtyFrom, _items.Count);
			}

			RebuildGeometry();
			List<NSIndexPath> affected = null;
			for (int i = 0; i < visiblePaths.Length; i++)
			{
				if (visiblePaths[i].Item < firstChanged)
					continue;
				affected ??= new List<NSIndexPath>();
				affected.Add(visiblePaths[i]);
			}
			if (affected is not null)
				context.InvalidateItems(affected.ToArray());
			if (_hasFooter)
				context.InvalidateSupplementaryElements(UICollectionElementKindSectionKey.Footer,
					new[] { NSIndexPath.FromItemSection(0, 0) });
			var offset = CollectionView.ContentOffset;
			var corrected = _scrollTarget >= 0 && !_scrollAnimating ? ScrollTargetOffset(offset) : AnchorOffset(offset);
			context.ContentOffsetAdjustment = new CGPoint(corrected.X - offset.X, corrected.Y - offset.Y);
			_anchorIndex = -1;
			_preferredInvalidation = true;
			return context;
		}

		public override bool ShouldInvalidateLayoutForBoundsChange(CGRect newBounds)
			=> CollectionView is not null && (IsHorizontal
				? newBounds.Height != CollectionView.Bounds.Height : newBounds.Width != CollectionView.Bounds.Width);

		public override UICollectionViewLayoutInvalidationContext GetInvalidationContextForBoundsChange(CGRect newBounds)
		{
			if (ShouldInvalidateLayoutForBoundsChange(newBounds))
				CaptureAnchor();
			return base.GetInvalidationContextForBoundsChange(newBounds);
		}

		public override void InvalidateLayout(UICollectionViewLayoutInvalidationContext context)
		{
			if (!_preferredInvalidation && context.InvalidateEverything && !_updating)
			{
				CancelScrollTo();
				CaptureAnchor();
				ClearMeasurements(0);
				_headerExtent = _hasHeader ? EstimatedExtent : 0;
				_footerExtent = _hasFooter ? EstimatedExtent : 0;
			}
			_preferredInvalidation = false;
			base.InvalidateLayout(context);
		}

		public override void PrepareForCollectionViewUpdates(UICollectionViewUpdateItem[] updateItems)
		{
			CancelScrollTo();
			CaptureAnchor();
			_updating = true;
			int first = _items.Count;
			int originalAnchor = _anchorIndex;
			bool anchorMoved = false;
			List<int> insertions = null;
			for (int i = 0; i < updateItems.Length; i++)
			{
				var update = updateItems[i];
				int before = update.IndexPathBeforeUpdate is { Section: 0 } oldPath ? (int)oldPath.Item : -1;
				int after = update.IndexPathAfterUpdate is { Section: 0 } newPath ? (int)newPath.Item : -1;
				if (before >= 0)
					first = Math.Min(first, before);
				if (after >= 0)
					first = Math.Min(first, after);

				if (_anchorIndex < 0)
					continue;
				switch (update.UpdateAction)
				{
					case UICollectionUpdateAction.Insert when after >= 0:
						insertions ??= new List<int>();
						insertions.Add(after);
						break;
					case UICollectionUpdateAction.Delete when before >= 0 && before < originalAnchor:
						_anchorIndex--;
						break;
					case UICollectionUpdateAction.Move:
						if (before == originalAnchor)
						{
							_anchorIndex = after;
							anchorMoved = true;
						}
						else if (before < originalAnchor && after >= originalAnchor)
							_anchorIndex--;
						else if (before > originalAnchor && after <= originalAnchor)
							_anchorIndex++;
						break;
				}
			}
			if (insertions is not null && !anchorMoved)
			{
				insertions.Sort();
				for (int i = 0; i < insertions.Count; i++)
				{
					if (insertions[i] <= _anchorIndex)
						_anchorIndex++;
				}
			}
			ClearMeasurements(first);
			base.PrepareForCollectionViewUpdates(updateItems);
		}

		public override void FinalizeCollectionViewUpdates()
		{
			base.FinalizeCollectionViewUpdates();
			_updating = false;
			_anchorIndex = -1;
		}

		void CaptureAnchor(NSIndexPath[] visiblePaths = null)
		{
			if (_anchorIndex >= 0 || CollectionView is null)
				return;
			var paths = visiblePaths ?? CollectionView.IndexPathsForVisibleItems;
			double first = double.MaxValue;
			for (int i = 0; i < paths.Length; i++)
			{
				int index = (int)paths[i].Item;
				if (index >= 0 && index < _items.Count && Start(Mirror(_items[index].Frame)) < first)
				{
					first = Start(Mirror(_items[index].Frame));
					_anchorIndex = index;
				}
			}
			_anchorOffset = first - (IsHorizontal ? CollectionView.ContentOffset.X : CollectionView.ContentOffset.Y);
		}

		CGPoint AnchorOffset(CGPoint proposed)
		{
			if (_anchorIndex < 0 || _anchorIndex >= _items.Count)
				return proposed;
			double offset = Start(Mirror(_items[_anchorIndex].Frame)) - _anchorOffset;
			return WithMainOffset(proposed, offset);
		}

		CGPoint ScrollTargetOffset(CGPoint proposed)
		{
			if (_scrollTarget < 0 || _scrollTarget >= _items.Count)
				return proposed;
			var frame = Mirror(_items[_scrollTarget].Frame);
			var insets = CollectionView.AdjustedContentInset;
			double leading = IsHorizontal ? insets.Left : insets.Top;
			double trailing = IsHorizontal ? insets.Right : insets.Bottom;
			double viewport = Extent(CollectionView.Bounds.Size);
			double current = IsHorizontal ? proposed.X : proposed.Y;
			double offset = _scrollPosition switch
			{
				ScrollToPosition.Start => Start(frame) - leading,
				ScrollToPosition.Center => (Start(frame) + End(frame) - viewport - leading + trailing) / 2,
				ScrollToPosition.End => End(frame) - viewport + trailing,
				_ => Start(frame) < current + leading ? Start(frame) - leading
					: End(frame) > current + viewport - trailing ? End(frame) - viewport + trailing : current
			};
			return WithMainOffset(proposed, offset);
		}

		CGPoint WithMainOffset(CGPoint proposed, double offset)
		{
			var insets = CollectionView.AdjustedContentInset;
			double minimum = -(IsHorizontal ? insets.Left : insets.Top);
			double maximum = Math.Max(minimum, _contentExtent - Extent(CollectionView.Bounds.Size) +
				(IsHorizontal ? insets.Right : insets.Bottom));
			offset = Math.Max(minimum, Math.Min(offset, maximum));
			return IsHorizontal ? new CGPoint(offset, proposed.Y) : new CGPoint(proposed.X, offset);
		}

		public override CGPoint TargetContentOffsetForProposedContentOffset(CGPoint proposedContentOffset)
		{
			var result = _scrollTarget >= 0 && !_scrollAnimating ? ScrollTargetOffset(proposedContentOffset) : AnchorOffset(proposedContentOffset);
			if (!_updating)
				_anchorIndex = -1;
			return result;
		}
	}
}
