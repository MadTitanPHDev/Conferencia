using ConferenciaNFs.Infrastructure;
using ConferenciaNFs.Models;
using Xunit;

namespace ConferenciaNFs.Tests;

public class AlertaItemCruzamentoTests
{
    [Fact]
    public void Novos_ListaVaziaNaoGeraAviso()
    {
        var achados = AlertaItemCruzamento.Novos(
            [],
            [Item(10, "7891234567890")],
            [Nota(1, 10)],
            new HashSet<(long, long)>());

        Assert.Empty(achados);
    }

    [Fact]
    public void Novos_AvisaANotaENaoRepete()
    {
        var vigiado = new AlertaItemVigiado
        {
            Id = 7,
            Ean = "07891234567890",
            Nome = "Produto teste",
            Motivo = MotivoAlertaItem.Destacavel,
            Ativo = true
        };
        var item = Item(10, "7891234567890");
        var nota = Nota(4, 10);

        var primeiro = AlertaItemCruzamento.Novos(
            [vigiado],
            [item],
            [nota],
            new HashSet<(long, long)>());
        var unico = Assert.Single(primeiro);
        Assert.Equal(4, unico.NotaFiscalId);
        Assert.Equal("Destacavel", unico.Motivo);
        Assert.Equal("Loja 1", unico.ApelidoLoja);

        var deNovo = AlertaItemCruzamento.Novos(
            [vigiado],
            [item],
            [nota],
            new HashSet<(long, long)> { (7, 4) });
        Assert.Empty(deNovo);
    }

    [Fact]
    public void EanIgual_IgnoraZeroAEsquerda()
    {
        Assert.True(AlertaItemCruzamento.EanIgual("07891234567890", "7891234567890"));
        Assert.False(AlertaItemCruzamento.EanIgual("123", "7891234567890"));
    }

    private static ItemVigiadoVsm Item(int codCompra, string ean) => new()
    {
        CodCompra = codCompra,
        BarrasEan = ean,
        NomeProd = "Na nota",
        Quantidade = 2
    };

    private static NotaPorCodCompra Nota(long id, int codCompra) => new()
    {
        Id = id,
        CodCompra = codCompra,
        NumNota = "100",
        ApelidoLoja = "Loja 1"
    };
}
