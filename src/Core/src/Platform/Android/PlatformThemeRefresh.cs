using System;
using System.Runtime.CompilerServices;
using Android.App;
using Android.Content;
using Android.Content.Res;
using Android.Graphics.Drawables;
using Android.Util;
using Android.Widget;
using AndroidX.Core.Content;
using AndroidX.Core.Graphics.Drawable;
using Google.Android.Material.TextField;
using AView = Android.Views.View;

namespace Microsoft.Maui.Platform
{
	/// <summary>
	/// Implemented by Android handlers that can re-apply their theme-derived native defaults
	/// (text, hint, tint and underline colors) after the light/dark mode changed while the
	/// Activity handled the uiMode configuration change instead of being recreated.
	/// </summary>
	internal interface IPlatformThemeRefreshable
	{
		void RefreshPlatformThemeIfNeeded();
	}

	/// <summary>
	/// Tracks the night mode a handler's platform view was last styled for and runs the
	/// handler's refresh callback once when it becomes stale. Refreshes are triggered by MAUI
	/// containers on configuration change, and lazily when a detached view is re-attached.
	/// </summary>
	internal sealed class PlatformThemeTracker
	{
		readonly Action _refresh;
		AView? _view;
		UiMode _appliedNightMode;

		public PlatformThemeTracker(Action refresh)
		{
			_refresh = refresh;
		}

		public void Connect(AView platformView)
		{
			Disconnect();

			_view = platformView;
			_appliedNightMode = PlatformThemeRefresh.GetNightMode(platformView.Context);
			platformView.ViewAttachedToWindow += OnViewAttachedToWindow;
		}

		public void Disconnect()
		{
			if (_view is null)
				return;

			if (_view.IsAlive())
				_view.ViewAttachedToWindow -= OnViewAttachedToWindow;

			_view = null;
		}

		public void RefreshIfNeeded()
		{
			var view = _view;
			if (view is null || !view.IsAlive())
				return;

			var context = view.Context;
			var current = PlatformThemeRefresh.GetNightMode(context);
			if (current == _appliedNightMode)
				return;

			// Stamp first so a refresh that triggers another configuration dispatch cannot re-enter.
			_appliedNightMode = current;

			PlatformThemeRefresh.EnsureContextThemeUpToDate(context);
			_refresh();
		}

		void OnViewAttachedToWindow(object? sender, AView.ViewAttachedToWindowEventArgs e) =>
			RefreshIfNeeded();
	}

	internal static class PlatformThemeRefresh
	{
		static readonly ConditionalWeakTable<Activity, StrongBox<UiMode>> s_windowNightModes = new();

		internal static UiMode GetNightMode(Context? context) =>
			context?.Resources?.Configuration is Configuration configuration
				? configuration.UiMode & UiMode.NightMask
				: UiMode.NightUndefined;

		internal static void EnsureContextThemeUpToDate(Context? context)
		{
			if (context is MauiMaterialContextThemeWrapper materialContext)
				materialContext.EnsureThemeUpToDate();
		}

		/// <summary>
		/// Asks the handlers of the direct cross-platform children of a MAUI container to refresh.
		/// Android dispatches configuration changes to every attached view, so each container only
		/// needs to handle its own children; nested containers handle theirs.
		/// </summary>
		internal static void RefreshChildren(ICrossPlatformLayout? crossPlatformLayout)
		{
			switch (crossPlatformLayout)
			{
				case ILayout layout:
					for (int i = 0; i < layout.Count; i++)
						Refresh(layout[i]);
					break;
				case IContentView contentView:
					Refresh(contentView.PresentedContent);
					break;
			}
		}

		/// <summary>
		/// Refreshes every MAUI container in a native view tree. This is needed when AppCompat applies
		/// <c>AppCompatDelegate.DefaultNightMode</c> (set from <c>UserAppTheme</c>): it updates the Activity
		/// resources and calls <c>Activity.OnConfigurationChanged</c>, but it does not dispatch the change
		/// to the views, so <c>View.OnConfigurationChanged</c> never runs. Handlers that are already up to
		/// date skip the work, so this is safe to run after a system change that did reach the views.
		/// </summary>
		internal static void RefreshViewTree(AView? view)
		{
			switch (view)
			{
				case LayoutViewGroup layoutViewGroup:
					RefreshChildren(layoutViewGroup.CrossPlatformLayout);
					break;
				case ContentViewGroup contentViewGroup:
					RefreshChildren(contentViewGroup.CrossPlatformLayout);
					break;
				case MauiScrollView scrollView:
					RefreshChildren(scrollView.CrossPlatformLayout);
					break;
			}

			if (view is global::Android.Views.ViewGroup viewGroup)
			{
				for (int i = 0; i < viewGroup.ChildCount; i++)
					RefreshViewTree(viewGroup.GetChildAt(i));
			}
		}

		internal static void Refresh(IView? view)
		{
			if (view?.Handler is IPlatformThemeRefreshable refreshable)
				refreshable.RefreshPlatformThemeIfNeeded();
		}

		internal static ColorStateList? GetThemeColorStateList(Context? context, int attr)
		{
			if (context is null)
				return null;

			using var attributes = context.ObtainStyledAttributes(new[] { attr });
			return attributes.GetColorStateList(0);
		}

		/// <summary>
		/// Copies the theme-derived text and hint colors of a freshly created prototype onto an existing
		/// <see cref="EditText"/>, so null-color mappings and color state lists built on top of the
		/// current colors use the values of the current theme.
		/// </summary>
		internal static void RefreshEditTextColors(EditText editText, EditText prototype)
		{
			if (prototype.TextColors is ColorStateList textColors)
				editText.SetTextColor(textColors);

			if (prototype.HintTextColors is ColorStateList hintTextColors)
				editText.SetHintTextColor(hintTextColors);

			editText.SetHighlightColor(new global::Android.Graphics.Color(prototype.HighlightColor));
		}

		/// <summary>
		/// Copies the theme-derived colors of a freshly created Material <see cref="TextInputLayout"/>
		/// prototype onto an existing one. Colors without a getter (box stroke, box background and
		/// icon tints) are re-resolved from the layout's style the same way its constructor does.
		/// </summary>
		/// <param name="defStyleAttr">The style attribute both layouts were created with.</param>
		internal static void RefreshTextInputLayout(TextInputLayout layout, TextInputLayout prototype, int defStyleAttr = 0)
		{
			if (defStyleAttr == 0)
				defStyleAttr = Resource.Attribute.textInputStyle;

			layout.DefaultHintTextColor = prototype.DefaultHintTextColor;
			layout.HintTextColor = prototype.HintTextColor;
			layout.PlaceholderTextColor = prototype.PlaceholderTextColor;
			layout.CounterTextColor = prototype.CounterTextColor;
			layout.CounterOverflowTextColor = prototype.CounterOverflowTextColor;
			layout.PrefixTextColor = prototype.PrefixTextColor;
			layout.SuffixTextColor = prototype.SuffixTextColor;
			layout.BoxStrokeErrorColor = prototype.BoxStrokeErrorColor;

			if (OperatingSystem.IsAndroidVersionAtLeast(29))
			{
				layout.CursorColor = prototype.CursorColor;
				layout.CursorErrorColor = prototype.CursorErrorColor;
			}

			if (layout.Context is Context context)
			{
				using var attributes = context.ObtainStyledAttributes(
					null,
					Resource.Styleable.TextInputLayout,
					defStyleAttr,
					Resource.Style.Widget_Design_TextInputLayout);

				if (attributes.GetColorStateList(Resource.Styleable.TextInputLayout_boxStrokeColor) is ColorStateList stroke && stroke.IsStateful)
					layout.SetBoxStrokeColorStateList(stroke);
				else
					layout.BoxStrokeColor = prototype.BoxStrokeColor;

				if (attributes.GetColorStateList(Resource.Styleable.TextInputLayout_boxBackgroundColor) is ColorStateList boxBackground)
					layout.SetBoxBackgroundColorStateList(boxBackground);
				else
					layout.BoxBackgroundColor = prototype.BoxBackgroundColor;

				if (attributes.GetColorStateList(Resource.Styleable.TextInputLayout_endIconTint) is ColorStateList endIconTint)
					layout.SetEndIconTintList(endIconTint);

				if (attributes.GetColorStateList(Resource.Styleable.TextInputLayout_startIconTint) is ColorStateList startIconTint)
					layout.SetStartIconTintList(startIconTint);
			}

			if (layout.EditText is EditText editText && prototype.EditText is EditText prototypeEditText)
				RefreshEditTextColors(editText, prototypeEditText);
		}

		/// <summary>
		/// Replaces the default AppCompat underline of a text field with one tinted for the current
		/// theme, but only while the view still shows the default drawable it was created with.
		/// AppCompat caches the resolved underline tint per context, so the tint is resolved directly here.
		/// </summary>
		/// <returns>The drawable now considered the default underline.</returns>
		internal static Drawable? RefreshDefaultUnderline(AView? view, Drawable? currentDefault, int drawableResId = 0, int tintResId = 0)
		{
			if (view is null || currentDefault is null || !ReferenceEquals(view.Background, currentDefault))
				return currentDefault;

			var underline = CreateTintedUnderline(view.Context, drawableResId, tintResId);
			if (underline is null)
				return currentDefault;

			SetBackgroundPreservingPadding(view, underline);
			return underline;
		}

		internal static Drawable? CreateTintedUnderline(Context? context, int drawableResId = 0, int tintResId = 0)
		{
			if (context is null)
				return null;

			if (drawableResId == 0)
				drawableResId = Resource.Drawable.abc_edit_text_material;

			if (tintResId == 0)
				tintResId = Resource.Color.abc_tint_edittext;

			var drawable = ContextCompat.GetDrawable(context, drawableResId);
			var tint = ContextCompat.GetColorStateList(context, tintResId);
			if (drawable is null || tint is null)
				return drawable;

			drawable = DrawableCompat.Wrap(drawable.Mutate())!;
			DrawableCompat.SetTintList(drawable, tint);
			return drawable;
		}

		static void SetBackgroundPreservingPadding(AView view, Drawable background)
		{
			var left = view.PaddingLeft;
			var top = view.PaddingTop;
			var right = view.PaddingRight;
			var bottom = view.PaddingBottom;

			view.Background = background;
			view.SetPadding(left, top, right, bottom);
		}

		/// <summary>
		/// Re-applies the Activity window background from the current theme after the night mode changed.
		/// </summary>
		internal static void RefreshWindowChrome(Activity activity, Configuration? newConfig)
		{
			if (newConfig is null || activity.Window is not global::Android.Views.Window window)
				return;

			var nightMode = newConfig.UiMode & UiMode.NightMask;
			var applied = s_windowNightModes.GetValue(activity, _ => new StrongBox<UiMode>(UiMode.NightUndefined));
			if (applied.Value == nightMode)
				return;

			applied.Value = nightMode;

			var theme = activity.Theme;
			if (theme is null)
				return;

			using var typedValue = new TypedValue();
			if (!theme.ResolveAttribute(global::Android.Resource.Attribute.WindowBackground, typedValue, true))
				return;

			if (typedValue.Type >= DataType.FirstColorInt && typedValue.Type <= DataType.LastColorInt)
				window.SetBackgroundDrawable(new ColorDrawable(new global::Android.Graphics.Color(typedValue.Data)));
			else if (typedValue.ResourceId != 0 && ContextCompat.GetDrawable(activity, typedValue.ResourceId) is Drawable drawable)
				window.SetBackgroundDrawable(drawable);
		}
	}
}
