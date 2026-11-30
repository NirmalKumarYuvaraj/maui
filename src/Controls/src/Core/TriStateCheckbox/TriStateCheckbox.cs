#nullable enable
using System;
using System.Diagnostics;
using System.Windows.Input;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// Represents a checkbox that cycles through checked, indeterminate, and unchecked states.
	/// </summary>
	/// <remarks>
	/// <see cref="IsChecked"/> is <see langword="true"/> when checked, <see langword="null"/> when indeterminate,
	/// and <see langword="false"/> when unchecked. User activation and <see cref="Toggle"/> both advance the state
	/// through the cycle <see langword="true"/> → <see langword="null"/> → <see langword="false"/> → <see langword="true"/>
	/// when <see cref="TriState"/> is enabled.
	/// </remarks>
	[DebuggerDisplay("{GetDebuggerDisplay(), nq}")]
	public partial class TriStateCheckbox : View, IColorElement, ITriStateCheckbox, ICommandElement
	{
		/// <summary>
		/// The visual state name for the checked state.
		/// </summary>
		public const string IsCheckedVisualState = "IsChecked";

		/// <summary>
		/// The visual state name for the indeterminate state.
		/// </summary>
		public const string IsIndeterminateVisualState = "IsIndeterminate";

		/// <summary>Bindable property for <see cref="IsChecked"/>.</summary>
		public static readonly BindableProperty IsCheckedProperty =
			BindableProperty.Create(nameof(IsChecked), typeof(bool?), typeof(TriStateCheckbox), BooleanBoxes.FalseBox,
				propertyChanged: OnIsCheckedChanged, defaultBindingMode: BindingMode.TwoWay);

		/// <summary>Bindable property for <see cref="TriState"/>.</summary>
		public static readonly BindableProperty TriStateProperty =
			BindableProperty.Create(nameof(TriState), typeof(bool), typeof(TriStateCheckbox), BooleanBoxes.TrueBox);

		/// <summary>Bindable property for <see cref="Command"/>.</summary>
		public static readonly BindableProperty CommandProperty = BindableProperty.Create(nameof(Command), typeof(ICommand), typeof(TriStateCheckbox), null, propertyChanging: CommandElement.OnCommandChanging, propertyChanged: CommandElement.OnCommandChanged);

		/// <summary>Bindable property for <see cref="CommandParameter"/>.</summary>
		public static readonly BindableProperty CommandParameterProperty = BindableProperty.Create(nameof(CommandParameter), typeof(object), typeof(TriStateCheckbox), null, propertyChanged: CommandElement.OnCommandParameterChanged);

		/// <summary>Bindable property for <see cref="Color"/>.</summary>
		public static readonly BindableProperty ColorProperty = ColorElement.ColorProperty;

		/// <summary>Bindable property for <see cref="CheckColor"/>.</summary>
		public static readonly BindableProperty CheckColorProperty =
			BindableProperty.Create(nameof(CheckColor), typeof(Color), typeof(TriStateCheckbox), null);

		/// <summary>
		/// Initializes a new instance of the <see cref="TriStateCheckbox"/> class.
		/// </summary>
		public TriStateCheckbox()
		{
		}

		/// <summary>
		/// Gets or sets the state of the checkbox: <see langword="true"/> (checked), <see langword="null"/> (indeterminate),
		/// or <see langword="false"/> (unchecked). The default is <see langword="false"/>. This is a bindable property.
		/// </summary>
		public bool? IsChecked
		{
			get => (bool?)GetValue(IsCheckedProperty);
			set => SetValue(IsCheckedProperty, Box(value));
		}

		/// <summary>
		/// Gets or sets whether user activation and <see cref="Toggle"/> include the indeterminate state.
		/// The default is <see langword="true"/>. This is a bindable property.
		/// </summary>
		/// <remarks>
		/// When disabled, checked advances to unchecked, and unchecked advances to checked.
		/// An indeterminate state advances to unchecked in either mode. Changing this property does not
		/// change <see cref="IsChecked"/> or prevent direct assignment of <see langword="null"/>.
		/// </remarks>
		public bool TriState
		{
			get => (bool)GetValue(TriStateProperty);
			set => SetValue(TriStateProperty, BooleanBoxes.Box(value));
		}

		/// <summary>
		/// Gets or sets the color of the checkbox. The default is platform-specific. This is a bindable property.
		/// </summary>
		public Color? Color
		{
			get => (Color?)GetValue(ColorProperty);
			set => SetValue(ColorProperty, value);
		}

		/// <summary>
		/// Gets or sets the color of the checkmark and indeterminate dash, independently of <see cref="Color"/>.
		/// The default is <see langword="null"/>, which uses the platform default. This is a bindable property.
		/// </summary>
		public Color? CheckColor
		{
			get => (Color?)GetValue(CheckColorProperty);
			set => SetValue(CheckColorProperty, value);
		}

		/// <summary>
		/// Gets or sets the command that is executed whenever <see cref="IsChecked"/> changes. This is a bindable property.
		/// </summary>
		public ICommand? Command
		{
			get => (ICommand?)GetValue(CommandProperty);
			set => SetValue(CommandProperty, value);
		}

		/// <summary>
		/// Gets or sets the parameter to pass to <see cref="Command"/> when it is executed. This is a bindable property.
		/// </summary>
		public object? CommandParameter
		{
			get => GetValue(CommandParameterProperty);
			set => SetValue(CommandParameterProperty, value);
		}

		/// <summary>
		/// Occurs when the <see cref="IsChecked"/> property changes.
		/// </summary>
		public event EventHandler<TriStateCheckedChangedEventArgs>? CheckedChanged;

		/// <summary>
		/// Advances <see cref="IsChecked"/> to the next state in the cycle
		/// <see langword="true"/> → <see langword="null"/> → <see langword="false"/> → <see langword="true"/>
		/// when <see cref="TriState"/> is enabled; otherwise toggles between checked and unchecked.
		/// An indeterminate state advances to unchecked in either mode.
		/// </summary>
		public void Toggle() => IsChecked = GetNextState(IsChecked);

		/// <summary>
		/// Gets the platform foreground paint derived from <see cref="Color"/>.
		/// </summary>
		public Paint? Foreground => Color?.AsPaint();

		internal bool? GetNextState(bool? state) => state switch
		{
			true => TriState ? null : false,
			null => false,
			false => true,
		};

		static object? Box(bool? value) => value is bool b ? BooleanBoxes.Box(b) : null;

		static void OnIsCheckedChanged(BindableObject bindable, object? oldValue, object? newValue)
		{
			var checkbox = (TriStateCheckbox)bindable;
			var state = (bool?)newValue;

			checkbox.CheckedChanged?.Invoke(checkbox, new TriStateCheckedChangedEventArgs(state));

			if (checkbox.Command is { } command && command.CanExecute(checkbox.CommandParameter))
				command.Execute(checkbox.CommandParameter);

			checkbox.ChangeVisualState();
		}

		protected internal override void ChangeVisualState()
		{
			if (IsEnabled && IsChecked == true)
				GoToCommonStateOrNormal(IsCheckedVisualState);
			else if (IsEnabled && IsChecked is null)
				GoToCommonStateOrNormal(IsIndeterminateVisualState);
			else
				base.ChangeVisualState();
		}

		void GoToCommonStateOrNormal(string stateName)
		{
			bool isStateAvailable = false;
			var visualStates = VisualStateManager.GetVisualStateGroups(this);
			foreach (var group in visualStates)
			{
				if (group.Name is not "CommonStates")
					continue;

				foreach (var state in group.States)
				{
					if (state.Name == stateName)
					{
						isStateAvailable = true;
						break;
					}
				}

				break;
			}

			VisualStateManager.GoToState(this, isStateAvailable ? stateName : VisualStateManager.CommonStates.Normal);
		}

		protected override bool IsEnabledCore =>
			base.IsEnabledCore && CommandElement.GetCanExecute(this, CommandProperty);

		bool? ITriStateCheckbox.IsChecked
		{
			get => IsChecked;
			set => SetValue(IsCheckedProperty, Box(value), SetterSpecificity.FromHandler);
		}

		// User activation from the handler: use handler specificity so bindings are preserved.
		void ITriStateCheckbox.Toggle() =>
			SetValue(IsCheckedProperty, Box(GetNextState(IsChecked)), SetterSpecificity.FromHandler);

		void ICommandElement.CanExecuteChanged(object? sender, EventArgs e) =>
			RefreshIsEnabledProperty();

		ICommand? ICommandElement.Command => Command;

		object? ICommandElement.CommandParameter => CommandParameter;

		WeakCommandSubscription? ICommandElement.CleanupTracker { get; set; }

		Color IColorElement.Color => Color!;

		private protected override string GetDebuggerDisplay()
		{
			var state = IsChecked switch { true => "True", false => "False", null => "Indeterminate" };
			return $"{base.GetDebuggerDisplay()}, IsChecked = {state}";
		}
	}
}
