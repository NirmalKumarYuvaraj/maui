using Android.Views;
using Android.Widget;
using AndroidX.AppCompat.Widget;
using Google.Android.Material.CheckBox;

namespace Microsoft.Maui.Handlers
{
	public partial class CheckBoxHandler : ViewHandler<ICheckBox, AppCompatCheckBox>, IPlatformThemeRefreshable
	{
		PlatformThemeTracker? _themeTracker;

		protected override AppCompatCheckBox CreatePlatformView()
		{
			var platformCheckBox = new MaterialCheckBox(MauiMaterialContextThemeWrapper.Create(Context))
			{
				SoundEffectsEnabled = false
			};

			platformCheckBox.SetClipToOutline(true);
			return platformCheckBox;
		}

		protected override void ConnectHandler(AppCompatCheckBox platformView)
		{
			platformView.CheckedChange += OnCheckedChange;

			_themeTracker ??= new PlatformThemeTracker(RefreshPlatformTheme);
			_themeTracker.Connect(platformView);
		}

		protected override void DisconnectHandler(AppCompatCheckBox platformView)
		{
			platformView.CheckedChange -= OnCheckedChange;

			_themeTracker?.Disconnect();
		}

		void IPlatformThemeRefreshable.RefreshPlatformThemeIfNeeded() =>
			_themeTracker?.RefreshIfNeeded();

		void RefreshPlatformTheme()
		{
			using var prototype = new MaterialCheckBox(MauiMaterialContextThemeWrapper.Create(Context));

			PlatformView.ResetDefaultButtonTint(prototype.ButtonTintList);

			UpdateValue(nameof(ICheckBox.Foreground));
			UpdateValue(nameof(IView.Background));
		}

		// This is an Android-specific mapping
		public static partial void MapBackground(ICheckBoxHandler handler, ICheckBox check)
		{
			handler.PlatformView?.UpdateBackground(check);
		}

		public static partial void MapIsChecked(ICheckBoxHandler handler, ICheckBox check)
		{
			handler.PlatformView?.UpdateIsChecked(check);
		}

		public static partial void MapForeground(ICheckBoxHandler handler, ICheckBox check)
		{
			handler.PlatformView?.UpdateForeground(check);
		}

		void OnCheckedChange(object? sender, CompoundButton.CheckedChangeEventArgs e)
		{
			if (VirtualView != null)
				VirtualView.IsChecked = e.IsChecked;
		}
	}
}