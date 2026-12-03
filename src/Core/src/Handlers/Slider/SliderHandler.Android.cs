using Android.Content.Res;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Widget;

namespace Microsoft.Maui.Handlers
{
	public partial class SliderHandler : ViewHandler<ISlider, SeekBar>, IPlatformThemeRefreshable
	{
		PlatformThemeTracker? _themeTracker;

		SeekBarChangeListener ChangeListener { get; } = new SeekBarChangeListener();

		protected override SeekBar CreatePlatformView()
		{
			return new SeekBar(Context)
			{
				DuplicateParentStateEnabled = false,
				Max = (int)SliderExtensions.PlatformMaxValue
			};
		}

		protected override void ConnectHandler(SeekBar platformView)
		{
			ChangeListener.Handler = this;
			platformView.SetOnSeekBarChangeListener(ChangeListener);

			_themeTracker ??= new PlatformThemeTracker(RefreshPlatformTheme);
			_themeTracker.Connect(platformView);
		}

		protected override void DisconnectHandler(SeekBar platformView)
		{
			ChangeListener.Handler = null;
			platformView.SetOnSeekBarChangeListener(null);

			_themeTracker?.Disconnect();
		}

		void IPlatformThemeRefreshable.RefreshPlatformThemeIfNeeded() =>
			_themeTracker?.RefreshIfNeeded();

		void RefreshPlatformTheme()
		{
			var platformView = PlatformView;

			// The track and thumb drawables have their theme colors baked in when inflated,
			// so adopt the ones inflated for the current theme by a throwaway prototype.
			using var prototype = new SeekBar(platformView.Context ?? Context);

			if (prototype.ProgressDrawable is Drawable progressDrawable)
				platformView.ProgressDrawable = progressDrawable;

			if (VirtualView?.ThumbImageSource is null && prototype.Thumb is Drawable thumb)
				platformView.SetThumb(thumb);

			UpdateValue(nameof(ISlider.MinimumTrackColor));
			UpdateValue(nameof(ISlider.MaximumTrackColor));
			UpdateValue(nameof(ISlider.ThumbColor));
		}

		public static void MapMinimum(ISliderHandler handler, ISlider slider)
		{
			handler.PlatformView?.UpdateMinimum(slider);
		}

		public static void MapMaximum(ISliderHandler handler, ISlider slider)
		{
			handler.PlatformView?.UpdateMaximum(slider);
		}

		public static void MapValue(ISliderHandler handler, ISlider slider)
		{
			handler.PlatformView?.UpdateValue(slider);
		}

		public static void MapMinimumTrackColor(ISliderHandler handler, ISlider slider)
		{
			handler.PlatformView?.UpdateMinimumTrackColor(slider);
		}

		public static void MapMaximumTrackColor(ISliderHandler handler, ISlider slider)
		{
			handler.PlatformView?.UpdateMaximumTrackColor(slider);
		}

		public static void MapThumbColor(ISliderHandler handler, ISlider slider)
		{
			handler.PlatformView?.UpdateThumbColor(slider);
		}

		public static void MapThumbImageSource(ISliderHandler handler, ISlider slider)
		{
			var provider = handler.GetRequiredService<IImageSourceServiceProvider>();

			handler.PlatformView?.UpdateThumbImageSourceAsync(slider, provider)
				.FireAndForget(handler);
		}

		void OnProgressChanged(SeekBar seekBar, int progress, bool fromUser)
		{
			if (VirtualView == null || !fromUser)
				return;

			var min = VirtualView.Minimum;
			var max = VirtualView.Maximum;

			var value = min + (max - min) * (progress / SliderExtensions.PlatformMaxValue);

			VirtualView.Value = value;
		}

		void OnStartTrackingTouch(SeekBar seekBar) =>
			VirtualView?.DragStarted();

		void OnStopTrackingTouch(SeekBar seekBar) =>
			VirtualView?.DragCompleted();

		internal class SeekBarChangeListener : Java.Lang.Object, SeekBar.IOnSeekBarChangeListener
		{
			public SliderHandler? Handler { get; set; }

			public SeekBarChangeListener()
			{
			}

			public void OnProgressChanged(SeekBar? seekBar, int progress, bool fromUser)
			{
				if (Handler == null || seekBar == null)
					return;

				Handler.OnProgressChanged(seekBar, progress, fromUser);
			}

			public void OnStartTrackingTouch(SeekBar? seekBar)
			{
				if (Handler == null || seekBar == null)
					return;

				Handler.OnStartTrackingTouch(seekBar);
			}

			public void OnStopTrackingTouch(SeekBar? seekBar)
			{
				if (Handler == null || seekBar == null)
					return;

				Handler.OnStopTrackingTouch(seekBar);
			}
		}
	}
}