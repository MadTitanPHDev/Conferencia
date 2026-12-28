namespace ConferenciaNFs.Models;

/// <summary>Item de um pedido de compra no VSM, com o retorno do fornecedor.</summary>
public sealed class PedidoItemVsm
{
    public int IdPedido { get; set; }
    public int CodLoja { get; set; }
    public int CodForn { get; set; }
    public DateTime Data { get; set; }
    public TimeSpan Hora { get; set; }
    public DateTime? DataRetorno { get; set; }
    public TimeSpan? HoraRetorno { get; set; }
    public int CodProd { get; set; }
    public decimal Quantidade { get; set; }
    public decimal? Atendida { get; set; }
    public string Status { get; set; } = string.Empty;
    public string Mensagem { get; set; } = string.Empty;
    public decimal Valor { get; set; }
    public string Ean { get; set; } = string.Empty;

    public DateTime Momento => Data.Date + Hora;
    public (int Loja, int Produto) Chave => (CodLoja, CodProd);
}

/// <summary>Nota de compra que trouxe um produto para uma loja.</summary>
public sealed class NotaProdutoVsm
{
    public int CodCompra { get; set; }
    public int CodLoja { get; set; }
    public int CodProd { get; set; }
    public string NumNota { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string Reaberta { get; set; } = string.Empty;
    public DateTime DataEmissao { get; set; }
    public DateTime DataCompra { get; set; }
    public decimal Quantidade { get; set; }

    public (int Loja, int Produto) Chave => (CodLoja, CodProd);
}

/// <summary>Item de uma sugestão de compra do VSM.</summary>
public sealed class SugestaoItemVsm
{
    public int IdItem { get; set; }
    public int CodLoja { get; set; }
    public int CodProd { get; set; }
    public DateTime Data { get; set; }
    public string Nome { get; set; } = string.Empty;
    public decimal Estoque { get; set; }
    public decimal Minimo { get; set; }
    public decimal Maximo { get; set; }
    public decimal Sugerido { get; set; }
    public decimal Preco { get; set; }
    public string Comprar { get; set; } = string.Empty;
    public string Tipo { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public DateTime? DataExclusao { get; set; }

    public (int Loja, int Produto) Chave => (CodLoja, CodProd);
}
