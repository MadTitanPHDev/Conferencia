using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace ConferenciaNFs.Infrastructure;

/// <summary>
/// Converte uma quantidade em largura proporcional de coluna (estrela). Zero ocupa nada.
/// </summary>
public sealed class InteiroParaEstrelaConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var quantidade = value switch
        {
            int inteiro => inteiro,
            long longo => (int)longo,
            _ => 0
        };

        if (quantidade <= 0)
            return new GridLength(0);

        return new GridLength(quantidade, GridUnitType.Star);
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
