using System;
using Android.Content.Res;
using Android.Widget;
using Google.Android.Material.ProgressIndicator;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Handlers
{
	public partial class ActivityIndicatorHandler : ViewHandler<IActivityIndicator, ProgressBar>, IPlatformThemeRefreshable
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

			if (platformView is CircularProgressIndicator indicator)
			{
				using var prototype = new MaterialActivityIndicator(context);
				indicator.SetIndicatorColor(prototype.GetIndicatorColor());
				indicator.TrackColor = prototype.TrackColor;
			}
			else if (PlatformThemeRefresh.GetThemeColorStateList(context, global::Android.Resource.Attribute.ColorControlActivated) is ColorStateList accent)
			{
				// Tinting keeps the running indeterminate animation, unlike swapping the drawable.
				platformView.IndeterminateTintList = accent;
			}

			UpdateValue(nameof(IActivityIndicator.Color));
		}

		protected override ProgressBar CreatePlatformView() => new ProgressBar(Context) { Indeterminate = true };

		public static partial void MapIsRunning(IActivityIndicatorHandler handler, IActivityIndicator activityIndicator)
		{
			handler.PlatformView?.UpdateIsRunning(activityIndicator);
		}

		public static partial void MapColor(IActivityIndicatorHandler handler, IActivityIndicator activityIndicator)
		{
			handler.PlatformView?.UpdateColor(activityIndicator);
		}
	}

	public class ActivityIndicatorHandler2 : ActivityIndicatorHandler
	{
		protected override MaterialActivityIndicator CreatePlatformView()
		{
			return new MaterialActivityIndicator(Context)
			{
				Indeterminate = true
			};
		}

		public override void PlatformArrange(Rect frame)
		{
			if (Context == null || PlatformView == null)
			{
				return;
			}

			// Get the child's desired size (what it measured at)
			var desiredWidth = VirtualView?.DesiredSize.Width ?? frame.Width;
			var desiredHeight = VirtualView?.DesiredSize.Height ?? frame.Height;

			// Constrain to desired size (don't let parent stretch us)
			var constrainedWidth = Math.Min(frame.Width, desiredWidth);
			var constrainedHeight = Math.Min(frame.Height, desiredHeight);

			// Create new frame with constrained size, centered if necessary
			var arrangeFrame = new Rect(
				frame.X + (frame.Width - constrainedWidth) / 2,
				frame.Y + (frame.Height - constrainedHeight) / 2,
				constrainedWidth,
				constrainedHeight);

			base.PlatformArrange(arrangeFrame);
		}
	}
}
