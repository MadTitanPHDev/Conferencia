using System.Globalization;
using ConferenciaNFs.Models;

namespace ConferenciaNFs.Infrastructure;

/// <summary>Regras do aviso de produto repetido em outras notas em aberto da loja.</summary>
public static class OutrasNotasAbertas
{
    /// <summary>Entrada mais velha que isso é tratada como nota esquecida e não conta.</summary>
    public const int DiasLimite = 30;

    /// <summary>Acima disso a data de entrada aparece como antiga.</summary>
    public const int DiasRecente = 7;

    /// <summary>compras.IDTIPOOPERACAO das compras de consumo (combustível, taxa de entrega).</summary>
    public const int OperacaoConsumo = 29;

    private const int NumerosNaCelula = 2;

    /// <summary>Agrupa por produto, com as notas da entrada mais antiga para a mais nova.</summary>
    public static IReadOnlyDictionary<int, IReadOnlyList<NotaAbertaProdutoVsm>> PorProduto(
        IEnumerable<NotaAbertaProdutoVsm> linhas,
        int codCompraAtual,
        DateTime hoje)
        => linhas
            .Where(l => l.CodCompra != codCompraAtual && Dias(l.DataCompra, hoje) <= DiasLimite)
            .GroupBy(l => l.CodProd)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<NotaAbertaProdutoVsm>)g
                    .OrderBy(l => l.DataCompra)
                    .ThenBy(l => l.CodCompra)
                    .ToList());

    public static int Dias(DateTime dataCompra, DateTime hoje) => (hoje.Date - dataCompra.Date).Days;

    public static bool EhAntiga(DateTime dataCompra, DateTime hoje) => Dias(dataCompra, hoje) > DiasRecente;

    public static string TextoData(DateTime dataCompra, DateTime hoje)
    {
        var data = dataCompra.ToString("dd/MM", CultureInfo.InvariantCulture);
        return EhAntiga(dataCompra, hoje) ? $"{data} ({Dias(dataCompra, hoje)} dias)" : data;
    }

    public static string TextoTotal(IReadOnlyList<NotaAbertaProdutoVsm> outras)
    {
        if (outras.Count == 0)
            return string.Empty;

        var quantidade = EstoqueSugestao.TextoQuantidade(outras.Sum(o => o.Quantidade));
        return $"Mais {quantidade} em {outras.Count} {(outras.Count == 1 ? "nota" : "notas")}";
    }

    public static string TextoNumeros(IReadOnlyList<NotaAbertaProdutoVsm> outras)
    {
        var numeros = string.Join(", ", outras.Take(NumerosNaCelula).Select(o => o.NumNota));
        return outras.Count > NumerosNaCelula ? $"{numeros} +{outras.Count - NumerosNaCelula}" : numeros;
    }

    public static string TextoResumo(int produtos) => produtos switch
    {
        0 => string.Empty,
        1 => "1 produto desta nota também está em outra nota em aberto desta loja.",
        _ => $"{produtos} produtos desta nota também estão em outras notas em aberto desta loja."
    };
}
