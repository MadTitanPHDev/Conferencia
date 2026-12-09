namespace ConferenciaNFs.Infrastructure;

/// <summary>
/// Recorte visual da fila de devoluções pelo dia da conferência.
/// Não grava e não tira nota da fila. Pontas vazias, intervalo invertido
/// ou dia ilegível deixam a nota visível.
/// </summary>
public static class FiltroPeriodoDevolucao
{
    public static bool Inclui(string? diaConferencia, DateTime? inicio, DateTime? fim)
    {
        if (inicio is null || fim is null)
            return true;

        var de = inicio.Value.Date;
        var ate = fim.Value.Date;
        if (ate < de)
            return true;

        var dia = DataCompraParser.TentarConverter(diaConferencia);
        if (dia is null)
            return true;

        var data = dia.Value.Date;
        return data >= de && data <= ate;
    }
}
