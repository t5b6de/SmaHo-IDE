using System.Globalization;
using System.Windows.Data;

namespace SmaHo_C_IDE.Helper
{
    /// <summary>Kehrt einen Wahrheitswert um, z. B. für zwei Auswahlknöpfe zu einer Eigenschaft.</summary>
    public sealed class InverseBoolConverter : IValueConverter
    {
        public static InverseBoolConverter Instance { get; } = new();

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is not true;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => value is not true;
    }
}
