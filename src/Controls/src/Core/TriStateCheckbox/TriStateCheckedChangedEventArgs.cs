#nullable enable
using System;

namespace Microsoft.Maui.Controls
{
	/// <summary>Event args for the <see cref="TriStateCheckbox.CheckedChanged"/> event.</summary>
	public class TriStateCheckedChangedEventArgs : EventArgs
	{
		/// <summary>Creates a new <see cref="TriStateCheckedChangedEventArgs"/>.</summary>
		/// <param name="value">The new state: <see langword="true"/> (checked), <see langword="null"/> (indeterminate), or <see langword="false"/> (unchecked).</param>
		public TriStateCheckedChangedEventArgs(bool? value)
		{
			Value = value;
		}

		/// <summary>The new state: <see langword="true"/> (checked), <see langword="null"/> (indeterminate), or <see langword="false"/> (unchecked).</summary>
		public bool? Value { get; }
	}
}
