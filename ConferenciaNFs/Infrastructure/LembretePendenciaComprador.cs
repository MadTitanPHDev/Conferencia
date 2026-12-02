using ConferenciaNFs.Models;

namespace ConferenciaNFs.Infrastructure;

/// <summary>
/// Lembrete das pendências que continuam abertas para quem usa este PC.
/// A primeira vez espera 2 horas depois da abertura. Depois, 2 horas desde o último aviso.
/// </summary>
public static class LembretePendenciaComprador
{
    public static readonly TimeSpan Intervalo = TimeSpan.FromHours(2);

    public static bool DeveLembrar(DateTime agora, DateTime? ultimoLembrete, DateTime abertura)
    {
        var referencia = ultimoLembrete ?? abertura;
        return agora - referencia >= Intervalo;
    }

    public static string Texto(PendenciaAviso aviso, DateTime hoje)
    {
        var nota = $"Nota {aviso.NumNota} · {aviso.ApelidoLoja}";
        var prazo = TextoPrazo(aviso, hoje);
        return prazo.Length == 0 ? nota : $"{nota} · {prazo}";
    }

    public static string TextoPrazo(PendenciaAviso aviso, DateTime hoje)
    {
        if (!aviso.RastrearPrazo)
            return string.Empty;

        var emissao = DataCompraParser.TentarConverter(aviso.DataEmissao);
        if (aviso.PrazoDevolucaoDias is not int dias || emissao is null)
            return "prazo nao configurado";

        var restantes = (emissao.Value.Date.AddDays(dias) - hoje.Date).Days;
        if (restantes < 0)
            return $"vencida ha {Math.Abs(restantes)} dia(s)";
        if (restantes == 0)
            return "vence hoje";
        return $"vence em {restantes} dia(s)";
    }
}
