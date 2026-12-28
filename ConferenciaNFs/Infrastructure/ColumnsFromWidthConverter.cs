using System.Globalization;
using System.Windows.Data;

namespace ConferenciaNFs.Infrastructure;

/// <summary>
/// Quantas colunas cabem na largura. O parametro e "largura minima;maximo de colunas", com
/// ";par" no fim quando um numero impar deixaria um cartao sozinho na ultima linha.
/// </summary>
public sealed class ColumnsFromWidthConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var partes = (parameter as string ?? "240;4").Split(';');
        var minimo = double.Parse(partes[0], CultureInfo.InvariantCulture);
        var maximo = int.Parse(partes[1], CultureInfo.InvariantCulture);

        if (value is not double largura || largura < minimo * 2)
            return 1;

        var colunas = (int)Math.Min(maximo, Math.Floor(largura / minimo));
        return partes.Length > 2 && colunas % 2 == 1 ? colunas - 1 : colunas;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
