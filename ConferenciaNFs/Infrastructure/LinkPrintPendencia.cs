namespace ConferenciaNFs.Infrastructure;

/// <summary>
/// Link colado do Lightshot no envio da divergência. A resposta só mostra o que foi gravado.
/// </summary>
public static class LinkPrintPendencia
{
    public static string? Validar(string? link)
    {
        var texto = (link ?? string.Empty).Trim();
        if (texto.Length == 0)
            return "Cole o link do print.";

        if (!Uri.TryCreate(texto, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            return "O link do print precisa comecar com http:// ou https://.";

        return null;
    }
}
