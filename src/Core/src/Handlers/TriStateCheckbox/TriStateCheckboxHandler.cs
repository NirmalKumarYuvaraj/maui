#nullable enable
#if __IOS__ || MACCATALYST
using PlatformView = Microsoft.Maui.Platform.MauiCheckBox;
#elif __ANDROID__
using PlatformView = Google.Android.Material.CheckBox.MaterialCheckBox;
#elif WINDOWS
using PlatformView = Microsoft.UI.Xaml.Controls.CheckBox;
#elif (NETSTANDARD || !PLATFORM)
using PlatformView = System.Object;
#endif

namespace Microsoft.Maui.Handlers
{
	/// <summary>
	/// Represents the view handler for the abstract <see cref="ITriStateCheckbox"/> view and its platform-specific implementation.
	/// </summary>
	/// <remarks>
	/// The handler reuses the same native checkbox controls and the same rendering, sizing and tinting helpers as
	/// <see cref="CheckBoxHandler"/>, but keeps its own nullable state contract.
	/// </remarks>
	public partial class TriStateCheckboxHandler : ITriStateCheckboxHandler
	{
		public static IPropertyMapper<ITriStateCheckbox, ITriStateCheckboxHandler> Mapper = new PropertyMapper<ITriStateCheckbox, ITriStateCheckboxHandler>(ViewHandler.ViewMapper)
		{
#if MONOANDROID
			[nameof(ITriStateCheckbox.Background)] = MapBackground,
#endif
			[nameof(ITriStateCheckbox.IsChecked)] = MapIsChecked,
			[nameof(ITriStateCheckbox.Foreground)] = MapForeground,
			[nameof(ITriStateCheckbox.CheckColor)] = MapCheckColor,
		}.WithFrameworkMappingsSealed();

		public static CommandMapper<ITriStateCheckbox, ITriStateCheckboxHandler> CommandMapper = new(ViewCommandMapper)
		{
		};

		public TriStateCheckboxHandler() : base(Mapper, CommandMapper)
		{
		}

		public TriStateCheckboxHandler(IPropertyMapper? mapper)
			: base(mapper ?? Mapper, CommandMapper)
		{
		}

		public TriStateCheckboxHandler(IPropertyMapper? mapper, CommandMapper? commandMapper)
			: base(mapper ?? Mapper, commandMapper ?? CommandMapper)
		{
		}

		ITriStateCheckbox ITriStateCheckboxHandler.VirtualView => VirtualView;

		PlatformView ITriStateCheckboxHandler.PlatformView => PlatformView;

#if MONOANDROID
		/// <summary>
		/// Maps the abstract <see cref="IView.Background"/> property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="checkbox">The associated <see cref="ITriStateCheckbox"/> instance.</param>
		public static partial void MapBackground(ITriStateCheckboxHandler handler, ITriStateCheckbox checkbox);
#endif

		/// <summary>
		/// Maps the abstract <see cref="ITriStateCheckbox.IsChecked"/> property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="checkbox">The associated <see cref="ITriStateCheckbox"/> instance.</param>
		public static partial void MapIsChecked(ITriStateCheckboxHandler handler, ITriStateCheckbox checkbox);

		/// <summary>
		/// Maps the abstract <see cref="ITriStateCheckbox.Foreground"/> property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="checkbox">The associated <see cref="ITriStateCheckbox"/> instance.</param>
		public static partial void MapForeground(ITriStateCheckboxHandler handler, ITriStateCheckbox checkbox);

		/// <summary>
		/// Maps the abstract <see cref="ITriStateCheckbox.CheckColor"/> property to the platform checkmark and indeterminate dash.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="checkbox">The associated <see cref="ITriStateCheckbox"/> instance.</param>
		public static partial void MapCheckColor(ITriStateCheckboxHandler handler, ITriStateCheckbox checkbox);
	}
}
