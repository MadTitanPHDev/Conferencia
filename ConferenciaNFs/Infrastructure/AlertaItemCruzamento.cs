using ConferenciaNFs.Models;

namespace ConferenciaNFs.Infrastructure;

public static class AlertaItemCruzamento
{
    /// <summary>
    /// O aviso na loja e na grade fica só enquanto a nota não foi conferida.
    /// Pendente é o branco da tela. Qualquer outra cor encerra o aviso.
    /// </summary>
    public static bool SemStatus(string? statusConferencia)
    {
        var status = (statusConferencia ?? string.Empty).Trim();
        return status.Length == 0
            || string.Equals(status, StatusConferenciaValues.Pendente, StringComparison.OrdinalIgnoreCase);
    }

    public static bool EanIgual(string? esquerda, string? direita)
    {
        var a = CmedTexto.NormalizarEan(esquerda);
        var b = CmedTexto.NormalizarEan(direita);
        if (a is null || b is null)
            return false;

        if (string.Equals(a, b, StringComparison.Ordinal))
            return true;

        var aCurto = a.TrimStart('0');
        var bCurto = b.TrimStart('0');
        return aCurto.Length >= 8
            && string.Equals(aCurto, bCurto, StringComparison.Ordinal);
    }

    public static IReadOnlyList<string> FormasDeBusca(IEnumerable<string> eans)
    {
        var formas = new HashSet<string>(StringComparer.Ordinal);
        foreach (var ean in eans)
        {
            var normal = CmedTexto.NormalizarEan(ean);
            if (normal is null)
                continue;

            formas.Add(normal);
            var semZero = normal.TrimStart('0');
            if (semZero.Length >= 8)
                formas.Add(semZero);
            if (normal.Length < 13)
                formas.Add(normal.PadLeft(13, '0'));
            else if (normal.Length < 14)
                formas.Add(normal.PadLeft(14, '0'));
        }

        return formas.ToList();
    }

    public static IReadOnlyList<AlertaItemDisparo> Novos(
        IReadOnlyList<AlertaItemVigiado> vigiados,
        IReadOnlyList<ItemVigiadoVsm> itens,
        IReadOnlyList<NotaPorCodCompra> notas,
        IReadOnlySet<(long AlertaId, long NotaId)> jaDisparados)
    {
        var ativos = vigiados.Where(v => v.Ativo && v.Id > 0).ToList();
        if (ativos.Count == 0 || itens.Count == 0 || notas.Count == 0)
            return [];

        var notasPorCompra = notas
            .Where(n => n.Id > 0 && n.CodCompra > 0)
            .GroupBy(n => n.CodCompra)
            .ToDictionary(g => g.Key, g => g.ToList());

        var novos = new List<AlertaItemDisparo>();
        var vistos = new HashSet<(long, long)>(jaDisparados);

        foreach (var item in itens)
        {
            if (!notasPorCompra.TryGetValue(item.CodCompra, out var daCompra))
                continue;

            foreach (var vigiado in ativos)
            {
                if (!EanIgual(item.BarrasEan, vigiado.Ean) && !EanIgual(item.BarrasEanTrib, vigiado.Ean))
                    continue;

                foreach (var nota in daCompra)
                {
                    if (!vistos.Add((vigiado.Id, nota.Id)))
                        continue;

                    novos.Add(new AlertaItemDisparo
                    {
                        AlertaId = vigiado.Id,
                        NotaFiscalId = nota.Id,
                        Ean = vigiado.Ean,
                        Motivo = vigiado.Motivo,
                        Nome = vigiado.Nome,
                        NomeProd = item.NomeProd?.Trim() ?? string.Empty,
                        NumNota = nota.NumNota,
                        ApelidoLoja = nota.ApelidoLoja,
                        Quantidade = item.Quantidade
                    });
                }
            }
        }

        return novos;
    }
}
