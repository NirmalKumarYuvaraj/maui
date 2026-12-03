using Android.Views;
using Android.Widget;
using AndroidX.AppCompat.Widget;
using AndroidX.Core.Content;
using AndroidX.Core.Widget;
using Google.Android.Material.RadioButton;

namespace Microsoft.Maui.Handlers
{
	public partial class RadioButtonHandler : ViewHandler<IRadioButton, View>, IPlatformThemeRefreshable
	{
		PlatformThemeTracker? _themeTracker;

		internal static AppCompatRadioButton? GetPlatformRadioButton(IRadioButtonHandler handler) => handler.PlatformView as AppCompatRadioButton;

		public override void PlatformArrange(Graphics.Rect frame)
		{
			this.PrepareForTextViewArrange(frame);
			base.PlatformArrange(frame);
		}

		protected override AppCompatRadioButton CreatePlatformView()
		{
			return new AppCompatRadioButton(Context)
			{
				SoundEffectsEnabled = false
			};
		}

		protected override void ConnectHandler(View platformView)
		{
			AppCompatRadioButton? platformRadioButton = GetPlatformRadioButton(this);
			if (platformRadioButton != null)
				platformRadioButton.CheckedChange += OnCheckChanged;

			_themeTracker ??= new PlatformThemeTracker(RefreshPlatformTheme);
			_themeTracker.Connect(platformView);
		}

		protected override void DisconnectHandler(View platformView)
		{
			if (platformView is AppCompatRadioButton platformRadioButton)
				platformRadioButton.CheckedChange -= OnCheckChanged;

			_themeTracker?.Disconnect();
		}

		void IPlatformThemeRefreshable.RefreshPlatformThemeIfNeeded() =>
			_themeTracker?.RefreshIfNeeded();

		void RefreshPlatformTheme()
		{
			if (GetPlatformRadioButton(this) is not AppCompatRadioButton platformRadioButton)
				return;

			var context = platformRadioButton.Context ?? Context;

			using AppCompatRadioButton prototype = platformRadioButton is MaterialRadioButton
				? new MaterialRadioButton(context)
				: new AppCompatRadioButton(context);

			platformRadioButton.ResetDefaultTextColors(prototype.TextColors);

			// AppCompat tints the default radio drawable through a per-context cache that does not
			// track configuration changes, so resolve the tint directly when the style does not set one.
			var buttonTint = CompoundButtonCompat.GetButtonTintList(prototype)
				?? ContextCompat.GetColorStateList(context, Resource.Color.abc_tint_btn_checkable);

			if (buttonTint is not null)
				CompoundButtonCompat.SetButtonTintList(platformRadioButton, buttonTint);

			UpdateValue(nameof(ITextStyle.TextColor));
		}

		public static void MapBackground(IRadioButtonHandler handler, IRadioButton radioButton)
		{
			GetPlatformRadioButton(handler)?.UpdateBackground(radioButton);
		}

		public static void MapIsChecked(IRadioButtonHandler handler, IRadioButton radioButton)
		{
			GetPlatformRadioButton(handler)?.UpdateIsChecked(radioButton);
		}

		public static void MapContent(IRadioButtonHandler handler, IRadioButton radioButton)
		{
			GetPlatformRadioButton(handler)?.UpdateContent(radioButton);
		}

		public static void MapTextColor(IRadioButtonHandler handler, ITextStyle textStyle)
		{
			GetPlatformRadioButton(handler)?.UpdateTextColor(textStyle);
		}

		public static void MapCharacterSpacing(IRadioButtonHandler handler, ITextStyle textStyle)
		{
			GetPlatformRadioButton(handler)?.UpdateCharacterSpacing(textStyle);
		}

		public static void MapFont(IRadioButtonHandler handler, ITextStyle textStyle)
		{
			var fontManager = handler.GetRequiredService<IFontManager>();

			GetPlatformRadioButton(handler)?.UpdateFont(textStyle, fontManager);
		}

		public static void MapStrokeColor(IRadioButtonHandler handler, IRadioButton radioButton)
		{
			GetPlatformRadioButton(handler)?.UpdateStrokeColor(radioButton);
		}

		public static void MapStrokeThickness(IRadioButtonHandler handler, IRadioButton radioButton)
		{
			GetPlatformRadioButton(handler)?.UpdateStrokeThickness(radioButton);
		}

		public static void MapCornerRadius(IRadioButtonHandler handler, IRadioButton radioButton)
		{
			GetPlatformRadioButton(handler)?.UpdateCornerRadius(radioButton);
		}

		void OnCheckChanged(object? sender, CompoundButton.CheckedChangeEventArgs e)
		{
			if (VirtualView == null)
				return;

			VirtualView.IsChecked = e.IsChecked;
		}
	}
}