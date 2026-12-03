using System;
using Android.Graphics.Drawables;
using Android.Views;
using Android.Widget;
using AButton = Android.Widget.Button;
using AOrientation = Android.Widget.Orientation;

namespace Microsoft.Maui.Handlers
{
	public partial class StepperHandler : ViewHandler<IStepper, MauiStepper>, IAndroidStepperHandler, IPlatformThemeRefreshable
	{
		AButton? _downButton;
		AButton? _upButton;
		PlatformThemeTracker? _themeTracker;
		Drawable? _defaultDownBackground;
		Drawable? _defaultUpBackground;


		AButton? IAndroidStepperHandler.UpButton => _upButton;

		AButton? IAndroidStepperHandler.DownButton => _downButton;

		protected override MauiStepper CreatePlatformView()
		{
			var stepperLayout = new MauiStepper(Context)
			{
				Orientation = AOrientation.Horizontal,
				Focusable = true,
				DescendantFocusability = DescendantFocusability.AfterDescendants
			};

			StepperHandlerManager.CreateStepperButtons(this, out _downButton, out _upButton);

			if (_downButton != null)
				stepperLayout.AddView(_downButton, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.MatchParent, 1));

			if (_upButton != null)
				stepperLayout.AddView(_upButton, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.MatchParent, 1));

			return stepperLayout;
		}

		private protected override void OnConnectHandler(View platformView)
		{
			base.OnConnectHandler(platformView);

			_defaultDownBackground = _downButton?.Background;
			_defaultUpBackground = _upButton?.Background;
			_themeTracker ??= new PlatformThemeTracker(RefreshPlatformTheme);
			_themeTracker.Connect(platformView);
		}

		private protected override void OnDisconnectHandler(View platformView)
		{
			_themeTracker?.Disconnect();
			_defaultDownBackground = null;
			_defaultUpBackground = null;

			base.OnDisconnectHandler(platformView);
		}

		void IPlatformThemeRefreshable.RefreshPlatformThemeIfNeeded() =>
			_themeTracker?.RefreshIfNeeded();

		// The +/- buttons are plain framework buttons whose background and text colors are
		// resolved from the theme when created; adopt those of buttons created for the current theme.
		void RefreshPlatformTheme()
		{
			_defaultDownBackground = RefreshStepperButton(_downButton, _defaultDownBackground);
			_defaultUpBackground = RefreshStepperButton(_upButton, _defaultUpBackground);
		}

		static Drawable? RefreshStepperButton(AButton? button, Drawable? defaultBackground)
		{
			if (button?.Context is not { } context)
				return defaultBackground;

			using var prototype = new AButton(context);

			if (prototype.TextColors is { } textColors)
				button.SetTextColor(textColors);

			if (defaultBackground is not null && ReferenceEquals(button.Background, defaultBackground) && prototype.Background is Drawable background)
			{
				button.Background = background;
				return background;
			}

			return defaultBackground;
		}

		public static void MapIsEnabled(IStepperHandler handler, IStepper stepper)
		{
			handler.PlatformView?.UpdateIsEnabled(stepper);
		}

		public static void MapMinimum(IStepperHandler handler, IStepper stepper)
		{
			handler.PlatformView?.UpdateMinimum(stepper);
		}

		public static void MapMaximum(IStepperHandler handler, IStepper stepper)
		{
			handler.PlatformView?.UpdateMaximum(stepper);
		}

		public static void MapIncrement(IStepperHandler handler, IStepper stepper)
		{
			handler.PlatformView?.UpdateIncrement(stepper);
		}

		public static void MapValue(IStepperHandler handler, IStepper stepper)
		{
			handler.PlatformView?.UpdateValue(stepper);
		}

		AButton IAndroidStepperHandler.CreateButton()
		{
			if (Context == null)
				throw new ArgumentException("Context is null or empty", nameof(Context));

			var button = new AButton(Context);
			button.SetHeight((int)Context.ToPixels(10.0));
			return button;
		}
	}
}