using ConferenciaNFs.Infrastructure;
using ConferenciaNFs.Models;

namespace ConferenciaNFs.Data;

/// <summary>
/// Sync do dia: MySQL compras → Postgres NotasFiscais. Nao apaga notas.
/// </summary>
public sealed class VsmSyncService
{
    private readonly NotaFiscalRepository _repository;
    private readonly VsmComprasReader _reader;

    public VsmSyncService(NotaFiscalRepository repository, VsmComprasReader reader)
    {
        _repository = repository;
        _reader = reader;
    }

    public VsmComprasReader Reader => _reader;

    public async Task<VsmSyncResult> SincronizarDiaAsync(
        DateTime dataCompra,
        CancellationToken cancellationToken = default)
    {
        var compras = await _reader.ListarPorDataCompraAsync(dataCompra, cancellationToken);
        var dia = DataCompraParser.Formatar(dataCompra);
        var resultado = await _repository.SincronizarComprasVsmAsync(compras, dia, cancellationToken);
        await _repository.ReconciliarFilaDevolucoesAsync(cancellationToken);
        resultado.AlertasItem.AddRange(await DetectarAlertasItemAsync(compras, cancellationToken));
        return resultado;
    }

    /// <summary>
    /// Le o intervalo inteiro do VSM numa consulta so e grava dia a dia: o upsert exige um
    /// unico DiaConferencia por chamada, entao cada nota continua no dia em que entrou.
    /// </summary>
    public async Task<VsmSyncResult> SincronizarIntervaloAsync(
        DateTime inicio,
        DateTime fim,
        CancellationToken cancellationToken = default,
        IProgress<VsmSyncProgress>? progress = null)
    {
        var dias = DataCompraParser.EnumerarDias(inicio, fim).ToList();
        var totalEtapas = Math.Max(2, dias.Count + 2);

        progress?.Report(new VsmSyncProgress
        {
            Etapa = 0,
            Total = totalEtapas,
            Texto = "Lendo compras no VSM..."
        });

        var compras = await _reader.ListarPorIntervaloDataCompraAsync(inicio, fim, cancellationToken);

        var porDia = compras
            .Where(c => c.DataCompra.HasValue)
            .GroupBy(c => c.DataCompra!.Value.Date)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<CompraVsm>)g.ToList());

        var total = new VsmSyncResult();
        var indice = 0;

        foreach (var dia in dias)
        {
            cancellationToken.ThrowIfCancellationRequested();
            indice++;

            progress?.Report(new VsmSyncProgress
            {
                Etapa = indice,
                Total = totalEtapas,
                Texto = $"Gravando {DataCompraParser.Formatar(dia)} ({indice}/{dias.Count})..."
            });

            if (!porDia.TryGetValue(dia.Date, out var comprasDoDia))
                comprasDoDia = [];

            var parcial = await _repository.SincronizarComprasVsmAsync(
                comprasDoDia,
                DataCompraParser.Formatar(dia),
                cancellationToken);

            total.Lidas += parcial.Lidas;
            total.Inseridas += parcial.Inseridas;
            total.Atualizadas += parcial.Atualizadas;
            total.Ignoradas += parcial.Ignoradas;
            total.Relocadas += parcial.Relocadas;
        }

        progress?.Report(new VsmSyncProgress
        {
            Etapa = totalEtapas - 1,
            Total = totalEtapas,
            Texto = "Reconciliando fila de devoluções..."
        });

        await _repository.ReconciliarFilaDevolucoesAsync(cancellationToken);
        total.AlertasItem.AddRange(await DetectarAlertasItemAsync(compras, cancellationToken));

        progress?.Report(new VsmSyncProgress
        {
            Etapa = totalEtapas,
            Total = totalEtapas,
            Texto = "Sincronização concluída."
        });

        return total;
    }

    private async Task<IReadOnlyList<AlertaItemDisparo>> DetectarAlertasItemAsync(
        IReadOnlyList<CompraVsm> compras,
        CancellationToken cancellationToken)
    {
        try
        {
            var vigiados = await _repository.ListarAlertasItemAsync(somenteAtivos: true, cancellationToken);
            if (vigiados.Count == 0)
                return [];

            var codigos = compras.Select(c => c.CodCompra).Where(c => c > 0).Distinct().ToArray();
            if (codigos.Length == 0)
                return [];

            var eans = AlertaItemCruzamento.FormasDeBusca(vigiados.Select(v => v.Ean));
            var itens = await _reader.ListarItensVigiadosAsync(codigos, eans, cancellationToken);
            if (itens.Count == 0)
                return [];

            var notas = await _repository.ListarNotasPorCodCompraAsync(codigos, cancellationToken);
            var jaDisparados = await _repository.ListarDisparosExistentesAsync(
                vigiados.Select(v => v.Id).ToArray(),
                notas.Select(n => n.Id).ToArray(),
                cancellationToken);
            var novos = AlertaItemCruzamento.Novos(vigiados, itens, notas, jaDisparados);
            return await _repository.InserirDisparosAlertaItemAsync(novos, cancellationToken);
        }
        catch
        {
            return [];
        }
    }
}
