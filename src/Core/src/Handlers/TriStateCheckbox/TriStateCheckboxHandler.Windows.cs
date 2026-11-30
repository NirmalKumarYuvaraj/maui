using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml.Controls;

namespace Microsoft.Maui.Handlers
{
	public partial class TriStateCheckboxHandler : ViewHandler<ITriStateCheckbox, CheckBox>
	{
		static readonly string[] CheckColorResourceKeys =
		{
			"CheckBoxCheckGlyphForegroundChecked",
			"CheckBoxCheckGlyphForegroundCheckedPointerOver",
			"CheckBoxCheckGlyphForegroundCheckedPressed",
			"CheckBoxCheckGlyphForegroundCheckedDisabled",
			"CheckBoxCheckGlyphForegroundIndeterminate",
			"CheckBoxCheckGlyphForegroundIndeterminatePointerOver",
			"CheckBoxCheckGlyphForegroundIndeterminatePressed",
			"CheckBoxCheckGlyphForegroundIndeterminateDisabled",
		};

		static readonly ConditionalWeakTable<CheckBox, Dictionary<string, object>> CheckColorCache = new();

		protected override CheckBox CreatePlatformView()
		{
			var checkBox = new MauiTriStateCheckBox();

			CheckBoxHandler.AdjustCheckBoxForNoText(checkBox);

			return checkBox;
		}

		protected override void ConnectHandler(CheckBox platformView)
		{
			base.ConnectHandler(platformView);

			if (platformView is MauiTriStateCheckBox triState)
				triState.ToggleRequested += OnToggleRequested;
		}

		protected override void DisconnectHandler(CheckBox platformView)
		{
			base.DisconnectHandler(platformView);

			if (platformView is MauiTriStateCheckBox triState)
				triState.ToggleRequested -= OnToggleRequested;
		}

		public static partial void MapIsChecked(ITriStateCheckboxHandler handler, ITriStateCheckbox checkbox)
		{
			if (handler.PlatformView is not CheckBox platformView)
				return;

			platformView.IsThreeState = true;
			platformView.IsChecked = checkbox.IsChecked;
		}

		public static partial void MapForeground(ITriStateCheckboxHandler handler, ITriStateCheckbox checkbox)
		{
			handler.PlatformView?.UpdateCheckBoxForeground(checkbox.Foreground, CheckBoxExtensions.TriStateTintColorResourceKeys);
		}

		public static partial void MapCheckColor(ITriStateCheckboxHandler handler, ITriStateCheckbox checkbox)
		{
			if (handler.PlatformView is not CheckBox platformView)
				return;

			if (checkbox.CheckColor is { } color)
			{
				CheckColorCache.GetValue(platformView, static view =>
				{
					var originalResources = new Dictionary<string, object>();
					foreach (var key in CheckColorResourceKeys)
					{
						if (view.Resources.TryGetValue(key, out var value))
							originalResources.Add(key, value);
					}

					return originalResources;
				});
				platformView.Resources.SetValueForAllKey(CheckColorResourceKeys, color.ToPlatform());
			}
			else if (CheckColorCache.TryGetValue(platformView, out var defaults))
			{
				platformView.Resources.RemoveKeys(CheckColorResourceKeys);
				foreach (var resource in defaults)
					platformView.Resources[resource.Key] = resource.Value;
				CheckColorCache.Remove(platformView);
			}
			else
			{
				return;
			}

			platformView.RefreshThemeResources();
		}

		void OnToggleRequested(object? sender, EventArgs e)
		{
			if (VirtualView is { IsEnabled: true } virtualView)
				virtualView.Toggle();
		}

		internal override bool PreventGestureBubbling => true;
	}
}
