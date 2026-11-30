using Microsoft.Maui.Graphics;

namespace Microsoft.Maui
{
	/// <summary>
	/// Represents a View which allows the user to cycle through checked, indeterminate, and unchecked states.
	/// </summary>
	public interface ITriStateCheckbox : IView
	{
		/// <summary>
		/// Gets or sets the state of the checkbox: <see langword="true"/> (checked),
		/// <see langword="null"/> (indeterminate), or <see langword="false"/> (unchecked).
		/// </summary>
		bool? IsChecked { get; set; }

		/// <summary>
		/// Gets or sets whether activation and <see cref="Toggle"/> include the indeterminate state.
		/// This does not restrict direct assignments to <see cref="IsChecked"/>.
		/// </summary>
		bool TriState { get; set; }

		/// <summary>
		/// Gets the checkbox foreground paint.
		/// </summary>
		Paint? Foreground { get; }

		/// <summary>
		/// Gets the color of the checkmark and indeterminate dash.
		/// A null value uses the platform default.
		/// </summary>
		Color? CheckColor { get; }

		/// <summary>
		/// Advances the state through the cycle <see langword="true"/> → <see langword="null"/> → <see langword="false"/> → <see langword="true"/>
		/// when <see cref="TriState"/> is enabled; otherwise toggles between checked and unchecked.
		/// An indeterminate state advances to unchecked in either mode.
		/// Called by the handler when the user activates the platform control.
		/// </summary>
		void Toggle();
	}
}
