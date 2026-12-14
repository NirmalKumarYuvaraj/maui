#nullable disable
using System;
using Android.Views.Accessibility;
using AndroidX.Core.View;
using AndroidX.Core.View.Accessibility;
using AndroidX.RecyclerView.Widget;
using AView = Android.Views.View;
using CollectionInfo = AndroidX.Core.View.Accessibility.AccessibilityNodeInfoCompat.CollectionInfoCompat;
using CollectionItemInfo = AndroidX.Core.View.Accessibility.AccessibilityNodeInfoCompat.CollectionItemInfoCompat;

namespace Microsoft.Maui.Controls.Handlers.Items
{
    // Translates cached metadata from CollectionViewAccessibilityMetadata into TalkBack-visible
    // CollectionInfo / CollectionItemInfo / AccessibilityEvent values.
    internal sealed class CollectionViewAccessibilityDelegate : RecyclerViewAccessibilityDelegate
    {
        readonly RecyclerView _recyclerView;
        readonly CollectionViewAccessibilityMetadata _accessibilityMetadata;
        readonly ItemAccessibilityDelegate _itemDelegate;

        internal CollectionViewAccessibilityDelegate(RecyclerView recyclerView, CollectionViewAccessibilityMetadata metadata)
            : base(recyclerView)
        {
            _recyclerView = recyclerView;
            _accessibilityMetadata = metadata;
            _itemDelegate = new ItemAccessibilityDelegate(this);
        }

        public override AccessibilityDelegateCompat GetItemDelegate()
        {
            return _itemDelegate;
        }

        public override void OnInitializeAccessibilityNodeInfo(AView host, AccessibilityNodeInfoCompat info)
        {
            base.OnInitializeAccessibilityNodeInfo(host, info);

            if (info is not null && _recyclerView.GetLayoutManager() is StaggeredGridLayoutManager staggered)
            {
                int count = Math.Max(0, (_recyclerView.GetAdapter()?.ItemCount ?? 0) - _accessibilityMetadata.SupplementaryItemCount);
                bool horizontal = staggered.Orientation == StaggeredGridLayoutManager.Horizontal;
                info.SetCollectionInfo(CollectionInfo.Obtain(
                    horizontal ? staggered.SpanCount : count,
                    horizontal ? count : staggered.SpanCount,
                    false, info.CollectionInfo?.SelectionMode ?? 0));
                return;
            }

            if (info is null || !_accessibilityMetadata.HasSupplementaryItems)
            {
                return;
            }

            var oldInfo = info.CollectionInfo;
            if (oldInfo is null)
            {
                return;
            }

            var excludedCount = _accessibilityMetadata.SupplementaryItemCount;
            var isHorizontal = IsHorizontal(_recyclerView);

            int rowCount = isHorizontal
                ? oldInfo.RowCount
                : Math.Max(0, oldInfo.RowCount - excludedCount);

            int columnCount = isHorizontal
                ? Math.Max(0, oldInfo.ColumnCount - excludedCount)
                : oldInfo.ColumnCount;

            info.SetCollectionInfo(CollectionInfo.Obtain(
                rowCount,
                columnCount,
                oldInfo.IsHierarchical,
                oldInfo.SelectionMode));
        }

        public override void OnInitializeAccessibilityEvent(AView host, AccessibilityEvent e)
        {
            base.OnInitializeAccessibilityEvent(host, e);

            if (e is null || !_accessibilityMetadata.HasSupplementaryItems)
            {
                return;
            }

            e.ItemCount = Math.Max(0, e.ItemCount - _accessibilityMetadata.SupplementaryItemCount);
        }

        static bool IsHorizontal(RecyclerView recyclerView)
        {
            return recyclerView.GetLayoutManager() switch
            {
                LinearLayoutManager linear => linear.Orientation == LinearLayoutManager.Horizontal,
                StaggeredGridLayoutManager staggered => staggered.Orientation == StaggeredGridLayoutManager.Horizontal,
                _ => false
            };
        }

        sealed class ItemAccessibilityDelegate : ItemDelegate
        {
            readonly CollectionViewAccessibilityDelegate _parent;

            internal ItemAccessibilityDelegate(CollectionViewAccessibilityDelegate parent) : base(parent)
            {
                _parent = parent;
            }

            public override void OnInitializeAccessibilityNodeInfo(AView host, AccessibilityNodeInfoCompat info)
            {
                base.OnInitializeAccessibilityNodeInfo(host, info);

                var metadata = _parent._accessibilityMetadata;
                if (host is null || info is null)
                {
                    return;
                }

                var recyclerView = _parent._recyclerView;
                var position = recyclerView.GetChildAdapterPosition(host);
                if (position == RecyclerView.NoPosition)
                {
                    return;
                }

                if (metadata.IsSupplementary(position))
                {
                    info.SetCollectionItemInfo(null);
                    return;
                }

                var offset = metadata.GetNonDataItemsBefore(position);
                var oldItemInfo = info.CollectionItemInfo;

                if (recyclerView.GetLayoutManager() is StaggeredGridLayoutManager
                    && host.LayoutParameters is StaggeredGridLayoutManager.LayoutParams parameters)
                {
                    bool horizontal = IsHorizontal(recyclerView);
                    int dataIndex = position - offset;
                    info.SetCollectionItemInfo(CollectionItemInfo.Obtain(
                        horizontal ? parameters.SpanIndex : dataIndex, 1,
                        horizontal ? dataIndex : parameters.SpanIndex, 1,
                        false, oldItemInfo?.IsSelected ?? host.Selected));
                    return;
                }

                if (offset == 0 || oldItemInfo is null)
                {
                    return;
                }

                var isHorizontal = IsHorizontal(recyclerView);

                int rowIndex = isHorizontal
                    ? oldItemInfo.RowIndex
                    : Math.Max(0, oldItemInfo.RowIndex - offset);

                int columnIndex = isHorizontal
                    ? Math.Max(0, oldItemInfo.ColumnIndex - offset)
                    : oldItemInfo.ColumnIndex;

                info.SetCollectionItemInfo(CollectionItemInfo.Obtain(
                    rowIndex,
                    oldItemInfo.RowSpan,
                    columnIndex,
                    oldItemInfo.ColumnSpan,
                    false,
                    oldItemInfo.IsSelected));
            }
        }
    }
}
