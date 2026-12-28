using System.Globalization;
using System.Net;
using System.Windows.Data;

namespace ConferenciaNFs.Infrastructure;

/// <summary>
/// Alguns nomes chegam do VSM com codigo de pagina web ("S&amp;amp;H Supply"). Corrige so o
/// que aparece na tela: o nome gravado e usado nas comparacoes continua o mesmo.
/// </summary>
public static class TextoExibicao
{
    public static string Limpar(string? texto)
    {
        if (string.IsNullOrEmpty(texto) || !texto.Contains('&'))
            return texto ?? string.Empty;

        return WebUtility.HtmlDecode(texto);
    }
}

public sealed class TextoExibicaoConverter : IValueConverter
{
    public object? Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is string texto ? TextoExibicao.Limpar(texto) : value;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
