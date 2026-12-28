namespace ConferenciaNFs.Models;

/// <summary>
/// Quantidade de um produto em outra nota em aberto da mesma loja (MySQL myouro.compras).
/// Somente leitura.
/// </summary>
public sealed class NotaAbertaProdutoVsm
{
    public int CodProd { get; set; }
    public int CodCompra { get; set; }
    public string NumNota { get; set; } = string.Empty;
    public string CnpjForn { get; set; } = string.Empty;
    public DateTime DataCompra { get; set; }
    public decimal Quantidade { get; set; }

    /// <summary>Vem da nota no app: o acesso ao VSM não lê o cadastro de fornecedores.</summary>
    public string NomeForn { get; set; } = string.Empty;
}

/// <summary>Uma linha do quadro de detalhes do produto.</summary>
public sealed record OutraNotaDetalhe(string Nota, string Fornecedor, string Entrada, string Quantidade, bool Antiga);
