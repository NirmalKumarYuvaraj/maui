using System;
using Android.Content;
using Android.Content.Res;
using Android.Views;

namespace Microsoft.Maui.Platform;

public class MauiMaterialContextThemeWrapper : ContextThemeWrapper
{
	// IsMaterial3Enabled Flag needed for Control Level theming. App Level theming is handled in MauiAppCompatActivity
	public MauiMaterialContextThemeWrapper(Context context)
		: this(context, GetThemeResourceId(RuntimeFeature.IsMaterial3Enabled))
	{
	}

	readonly int _themeResId;
	UiMode _themeNightMode;

	MauiMaterialContextThemeWrapper(Context context, int themeResId)
		: base(context, themeResId)
	{
		_themeResId = themeResId;
		_themeNightMode = GetNightMode();
		UseMaterial3 = themeResId == Resource.Style.Maui_Material3_Theme_Base;
	}

	internal bool UseMaterial3 { get; }

	/// <summary>
	/// Re-resolves this wrapper's theme after the night mode of the underlying resources changed.
	/// The theme is created once from the base context theme plus the MAUI Material overlay, so
	/// night-qualified styles and attribute values stay frozen until the theme is rebased.
	/// </summary>
	internal void EnsureThemeUpToDate()
	{
		var nightMode = GetNightMode();
		if (nightMode == _themeNightMode)
			return;

		_themeNightMode = nightMode;

		if (Theme is not Resources.Theme theme)
			return;

		if (OperatingSystem.IsAndroidVersionAtLeast(29))
		{
			theme.Rebase();
		}
		else
		{
			if (BaseContext?.Theme is Resources.Theme baseTheme)
				theme.SetTo(baseTheme);

			theme.ApplyStyle(_themeResId, true);
		}
	}

	UiMode GetNightMode() =>
		Resources?.Configuration is Configuration configuration
			? configuration.UiMode & UiMode.NightMask
			: UiMode.NightUndefined;

	public static MauiMaterialContextThemeWrapper Create(Context context)
	{
		if (context is MauiMaterialContextThemeWrapper materialContext)
		{
			materialContext.EnsureThemeUpToDate();
			return materialContext;
		}

		return new MauiMaterialContextThemeWrapper(context);
	}

	internal static MauiMaterialContextThemeWrapper Create(Context context, bool useMaterial3)
	{
		if (context is MauiMaterialContextThemeWrapper materialContext)
		{
			if (materialContext.UseMaterial3 == useMaterial3)
			{
				materialContext.EnsureThemeUpToDate();
				return materialContext;
			}

			context = materialContext.BaseContext ?? context;
		}

		return new MauiMaterialContextThemeWrapper(context, GetThemeResourceId(useMaterial3));
	}

	static int GetThemeResourceId(bool useMaterial3) =>
		useMaterial3 ? Resource.Style.Maui_Material3_Theme_Base : Resource.Style.Maui_MainTheme_Base;
}
