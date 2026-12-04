#nullable enable
using System;
using System.Collections.Generic;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Layouts;

namespace Microsoft.Maui.Controls
{
	internal sealed class SharedSizeScope
	{
		readonly Element _owner;
		readonly List<Grid> _grids = new();
		readonly Dictionary<DefinitionKey, DefinitionReport> _reports = new();
		readonly Dictionary<string, SharedSizeValue> _sharedSizes = new(StringComparer.Ordinal);
		readonly Dictionary<string, GridLength> _groupLengths = new(StringComparer.Ordinal);
		readonly List<Dictionary<string, SharedSizeValue>> _sizeHistory = new();
		bool _commitScheduled;
		bool _cycleDetected;
		int _changingCommitCount;

		public SharedSizeScope(Element owner)
		{
			_owner = owner;
		}

		public void Register(Grid grid)
		{
			if (!_grids.Contains(grid))
				_grids.Add(grid);

			RefreshGrid(grid);
		}

		public void Unregister(Grid grid)
		{
			ResetConvergenceTracking();
			_grids.Remove(grid);
			RemoveReports(grid);
			RebuildGroupLengths();
			ScheduleCommit();
		}

		public void RefreshGrid(Grid grid)
		{
			ResetConvergenceTracking();
			PruneReports(grid);
			RebuildGroupLengths();
			ScheduleCommit();
		}

		public void ResetConvergenceTracking()
		{
			_sizeHistory.Clear();
			_changingCommitCount = 0;
			if (!_cycleDetected)
				return;

			_cycleDetected = false;
			ScheduleCommit();
		}

		public bool TryGetSharedSize(string group, out GridLength gridLength, out double size)
		{
			if (_sharedSizes.TryGetValue(group, out var sharedSize))
			{
				gridLength = sharedSize.GridLength;
				size = sharedSize.Size;
				return true;
			}

			gridLength = GridLength.Auto;
			size = 0;
			return false;
		}

		public void Report(Grid grid, bool isColumn, int index, string group, double size)
		{
			var key = new DefinitionKey(grid, isColumn, index, grid.GetSharedDefinitionAt(isColumn, index));
			if (_reports.TryGetValue(key, out var previous)
				&& StringComparer.Ordinal.Equals(previous.Group, group)
				&& AreClose(previous.Size, size))
			{
				return;
			}

			_reports[key] = new DefinitionReport(group, size);
			ScheduleCommit();
		}

		public void InvalidateGrid(Grid grid)
		{
			if (grid.IsVisible)
				((IView)grid).InvalidateMeasure();
		}

		void RemoveReports(Grid grid)
		{
			List<DefinitionKey>? stale = null;
			foreach (var pair in _reports)
			{
				if (pair.Key.Grid == grid)
				{
					stale ??= new List<DefinitionKey>();
					stale.Add(pair.Key);
				}
			}

			if (stale is null)
				return;

			for (int i = 0; i < stale.Count; i++)
				_reports.Remove(stale[i]);
		}

		void PruneReports(Grid grid)
		{
			List<DefinitionKey>? stale = null;
			foreach (var pair in _reports)
			{
				if (pair.Key.Grid == grid
					&& (!grid.IsVisible
						|| !grid.TryGetSharedDefinition(pair.Key.IsColumn, pair.Key.Index, out var group, out _)
						|| !StringComparer.Ordinal.Equals(pair.Value.Group, group)
						|| !ReferenceEquals(pair.Key.Definition, grid.GetSharedDefinitionAt(pair.Key.IsColumn, pair.Key.Index))))
				{
					stale ??= new List<DefinitionKey>();
					stale.Add(pair.Key);
				}
			}

			if (stale is null)
				return;

			for (int i = 0; i < stale.Count; i++)
				_reports.Remove(stale[i]);
		}

		void RebuildGroupLengths()
		{
			_groupLengths.Clear();
			for (int gridIndex = 0; gridIndex < _grids.Count; gridIndex++)
			{
				var grid = _grids[gridIndex];
				if (!grid.IsVisible)
					continue;

				AddGroupLengths(grid, isColumn: true);
				AddGroupLengths(grid, isColumn: false);
			}
		}

		void AddGroupLengths(Grid grid, bool isColumn)
		{
			int count = grid.GetSharedDefinitionCount(isColumn);
			for (int index = 0; index < count; index++)
			{
				if (!grid.TryGetSharedDefinition(isColumn, index, out var group, out var gridLength)
					|| string.IsNullOrEmpty(group))
				{
					continue;
				}

				if (!_groupLengths.TryGetValue(group, out var existing))
				{
					_groupLengths.Add(group, gridLength.IsAbsolute ? gridLength : GridLength.Auto);
				}
				else if (gridLength.IsAbsolute && (!existing.IsAbsolute || gridLength.Value > existing.Value))
				{
					_groupLengths[group] = gridLength;
				}
			}
		}

		void ScheduleCommit()
		{
			if (_commitScheduled || _cycleDetected)
				return;

			_commitScheduled = true;
			if (!_owner.Dispatcher.Dispatch(Commit))
			{
				_commitScheduled = false;
				MauiLogger<SharedSizeScope>.Log(LogLevel.Error,
					"Grid shared-size updates could not be dispatched. They will remain pending until another scope change can be scheduled.");
			}
		}

		void Commit()
		{
			_commitScheduled = false;

			var nextSizes = new Dictionary<string, SharedSizeValue>(_groupLengths.Count, StringComparer.Ordinal);
			foreach (var group in _groupLengths)
			{
				double size = group.Value.IsAbsolute ? group.Value.Value : 0;
				if (!group.Value.IsAbsolute)
				{
					foreach (var report in _reports.Values)
					{
						if (StringComparer.Ordinal.Equals(report.Group, group.Key))
							size = Math.Max(size, report.Size);
					}
				}

				nextSizes.Add(group.Key, new SharedSizeValue(group.Value, size));
			}

			List<string>? changedGroups = null;
			foreach (var pair in _sharedSizes)
			{
				if (!nextSizes.TryGetValue(pair.Key, out var next)
					|| !AreClose(pair.Value.Size, next.Size)
					|| pair.Value.GridLength != next.GridLength)
				{
					changedGroups ??= new List<string>();
					changedGroups.Add(pair.Key);
				}
			}

			foreach (var pair in nextSizes)
			{
				if (!_sharedSizes.TryGetValue(pair.Key, out var current)
					|| !AreClose(current.Size, pair.Value.Size)
					|| current.GridLength != pair.Value.GridLength)
				{
					changedGroups ??= new List<string>();
					if (changedGroups is not null && !changedGroups.Contains(pair.Key))
						changedGroups.Add(pair.Key);
				}
			}

			if (changedGroups is null)
				return;

			if (HasRepeatedSizeState(nextSizes) || ++_changingCommitCount > 32)
			{
				_cycleDetected = true;
				MauiLogger<SharedSizeScope>.Log(LogLevel.Warning,
					"Grid shared-size groups did not converge. The current sizes are retained until an external layout input changes.");
				return;
			}

			_sharedSizes.Clear();
			foreach (var pair in nextSizes)
				_sharedSizes.Add(pair.Key, pair.Value);
			RememberSizeState(nextSizes);

			for (int gridIndex = 0; gridIndex < _grids.Count; gridIndex++)
			{
				var grid = _grids[gridIndex];
				if (!grid.IsVisible || !grid.ContainsAnySharedGroup(changedGroups))
					continue;

				((IView)grid).InvalidateMeasure();
			}

			bool HasRepeatedSizeState(Dictionary<string, SharedSizeValue> candidate)
			{
				for (int stateIndex = 0; stateIndex < _sizeHistory.Count; stateIndex++)
				{
					var previous = _sizeHistory[stateIndex];
					if (previous.Count != candidate.Count)
						continue;

					bool same = true;
					foreach (var pair in candidate)
					{
						if (!previous.TryGetValue(pair.Key, out var value)
							|| value.GridLength != pair.Value.GridLength
							|| !AreClose(value.Size, pair.Value.Size))
						{
							same = false;
							break;
						}
					}

					if (same)
						return true;
				}

				return false;
			}

			void RememberSizeState(Dictionary<string, SharedSizeValue> sizes)
			{
				if (_sizeHistory.Count == 8)
					_sizeHistory.RemoveAt(0);

				_sizeHistory.Add(new Dictionary<string, SharedSizeValue>(sizes, StringComparer.Ordinal));
			}
		}

		static bool AreClose(double left, double right) => Math.Abs(left - right) < 0.01;

		readonly record struct DefinitionKey(Grid Grid, bool IsColumn, int Index, object Definition);
		readonly record struct DefinitionReport(string Group, double Size);
		readonly record struct SharedSizeValue(GridLength GridLength, double Size);
	}
}
