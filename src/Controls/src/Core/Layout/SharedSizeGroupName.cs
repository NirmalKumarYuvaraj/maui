#nullable enable
namespace Microsoft.Maui.Controls
{
	internal static class SharedSizeGroupName
	{
		public static bool IsValid(string? value)
		{
			if (value is null)
				return true;

			if (value.Length == 0 || char.IsDigit(value[0]))
				return false;

			for (int i = 0; i < value.Length; i++)
			{
				if (char.IsLetterOrDigit(value[i]) || value[i] == '_')
					continue;

				return false;
			}

			return true;
		}
	}
}
