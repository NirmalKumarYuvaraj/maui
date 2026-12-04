namespace Microsoft.Maui.Layouts
{
	internal interface IGridLayoutSharedSize
	{
		void OnMeasureConstraintsChanged(double widthConstraint, double heightConstraint);

		bool HasSharedSizes(bool isColumn);

		bool TryGetSharedSize(bool isColumn, int index, out GridLength gridLength, out double size);

		void ReportSharedSize(bool isColumn, int index, double size);
	}
}
