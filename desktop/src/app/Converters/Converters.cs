using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace PhoneBridge.Desktop.Converters;

/// <summary>
/// Enlaza un valor de enumeración con un RadioButton: <c>ConverterParameter</c> es el nombre del valor.
/// Es de doble sentido: marcar el botón asigna ese valor; desmarcarlo no hace nada.
/// </summary>
public sealed class EnumMatchConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value?.ToString() == parameter?.ToString();

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? Enum.Parse(targetType, parameter.ToString()!) : Binding.DoNothing;
}

/// <summary>Clave de icono («speaker») → geometría del recurso <c>Icon_speaker</c>.</summary>
public sealed class IconKeyConverter : IValueConverter
{
    public object? Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        System.Windows.Application.Current.TryFindResource("Icon_" + value);

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        DependencyProperty.UnsetValue;
}
