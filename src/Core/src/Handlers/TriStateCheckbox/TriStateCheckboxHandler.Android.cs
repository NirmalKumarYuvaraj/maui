using System;
using System.Runtime.CompilerServices;
using Android.Content.Res;
using Google.Android.Material.CheckBox;

namespace Microsoft.Maui.Handlers
{
	public partial class TriStateCheckboxHandler : ViewHandler<ITriStateCheckbox, MaterialCheckBox>
	{
		sealed class CheckColorDefaults
		{
			public ColorStateList? IconTint { get; }

			public CheckColorDefaults(MaterialCheckBox platformView) =>
				IconTint = platformView.ButtonIconTintList;
		}

		static readonly ConditionalWeakTable<MaterialCheckBox, CheckColorDefaults> CheckColorCache = new();

		protected override MaterialCheckBox CreatePlatformView() =>
			new MauiTriStateCheckBox(MauiMaterialContextThemeWrapper.Create(Context));

		protected override void ConnectHandler(MaterialCheckBox platformView)
		{
			base.ConnectHandler(platformView);

			if (platformView is MauiTriStateCheckBox triState)
				triState.ToggleRequested += OnToggleRequested;
		}

		protected override void DisconnectHandler(MaterialCheckBox platformView)
		{
			if (platformView is MauiTriStateCheckBox triState)
				triState.ToggleRequested -= OnToggleRequested;

			base.DisconnectHandler(platformView);
		}

		// This is an Android-specific mapping
		public static partial void MapBackground(ITriStateCheckboxHandler handler, ITriStateCheckbox checkbox)
		{
			handler.PlatformView?.UpdateCheckBoxBackground(checkbox);
		}

		public static partial void MapIsChecked(ITriStateCheckboxHandler handler, ITriStateCheckbox checkbox)
		{
			if (handler.PlatformView is not MaterialCheckBox platformView)
				return;

			platformView.CheckedState = checkbox.IsChecked switch
			{
				true => MaterialCheckBox.StateChecked,
				false => MaterialCheckBox.StateUnchecked,
				null => MaterialCheckBox.StateIndeterminate,
			};
		}

		public static partial void MapForeground(ITriStateCheckboxHandler handler, ITriStateCheckbox checkbox)
		{
			handler.PlatformView?.UpdateCheckBoxForeground(checkbox.Foreground);
		}

		public static partial void MapCheckColor(ITriStateCheckboxHandler handler, ITriStateCheckbox checkbox)
		{
			if (handler.PlatformView is not MaterialCheckBox platformView)
				return;

			if (checkbox.CheckColor is { } color)
			{
				CheckColorCache.GetValue(platformView, static view => new CheckColorDefaults(view));
				platformView.ButtonIconTintList = ColorStateList.ValueOf(color.ToPlatform());
			}
			else if (CheckColorCache.TryGetValue(platformView, out var defaults))
			{
				// MaterialCheckBox does not clear a drawable's previous tint when given a null list.
				platformView.ButtonIconDrawable?.SetTintList(defaults.IconTint);
				platformView.ButtonIconTintList = defaults.IconTint;
				CheckColorCache.Remove(platformView);
			}
		}

		void OnToggleRequested(object? sender, EventArgs e)
		{
			if (VirtualView is { IsEnabled: true } virtualView)
				virtualView.Toggle();
		}
	}
}
