using System;
using Android.Content;
using Android.Runtime;
using Google.Android.Material.CheckBox;

namespace Microsoft.Maui.Platform
{
	/// <summary>
	/// A <see cref="MaterialCheckBox"/> whose user activation (touch, keyboard and accessibility click all funnel
	/// through <see cref="Toggle"/>) is routed to the cross-platform state machine instead of flipping a Boolean.
	/// </summary>
	internal class MauiTriStateCheckBox : MaterialCheckBox
	{
		public MauiTriStateCheckBox(Context context) : base(context)
		{
			SoundEffectsEnabled = false;
			SetClipToOutline(true);

			// Legacy Material themes use a single drawable with a cutout checkmark.
			// Separate layers are required for an independently colored check and dash.
			if (ButtonIconDrawable is null)
			{
				SetButtonDrawable(Resource.Drawable.mtrl_checkbox_button);
				SetButtonIconDrawableResource(Resource.Drawable.mtrl_checkbox_button_icon);
				ButtonIconTintList ??= AndroidX.AppCompat.Content.Res.AppCompatResources.GetColorStateList(
					context, Resource.Color.m3_checkbox_button_icon_tint);
			}
		}

		protected MauiTriStateCheckBox(IntPtr javaReference, JniHandleOwnership transfer) : base(javaReference, transfer)
		{
		}

		internal event EventHandler? ToggleRequested;

		public override void Toggle()
		{
			if (ToggleRequested is { } handler)
				handler(this, EventArgs.Empty);
			else
				base.Toggle();
		}
	}
}
