namespace ConferenciaNFs.Models;

/// <summary>
/// Saldo de um produto na loja no momento em que uma sugestão de compra foi gerada
/// (MySQL myouro.sugestaoitens). Somente leitura. Não é o saldo de agora.
/// </summary>
public sealed class EstoqueSugestaoVsm
{
    public int CodProd { get; set; }
    public DateTime DataSugestao { get; set; }
    public long IdItem { get; set; }
    public decimal Estoque { get; set; }
    public decimal Minimo { get; set; }
    public decimal Maximo { get; set; }
}

/// <summary>Entrada da nota no VSM e os saldos lidos antes dela.</summary>
public sealed record EstoqueDaNota(DateTime Entrada, IReadOnlyDictionary<int, EstoqueSugestaoVsm> PorProduto);
