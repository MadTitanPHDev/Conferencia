namespace ConferenciaNFs.Models;

public static class MotivoAlertaItem
{
    public const string Destacavel = "Destacavel";
    public const string Cartelado = "Cartelado";
    public const string ValorAlto = "Valor alto";

    public static readonly IReadOnlyList<string> Todos = [Destacavel, Cartelado, ValorAlto];
}

public sealed class AlertaItemVigiado
{
    public long Id { get; set; }
    public string Ean { get; set; } = string.Empty;
    public string Nome { get; set; } = string.Empty;
    public string Motivo { get; set; } = MotivoAlertaItem.Destacavel;
    public bool Ativo { get; set; } = true;
}

public sealed class ItemVigiadoVsm
{
    public int CodCompra { get; set; }
    public string NomeProd { get; set; } = string.Empty;
    public decimal Quantidade { get; set; }
    public string BarrasEan { get; set; } = string.Empty;
    public string BarrasEanTrib { get; set; } = string.Empty;
}

public sealed class NotaPorCodCompra
{
    public long Id { get; set; }
    public int CodCompra { get; set; }
    public string NumNota { get; set; } = string.Empty;
    public string ApelidoLoja { get; set; } = string.Empty;
}

public sealed class AlertaItemDisparo
{
    public long Id { get; set; }
    public long AlertaId { get; set; }
    public long NotaFiscalId { get; set; }
    public string Ean { get; set; } = string.Empty;
    public string Motivo { get; set; } = string.Empty;
    public string Nome { get; set; } = string.Empty;
    public string NomeProd { get; set; } = string.Empty;
    public string NumNota { get; set; } = string.Empty;
    public string ApelidoLoja { get; set; } = string.Empty;
    public decimal Quantidade { get; set; }
    public string CriadoEm { get; set; } = string.Empty;

    public string Texto =>
        $"Nota {NumNota} · {ApelidoLoja} · {NomeExibicao} · {Motivo}";

    public string NomeExibicao =>
        string.IsNullOrWhiteSpace(Nome) ? NomeProd : Nome;
}
