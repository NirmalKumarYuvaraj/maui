using System;
using Microsoft.UI.Xaml.Controls;

namespace Microsoft.Maui.Platform
{
	/// <summary>
	/// A three-state WinUI <see cref="CheckBox"/> whose user activation (pointer, keyboard and UI Automation toggle all
	/// funnel through <see cref="OnToggle"/>) is routed to the cross-platform state machine.
	/// </summary>
	internal partial class MauiTriStateCheckBox : CheckBox
	{
		public MauiTriStateCheckBox()
		{
			IsThreeState = true;
		}

		internal event EventHandler? ToggleRequested;

		protected override void OnToggle()
		{
			if (ToggleRequested is { } handler)
				handler(this, EventArgs.Empty);
			else
				base.OnToggle();
		}
	}
}
