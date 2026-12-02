namespace ConferenciaNFs.Models;

public sealed class PedidoCandidatoLinha
{
    public long NumPedido { get; set; }
    public int CodForn { get; set; }
    public DateTime? DataPedido { get; set; }
    public int CodProd { get; set; }
    public decimal QuantPed { get; set; }
    public decimal? QuantAtend { get; set; }
    public decimal ValorUnit { get; set; }
    public decimal PercDescForn { get; set; }
}
