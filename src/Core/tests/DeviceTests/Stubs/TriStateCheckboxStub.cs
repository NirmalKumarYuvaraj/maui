#nullable enable
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.DeviceTests.Stubs
{
	public class TriStateCheckboxStub : StubBase, ITriStateCheckbox
	{
		public bool? IsChecked { get; set; } = false;
		public bool TriState { get; set; } = true;
		public Paint? Foreground { get; set; }
		public Color? CheckColor { get; set; }

		public void Toggle()
		{
			IsChecked = IsChecked switch
			{
				true => TriState ? null : false,
				null => false,
				false => true,
			};
			Handler?.UpdateValue(nameof(IsChecked));
		}
	}
}
