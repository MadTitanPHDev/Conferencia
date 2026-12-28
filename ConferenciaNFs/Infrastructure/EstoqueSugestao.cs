using System.Globalization;
using ConferenciaNFs.Models;

namespace ConferenciaNFs.Infrastructure;

/// <summary>Regras do estoque mostrado nos itens da nota.</summary>
public static class EstoqueSugestao
{
    /// <summary>Acima disso a data aparece como antiga.</summary>
    public const int DiasRecente = 7;

    /// <summary>Saldos mais velhos que isso não são mostrados.</summary>
    public const int DiasLimite = 30;

    public const string SemRegistro = "sem registro";
    public const string Traco = "—";

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>
    /// Fica com o saldo mais novo de cada produto, sempre anterior à entrada da nota:
    /// depois dela o saldo já pode incluir o que a própria nota trouxe.
    /// </summary>
    public static IReadOnlyDictionary<int, EstoqueSugestaoVsm> MaisRecentes(
        IEnumerable<EstoqueSugestaoVsm> linhas,
        DateTime entrada)
        => linhas
            .Where(l => l.DataSugestao < entrada && Dias(l.DataSugestao, entrada) <= DiasLimite)
            .GroupBy(l => l.CodProd)
            .ToDictionary(
                g => g.Key,
                g => g.OrderByDescending(l => l.DataSugestao).ThenByDescending(l => l.IdItem).First());

    public static int Dias(DateTime dataSugestao, DateTime entrada)
        => (entrada.Date - dataSugestao.Date).Days;

    public static bool EhAntigo(DateTime dataSugestao, DateTime entrada)
        => Dias(dataSugestao, entrada) > DiasRecente;

    public static string TextoData(DateTime dataSugestao, DateTime entrada)
    {
        var data = dataSugestao.ToString("dd/MM", CultureInfo.InvariantCulture);
        return EhAntigo(dataSugestao, entrada)
            ? $"{data} ({Dias(dataSugestao, entrada)} dias)"
            : data;
    }

    public static string TextoQuantidade(decimal valor) => valor.ToString("0.###", PtBr);
}
