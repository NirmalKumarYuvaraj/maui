using Google.Android.Material.ProgressIndicator;
using static Android.Resource;
using AndroidProgressBar = Android.Widget.ProgressBar;

namespace Microsoft.Maui.Handlers
{
	public partial class ProgressBarHandler : ViewHandler<IProgress, AndroidProgressBar>, IPlatformThemeRefreshable
	{
		PlatformThemeTracker? _themeTracker;

		private protected override void OnConnectHandler(global::Android.Views.View platformView)
		{
			base.OnConnectHandler(platformView);

			_themeTracker ??= new PlatformThemeTracker(RefreshPlatformTheme);
			_themeTracker.Connect(platformView);
		}

		private protected override void OnDisconnectHandler(global::Android.Views.View platformView)
		{
			_themeTracker?.Disconnect();

			base.OnDisconnectHandler(platformView);
		}

		void IPlatformThemeRefreshable.RefreshPlatformThemeIfNeeded() =>
			_themeTracker?.RefreshIfNeeded();

		void RefreshPlatformTheme()
		{
			var platformView = PlatformView;
			var context = platformView.Context ?? Context;

			if (platformView is LinearProgressIndicator indicator)
			{
				// The indicator color is re-resolved from the theme by the ProgressColor mapping.
				using var prototype = new LinearProgressIndicator(context);
				indicator.TrackColor = prototype.TrackColor;
			}
			else
			{
				// The horizontal progress drawable has its theme colors baked in when inflated,
				// so adopt the one inflated for the current theme by a throwaway prototype.
				using var prototype = new AndroidProgressBar(context, null, Attribute.ProgressBarStyleHorizontal);
				if (prototype.ProgressDrawable is global::Android.Graphics.Drawables.Drawable progressDrawable)
					platformView.ProgressDrawable = progressDrawable;
			}

			UpdateValue(nameof(IProgress.ProgressColor));
		}

		protected override AndroidProgressBar CreatePlatformView()
		{
			return new AndroidProgressBar(Context, null, Attribute.ProgressBarStyleHorizontal)
			{
				Indeterminate = false,
				Max = ProgressBarExtensions.Maximum
			};
		}

		public static void MapProgress(IProgressBarHandler handler, IProgress progress)
		{
			handler.PlatformView?.UpdateProgress(progress);
		}

		public static void MapProgressColor(IProgressBarHandler handler, IProgress progress)
		{
			handler.PlatformView?.UpdateProgressColor(progress);
		}
	}
}