#nullable disable
using System;

namespace Microsoft.Maui.Controls
{
	/// <summary>An <see cref="Microsoft.Maui.Controls.IDefinition"/> that defines properties for a column in a <see cref="Microsoft.Maui.Controls.Grid"/>.</summary>
	public sealed class ColumnDefinition : BindableObject, IDefinition, IGridColumnDefinition
	{
		/// <summary>Bindable property for <see cref="Width"/>.</summary>
		public static readonly BindableProperty WidthProperty = BindableProperty.Create(nameof(Width), typeof(GridLength), typeof(ColumnDefinition), GridLength.Star,
			propertyChanged: (bindable, oldValue, newValue) => ((ColumnDefinition)bindable).OnSizeChanged());

#nullable enable annotations
		/// <summary>Bindable property for <see cref="SharedSizeGroup"/>.</summary>
		public static readonly BindableProperty SharedSizeGroupProperty = BindableProperty.Create(
			nameof(SharedSizeGroup), typeof(string), typeof(ColumnDefinition), null,
			validateValue: static (bindable, value) => SharedSizeGroupName.IsValid(value as string),
			propertyChanged: static (bindable, oldValue, newValue) => ((ColumnDefinition)bindable).OnSizeChanged());

		/// <summary>Creates a new <see cref="Microsoft.Maui.Controls.ColumnDefinition"/> object with default values.</summary>
		public ColumnDefinition()
		{
		}

		public ColumnDefinition(GridLength width)
			=> SetValue(WidthProperty, width);

		/// <summary>Gets or sets the width of the column.</summary>
		[System.ComponentModel.TypeConverter(typeof(Converters.GridLengthTypeConverter))]
		public GridLength Width
		{
			get { return (GridLength)GetValue(WidthProperty); }
			set { SetValue(WidthProperty, value); }
		}

		/// <summary>Gets or sets the shared-size group for this column definition.</summary>
		public string? SharedSizeGroup
		{
			get => (string?)GetValue(SharedSizeGroupProperty);
			set => SetValue(SharedSizeGroupProperty, value);
		}
#nullable disable

		internal double ActualWidth { get; set; }

		internal double MinimumWidth { get; set; } = -1;

		public event EventHandler SizeChanged;

		void OnSizeChanged() => SizeChanged?.Invoke(this, EventArgs.Empty);
	}
}
