using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace Microsoft.Maui.Controls.Handlers.Items2;

/// <summary>
/// Virtualized, shortest-lane placement. Geometry and measurements belong to the
/// context, so a layout can be detached or reused without retaining its old host.
/// </summary>
internal sealed partial class MauiStaggeredLayout : VirtualizingLayout
{
	const int CheckpointInterval = 64;
	const double InitialEstimate = 48;
	readonly bool _horizontal;
	int _span;
	double _horizontalSpacing;
	double _verticalSpacing;
	int _configurationVersion;

	internal MauiStaggeredLayout(StaggeredItemsLayout specification)
	{
		_horizontal = specification.Orientation == ItemsLayoutOrientation.Horizontal;
		SetIndexBasedLayoutOrientation(_horizontal
			? IndexBasedLayoutOrientation.LeftToRight : IndexBasedLayoutOrientation.TopToBottom);
		Update(specification);
	}

	internal bool IsHorizontal => _horizontal;

	internal void Update(StaggeredItemsLayout specification)
	{
		if (_span == specification.Span &&
			_horizontalSpacing == specification.HorizontalItemSpacing &&
			_verticalSpacing == specification.VerticalItemSpacing)
			return;

		_span = specification.Span;
		_horizontalSpacing = specification.HorizontalItemSpacing;
		_verticalSpacing = specification.VerticalItemSpacing;
		_configurationVersion++;
		InvalidateMeasure();
	}

	double MainSpacing => _horizontal ? _horizontalSpacing : _verticalSpacing;
	double CrossSpacing => _horizontal ? _verticalSpacing : _horizontalSpacing;
	double Main(Size size) => _horizontal ? size.Width : size.Height;
	double Cross(Size size) => _horizontal ? size.Height : size.Width;
	double MainStart(Rect rect) => _horizontal ? rect.X : rect.Y;
	double MainEnd(Rect rect) => _horizontal ? rect.Right : rect.Bottom;
	Size Size(double main, double cross) => _horizontal ? new Size(main, cross) : new Size(cross, main);
	Point Origin(double main) => _horizontal ? new Point(main, 0) : new Point(0, main);
	Rect Bounds(Entry entry, State state) => _horizontal
		? new Rect(entry.Start + state.Origin, entry.Lane * (state.LaneExtent + CrossSpacing), entry.Extent, state.LaneExtent)
		: new Rect(entry.Lane * (state.LaneExtent + CrossSpacing), entry.Start + state.Origin, state.LaneExtent, entry.Extent);

	protected override void InitializeForContextCore(VirtualizingLayoutContext context)
	{
		base.InitializeForContextCore(context);
		context.LayoutState = new State();
	}

	protected override void UninitializeForContextCore(VirtualizingLayoutContext context)
	{
		context.LayoutState = null;
		context.LayoutOrigin = new Point();
		base.UninitializeForContextCore(context);
	}

	protected override Size MeasureOverride(VirtualizingLayoutContext context, Size availableSize)
	{
		var state = (State)context.LayoutState;
		double cross = Cross(availableSize);
		if (double.IsInfinity(cross) || double.IsNaN(cross))
			throw new NotSupportedException("StaggeredItemsLayout requires a finite cross-axis constraint. Constrain the CollectionView width for vertical layouts or height for horizontal layouts.");

		state.Realized.Clear();
		if (cross <= 0)
			return new Size();

		bool hadGeometry = state.Lanes.Length > 0;
		if (state.Version != _configurationVersion || state.CrossExtent != cross)
		{
			state.Version = _configurationVersion;
			state.CrossExtent = cross;
			state.LaneExtent = Math.Max(0, (cross - (_span - 1) * CrossSpacing) / _span);
			state.ResetMeasurements();
		}

		state.Resize(context.ItemCount);
		if (context.ItemCount == 0)
		{
			state.Origin = 0;
			context.LayoutOrigin = new Point();
			return Size(0, cross);
		}

		int anchor = context.RecommendedAnchorIndex;
		bool recommendedAnchor = anchor >= 0 && anchor < state.Entries.Count;
		double anchorStart = recommendedAnchor ? state.Entries[anchor].Start + state.Origin : 0;
		EnsureGeometry(state);
		if (!recommendedAnchor)
		{
			anchor = FindAnchor(state, MainStart(context.RealizationRect) - state.Origin);
			anchorStart = state.Entries[anchor].Start + state.Origin;
		}
		else if (hadGeometry)
			state.Origin = anchorStart - state.Entries[anchor].Start;
		else
			anchorStart = state.Entries[anchor].Start + state.Origin;
		double regionStart = MainStart(context.RealizationRect);
		double regionEnd = MainEnd(context.RealizationRect);
		if (!double.IsFinite(regionStart) || !double.IsFinite(regionEnd))
		{
			regionStart = anchorStart;
			regionEnd = anchorStart + Math.Max(InitialEstimate, Main(availableSize));
			if (!double.IsFinite(regionEnd))
				regionEnd = anchorStart + InitialEstimate;
		}

		var constraint = Size(double.PositiveInfinity, state.LaneExtent);
		// Corrections can move another lane into the cache region. Iterate to a
		// bounded fixed point; another measure handles unusually volatile content.
		bool changed = false;
		for (int pass = 0; pass < 3; pass++)
		{
			state.Candidates.Clear();
			CollectCandidates(state, regionStart - state.Origin, regionEnd - state.Origin);
			// BringIntoView can recommend a distant target before the viewport
			// moves. Realize that one item as well, not the intervening templates.
			if (recommendedAnchor && !state.Candidates.Contains(anchor))
				state.Candidates.Add(anchor);
			state.Candidates.Sort();

			changed = false;
			for (int candidate = 0; candidate < state.Candidates.Count; candidate++)
			{
				int index = state.Candidates[candidate];
				var element = context.GetOrCreateElementAt(index);
				element.Measure(constraint);
				state.Realized[index] = element;
				double extent = Main(element.DesiredSize);
				if (!double.IsFinite(extent) || extent < 0)
					extent = 0;

				var entry = state.Entries[index];
				if (!entry.Measured || Math.Abs(entry.Extent - extent) > 0.1)
				{
					entry.Extent = extent;
					entry.Measured = true;
					state.DirtyFrom = Math.Min(state.DirtyFrom, index);
					changed = true;
				}
			}

			if (!changed)
				break;

			// Keep the estimate stable once sampled: refining it on every scroll
			// would unnecessarily move every unmeasured item in the source.
			if (!state.HasEstimate)
			{
				double sum = 0;
				for (int i = 0; i < state.Candidates.Count; i++)
					sum += state.Entries[state.Candidates[i]].Extent;
				state.Estimate = Math.Max(1, sum / Math.Max(1, state.Candidates.Count));
				state.HasEstimate = true;
				state.DirtyFrom = 0;
			}
			EnsureGeometry(state);
			state.Origin = anchorStart - state.Entries[anchor].Start;
		}

		context.LayoutOrigin = Origin(state.Origin);
		if (changed)
			InvalidateMeasure();
		return Size(state.Extent, cross);
	}

	protected override Size ArrangeOverride(VirtualizingLayoutContext context, Size finalSize)
	{
		var state = (State)context.LayoutState;
		foreach (var pair in state.Realized)
		{
			if (pair.Key < state.Entries.Count)
				pair.Value.Arrange(Bounds(state.Entries[pair.Key], state));
		}
		return finalSize;
	}

	void EnsureGeometry(State state)
	{
		if (state.DirtyFrom >= state.Entries.Count && state.Lanes.Length == _span)
			return;

		int start = Math.Max(0, Math.Min(state.DirtyFrom / CheckpointInterval,
			state.Checkpoints.Count - 1) * CheckpointInterval);
		if (state.Lanes.Length != _span)
		{
			start = 0;
			state.Lanes = new List<int>[_span];
			for (int lane = 0; lane < _span; lane++)
				state.Lanes[lane] = new List<int>();
			state.Checkpoints.Clear();
		}
		else if (start == 0)
		{
			for (int lane = 0; lane < _span; lane++)
				state.Lanes[lane].Clear();
		}

		var ends = state.LaneEnds;
		if (ends.Length != _span)
			ends = state.LaneEnds = new double[_span];
		Array.Clear(ends, 0, ends.Length);
		if (start > 0)
		{
			var checkpoint = state.Checkpoints[start / CheckpointInterval];
			Array.Copy(checkpoint, ends, _span);
			for (int lane = 0; lane < _span; lane++)
			{
				var indexes = state.Lanes[lane];
				int removeAt = indexes.BinarySearch(start);
				if (removeAt < 0)
					removeAt = ~removeAt;
				indexes.RemoveRange(removeAt, indexes.Count - removeAt);
			}
		}

		for (int index = start; index < state.Entries.Count; index++)
		{
			if (index % CheckpointInterval == 0)
			{
				int checkpointIndex = index / CheckpointInterval;
				if (checkpointIndex == state.Checkpoints.Count)
					state.Checkpoints.Add(new double[_span]);
				Array.Copy(ends, state.Checkpoints[checkpointIndex], _span);
			}
			int lane = 0;
			for (int candidate = 1; candidate < _span; candidate++)
			{
				if (ends[candidate] < ends[lane])
					lane = candidate;
			}
			var entry = state.Entries[index];
			entry.Lane = lane;
			entry.Start = ends[lane];
			if (!entry.Measured)
				entry.Extent = state.Estimate;
			ends[lane] = entry.Start + entry.Extent + MainSpacing;
			state.Lanes[lane].Add(index);
		}

		state.Extent = 0;
		for (int lane = 0; lane < _span; lane++)
			state.Extent = Math.Max(state.Extent, ends[lane] - MainSpacing);
		int checkpointCount = (state.Entries.Count + CheckpointInterval - 1) / CheckpointInterval;
		if (state.Checkpoints.Count > checkpointCount)
			state.Checkpoints.RemoveRange(checkpointCount, state.Checkpoints.Count - checkpointCount);
		state.DirtyFrom = state.Entries.Count;
	}

	void CollectCandidates(State state, double start, double end)
	{
		for (int lane = 0; lane < state.Lanes.Length; lane++)
		{
			var indexes = state.Lanes[lane];
			int low = FirstIntersectingPosition(state, indexes, start);
			for (int position = low; position < indexes.Count; position++)
			{
				int index = indexes[position];
				if (state.Entries[index].Start > end)
					break;
				state.Candidates.Add(index);
			}
		}
	}

	int FindAnchor(State state, double start)
	{
		int result = state.Entries.Count - 1;
		for (int lane = 0; lane < state.Lanes.Length; lane++)
		{
			var indexes = state.Lanes[lane];
			int position = FirstIntersectingPosition(state, indexes, start);
			// A viewport can start in a gap. In that case the next item, not
			// the last item in the source, is the useful visible anchor.
			if (position < indexes.Count)
				result = Math.Min(result, indexes[position]);
		}
		return result;
	}

	static int FirstIntersectingPosition(State state, List<int> indexes, double start)
	{
		int low = 0, high = indexes.Count;
		while (low < high)
		{
			int middle = low + (high - low) / 2;
			var entry = state.Entries[indexes[middle]];
			if (entry.Start + entry.Extent < start)
				low = middle + 1;
			else
				high = middle;
		}
		return low;
	}

	protected override void OnItemsChangedCore(VirtualizingLayoutContext context, object source, NotifyCollectionChangedEventArgs args)
	{
		var state = (State)context.LayoutState;
		state.Realized.Clear();
		int oldIndex = args.OldStartingIndex;
		int newIndex = args.NewStartingIndex;
		int oldCount = args.OldItems?.Count ?? 0;
		int newCount = args.NewItems?.Count ?? 0;
		switch (args.Action)
		{
			case NotifyCollectionChangedAction.Add when newIndex >= 0 && newIndex <= state.Entries.Count:
				for (int i = 0; i < newCount; i++)
					state.Entries.Insert(newIndex + i, new Entry());
				state.DirtyFrom = Math.Min(state.DirtyFrom, newIndex);
				break;
			case NotifyCollectionChangedAction.Remove when oldIndex >= 0 && oldIndex + oldCount <= state.Entries.Count:
				state.Entries.RemoveRange(oldIndex, oldCount);
				state.DirtyFrom = Math.Min(state.DirtyFrom, oldIndex);
				break;
			case NotifyCollectionChangedAction.Replace when oldIndex >= 0 && oldIndex + oldCount <= state.Entries.Count:
				state.Entries.RemoveRange(oldIndex, oldCount);
				for (int i = 0; i < newCount; i++)
					state.Entries.Insert(oldIndex + i, new Entry());
				state.DirtyFrom = Math.Min(state.DirtyFrom, oldIndex);
				break;
			case NotifyCollectionChangedAction.Move when oldIndex >= 0 && newIndex >= 0 &&
				oldIndex + oldCount <= state.Entries.Count && newIndex <= state.Entries.Count - oldCount:
				var moved = state.Entries.GetRange(oldIndex, oldCount);
				state.Entries.RemoveRange(oldIndex, oldCount);
				state.Entries.InsertRange(newIndex, moved);
				state.DirtyFrom = Math.Min(state.DirtyFrom, Math.Min(oldIndex, newIndex));
				break;
			default:
				state.Entries.Clear();
				state.ResetMeasurements();
				state.Origin = 0;
				break;
		}
		// Removing a suffix still changes the extent even when there is no entry
		// after the affected range.
		state.DirtyFrom = Math.Min(state.DirtyFrom, Math.Max(0, state.Entries.Count - 1));
		InvalidateMeasure();
	}

	sealed class Entry
	{
		internal double Start;
		internal double Extent;
		internal int Lane;
		internal bool Measured;
	}

	sealed class State
	{
		internal readonly List<Entry> Entries = new();
		internal readonly List<double[]> Checkpoints = new();
		internal readonly List<int> Candidates = new();
		internal readonly Dictionary<int, UIElement> Realized = new();
		internal List<int>[] Lanes = Array.Empty<List<int>>();
		internal double[] LaneEnds = Array.Empty<double>();
		internal int DirtyFrom;
		internal int Version = -1;
		internal double CrossExtent = -1;
		internal double LaneExtent;
		internal double Extent;
		internal double Origin;
		internal double Estimate = InitialEstimate;
		internal bool HasEstimate;

		internal void ResetMeasurements()
		{
			for (int i = 0; i < Entries.Count; i++)
				Entries[i].Measured = false;
			DirtyFrom = 0;
			Estimate = InitialEstimate;
			HasEstimate = false;
			Lanes = Array.Empty<List<int>>();
			Checkpoints.Clear();
		}

		internal void Resize(int count)
		{
			if (Entries.Count == count)
				return;
			DirtyFrom = Math.Min(DirtyFrom, Math.Min(count, Entries.Count));
			if (Entries.Count > count)
				Entries.RemoveRange(count, Entries.Count - count);
			while (Entries.Count < count)
				Entries.Add(new Entry());
		}
	}
}
