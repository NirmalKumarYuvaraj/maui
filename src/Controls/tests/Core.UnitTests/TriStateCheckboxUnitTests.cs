#nullable enable
using System.Collections.Generic;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Xunit;
using static Microsoft.Maui.Controls.Core.UnitTests.VisualStateTestHelpers;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class TriStateCheckboxUnitTests : BaseTestFixture
	{
		class CheckColorTestHandler : TriStateCheckboxHandler
		{
			public CheckColorTestHandler(IPropertyMapper mapper) : base(mapper)
			{
			}

			protected override object CreatePlatformView() => new object();
		}

		class StateHolder
		{
			public bool? State { get; set; }
		}

		[Fact]
		public void DefaultIsUnchecked()
		{
			Assert.False(new TriStateCheckbox().IsChecked);
		}

		[Fact]
		public void ToggleCyclesCheckedIndeterminateUnchecked()
		{
			var checkbox = new TriStateCheckbox { IsChecked = true };

			checkbox.Toggle();
			Assert.Null(checkbox.IsChecked);

			checkbox.Toggle();
			Assert.False(checkbox.IsChecked);

			checkbox.Toggle();
			Assert.True(checkbox.IsChecked);
		}

		[Fact]
		public void HandlerToggleCyclesLikeUserActivation()
		{
			ITriStateCheckbox checkbox = new TriStateCheckbox();

			checkbox.Toggle();
			Assert.True(checkbox.IsChecked);

			checkbox.Toggle();
			Assert.Null(checkbox.IsChecked);

			checkbox.Toggle();
			Assert.False(checkbox.IsChecked);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void TwoStateToggleSkipsIndeterminateAndPreservesBinding(bool fromHandler)
		{
			var source = new StateHolder { State = true };
			var checkbox = new TriStateCheckbox { TriState = false, BindingContext = source };
			checkbox.SetBinding(TriStateCheckbox.IsCheckedProperty, nameof(StateHolder.State));
			var values = new List<bool?>();
			checkbox.CheckedChanged += (_, e) => values.Add(e.Value);

			for (int i = 0; i < 4; i++)
			{
				if (fromHandler)
					((ITriStateCheckbox)checkbox).Toggle();
				else
					checkbox.Toggle();

				Assert.Equal(i % 2 != 0, checkbox.IsChecked);
				Assert.Equal(checkbox.IsChecked, source.State);
			}

			Assert.Equal(new bool?[] { false, true, false, true }, values);
			Assert.True(checkbox.GetIsBound(TriStateCheckbox.IsCheckedProperty));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void TwoStateModeAllowsIndeterminateAssignmentAndAdvancesToUnchecked(bool fromHandler)
		{
			var checkbox = new TriStateCheckbox { TriState = false, IsChecked = true };
			var values = new List<bool?>();
			checkbox.CheckedChanged += (_, e) => values.Add(e.Value);

			checkbox.IsChecked = null;
			Assert.Null(checkbox.IsChecked);

			if (fromHandler)
				((ITriStateCheckbox)checkbox).Toggle();
			else
				checkbox.Toggle();

			Assert.False(checkbox.IsChecked);
			Assert.Equal(new bool?[] { null, false }, values);
		}

		[Fact]
		public void ChangingModePreservesStateAndAffectsNextToggle()
		{
			int executions = 0;
			ITriStateCheckbox checkbox = new TriStateCheckbox
			{
				IsChecked = null,
				Command = new Command(() => executions++),
			};
			int changes = 0;
			((TriStateCheckbox)checkbox).CheckedChanged += (_, _) => changes++;

			Assert.True(checkbox.TriState);
			checkbox.TriState = false;
			Assert.Null(checkbox.IsChecked);
			Assert.Equal(0, changes);
			Assert.Equal(0, executions);

			checkbox.Toggle();
			checkbox.Toggle();
			Assert.True(checkbox.IsChecked);

			checkbox.TriState = true;
			Assert.True(checkbox.IsChecked);
			Assert.Equal(2, changes);
			Assert.Equal(2, executions);

			checkbox.Toggle();
			Assert.Null(checkbox.IsChecked);
			Assert.Equal(3, changes);
			Assert.Equal(3, executions);
		}

		[Fact]
		public void CheckedChangedReportsEveryStateAndSkipsUnchangedValues()
		{
			var checkbox = new TriStateCheckbox();
			var values = new List<bool?>();
			checkbox.CheckedChanged += (_, e) => values.Add(e.Value);

			checkbox.IsChecked = false;
			checkbox.IsChecked = null;
			checkbox.IsChecked = null;
			checkbox.IsChecked = true;
			checkbox.IsChecked = false;

			Assert.Equal(new bool?[] { null, true, false }, values);
		}

		[Fact]
		public void CommandRunsAfterCheckedChangedOnEachChange()
		{
			var order = new List<string>();
			var checkbox = new TriStateCheckbox
			{
				Command = new Command<object>(p => order.Add($"command:{p}"), _ => true),
				CommandParameter = "p",
			};
			checkbox.CheckedChanged += (_, e) => order.Add($"event:{e.Value?.ToString() ?? "null"}");

			checkbox.IsChecked = null;

			Assert.Equal(new[] { "event:null", "command:p" }, order);
		}

		[Fact]
		public void CommandCanExecuteFalseDisablesAndSkipsExecution()
		{
			bool invoked = false;
			var checkbox = new TriStateCheckbox
			{
				Command = new Command(() => invoked = true, () => false),
			};

			checkbox.Toggle();

			Assert.False(invoked);
			Assert.False(checkbox.IsEnabled);
		}

		[Fact]
		public void HandlerToggleUpdatesTwoWayBindingSource()
		{
			var source = new StateHolder { State = true };
			var checkbox = new TriStateCheckbox { BindingContext = source };
			checkbox.SetBinding(TriStateCheckbox.IsCheckedProperty, nameof(StateHolder.State));

			((ITriStateCheckbox)checkbox).Toggle();
			Assert.Null(source.State);

			((ITriStateCheckbox)checkbox).Toggle();
			Assert.False(source.State);
			Assert.True(checkbox.GetIsBound(TriStateCheckbox.IsCheckedProperty));
		}

		[Fact]
		public void BoundCheckColorUpdatesHandlerIndependentlyOfBoxColor()
		{
			var mappedColors = new List<Color?>();
			var mapper = new PropertyMapper<ITriStateCheckbox, ITriStateCheckboxHandler>(TriStateCheckboxHandler.Mapper);
			mapper.AppendToMapping(nameof(ITriStateCheckbox.CheckColor), (_, view) => mappedColors.Add(view.CheckColor));
			var source = new TriStateCheckbox { CheckColor = Colors.Red };
			var checkbox = new TriStateCheckbox { Color = Colors.Green, IsChecked = null };
			checkbox.SetBinding(TriStateCheckbox.CheckColorProperty, new Binding(nameof(TriStateCheckbox.CheckColor), source: source));
			var handler = new CheckColorTestHandler(mapper);
			checkbox.Handler = handler;
			mappedColors.Clear();

			source.CheckColor = Colors.Blue;
			checkbox.Color = Colors.Purple;
			source.CheckColor = null;

			Assert.Equal(new Color?[] { Colors.Blue, null }, mappedColors);
			Assert.Equal(Colors.Purple, Assert.IsType<SolidPaint>(((ITriStateCheckbox)checkbox).Foreground).Color);
			Assert.Null(checkbox.IsChecked);
			Assert.True(checkbox.GetIsBound(TriStateCheckbox.CheckColorProperty));
			((IElementHandler)handler).DisconnectHandler();
		}

		[Fact]
		public void ClearingCheckColorUpdatesHandlerWithoutChangingStateOrExecutingCommand()
		{
			var mappedColors = new List<Color?>();
			var mapper = new PropertyMapper<ITriStateCheckbox, ITriStateCheckboxHandler>(TriStateCheckboxHandler.Mapper);
			mapper.AppendToMapping(nameof(ITriStateCheckbox.CheckColor), (_, view) => mappedColors.Add(view.CheckColor));
			int executions = 0;
			var checkbox = new TriStateCheckbox
			{
				IsChecked = true,
				Color = Colors.Green,
				CheckColor = Colors.Red,
				Command = new Command(() => executions++),
			};
			int changes = 0;
			checkbox.CheckedChanged += (_, _) => changes++;
			var handler = new CheckColorTestHandler(mapper);
			checkbox.Handler = handler;
			Assert.Contains(Colors.Red, mappedColors);
			mappedColors.Clear();

			checkbox.ClearValue(TriStateCheckbox.CheckColorProperty);

			Assert.Equal(new Color?[] { null }, mappedColors);
			Assert.Null(((ITriStateCheckbox)checkbox).CheckColor);
			Assert.Equal(Colors.Green, checkbox.Color);
			Assert.True(checkbox.IsChecked);
			Assert.Equal(0, executions);
			Assert.Equal(0, changes);
			((IElementHandler)handler).DisconnectHandler();
		}

		[Fact]
		public void VisualStatesTrackAllThreeStates()
		{
			var groups = CreateTestStateGroups();
			var group = groups[0];
			group.States.Add(new VisualState { Name = TriStateCheckbox.IsCheckedVisualState });
			group.States.Add(new VisualState { Name = TriStateCheckbox.IsIndeterminateVisualState });

			var checkbox = new TriStateCheckbox();
			VisualStateManager.SetVisualStateGroups(checkbox, groups);

			checkbox.IsChecked = true;
			Assert.Equal(TriStateCheckbox.IsCheckedVisualState, group.CurrentState.Name);

			checkbox.IsChecked = null;
			Assert.Equal(TriStateCheckbox.IsIndeterminateVisualState, group.CurrentState.Name);

			checkbox.IsChecked = false;
			Assert.Equal(NormalStateName, group.CurrentState.Name);
		}
	}
}
