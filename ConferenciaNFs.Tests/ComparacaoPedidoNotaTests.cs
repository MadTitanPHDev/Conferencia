using ConferenciaNFs.Infrastructure;
using ConferenciaNFs.Models;
using Xunit;

namespace ConferenciaNFs.Tests;

public class ComparacaoPedidoNotaTests
{
    [Fact]
    public void DescontoDaNota_Lognis_FechaEm44PorCento()
    {
        Assert.Equal(44m, ComparacaoPedidoNota.PercentualDesconto(187.19m, 82.36m));
    }

    [Fact]
    public void Exibir_ItemAtendido_MostraDescontoDaNota()
    {
        var tela = ComparacaoPedidoNota.Exibir(new ComparacaoProdutoPedido
        {
            CodProd = 159102,
            QtdNota = 1,
            ValorItem = 187.19m,
            DescontoNota = 82.36m,
            PrecoUnitarioNota = 104.83m,
            QtdAtendida = 1,
            QtdPedida = 1,
            PrecoUnitarioPedido = 104.83m,
            DescontoPedido = 0,
            TemPedidoNumero = 1
        });

        Assert.Equal("Atendido", tela.Situacao);
        Assert.Equal("1", tela.QtdNota);
        Assert.Equal("1", tela.QtdPedido);
        Assert.Equal("0", tela.DifQtd);
        Assert.Equal("44", tela.DescontoNota);
        Assert.Equal("0", tela.DescontoPedido);
        Assert.Equal("44", tela.DifDesconto);
        Assert.True(tela.DifDescontoAlerta);
        Assert.False(tela.DifQtdAlerta);
    }

    [Fact]
    public void Exibir_QuantidadeMaiorNaNota_FicaParcial()
    {
        var tela = ComparacaoPedidoNota.Exibir(new ComparacaoProdutoPedido
        {
            QtdNota = 2,
            ValorItem = 100,
            DescontoNota = 10,
            PrecoUnitarioNota = 45,
            QtdAtendida = 1,
            QtdPedida = 1,
            PrecoUnitarioPedido = 45,
            TemPedidoNumero = 1
        });

        Assert.Equal("Atendido parcialmente", tela.Situacao);
        Assert.Equal("10", tela.DescontoNota);
        Assert.True(tela.DifQtdAlerta);
    }

    [Fact]
    public void Exibir_SemPedido_AindaMostraDescontoDaNota()
    {
        var tela = ComparacaoPedidoNota.Exibir(new ComparacaoProdutoPedido
        {
            QtdNota = 1,
            ValorItem = 50,
            DescontoNota = 5,
            PrecoUnitarioNota = 45
        });

        Assert.Equal("Não solicitado", tela.Situacao);
        Assert.Equal("10", tela.DescontoNota);
        Assert.Equal("—", tela.DescontoPedido);
    }

    [Fact]
    public void Exibir_AtendidoVazio_UsaQuantidadePedida()
    {
        var tela = ComparacaoPedidoNota.Exibir(new ComparacaoProdutoPedido
        {
            QtdNota = 11,
            ValorItem = 11.15m,
            DescontoNota = 6.45m,
            PrecoUnitarioNota = 4.70m,
            QtdAtendida = 0,
            QtdPedida = 11,
            PrecoUnitarioPedido = 4.92m,
            TemPedidoNumero = 1,
            AtendidaInformada = false,
            NumerosPedido = "1258754"
        });

        Assert.Equal("11", tela.QtdPedido);
        Assert.Equal("0", tela.DifQtd);
        Assert.Equal("Atendido", tela.Situacao);
        Assert.Equal("Pedido 1258754", tela.Pedidos);
        Assert.False(tela.DifQtdAlerta);
    }

    [Fact]
    public void Cruzar_CobreComDoisPedidosEIgnoraOAntigo()
    {
        var nota = new[]
        {
            Item(20095, 11),
            Item(152593, 1)
        };
        var linhas = new List<PedidoCandidatoLinha>
        {
            Linha(1258754, 67, new DateTime(2026, 11, 26), 20095, 11, null, 4.92m),
            Linha(1258753, 67, new DateTime(2026, 11, 26), 152593, 1, null, 56m),
            Linha(1251890, 67, new DateTime(2026, 11, 19), 20095, 3, null, 4m)
        };

        var resultado = SelecaoPedidoNota.Cruzar(nota, linhas, codFornNota: 1019, new DateTime(2026, 11, 26));
        var porProduto = resultado.ToDictionary(r => r.CodProd);

        Assert.Equal("1258754", porProduto[20095].NumerosPedido);
        Assert.Equal(11, porProduto[20095].QtdPedida);
        Assert.False(porProduto[20095].AtendidaInformada);
        Assert.Equal(4.92m, porProduto[20095].PrecoUnitarioPedido);
        Assert.Equal("1258753", porProduto[152593].NumerosPedido);
        Assert.Equal("11", ComparacaoPedidoNota.Exibir(porProduto[20095]).QtdPedido);
    }

    [Fact]
    public void Cruzar_AtendidoPreenchido_NaoUsaAPedida()
    {
        var nota = new[] { Item(1710, 2) };
        var linhas = new List<PedidoCandidatoLinha>
        {
            Linha(1260377, 1019, new DateTime(2026, 11, 27), 1710, 2, 2, 7.26m)
        };

        var item = Assert.Single(SelecaoPedidoNota.Cruzar(nota, linhas, 1019, new DateTime(2026, 11, 26)));
        Assert.True(item.AtendidaInformada);
        Assert.Equal("2", ComparacaoPedidoNota.Exibir(item).QtdPedido);
        Assert.Equal("Pedido 1260377", ComparacaoPedidoNota.Exibir(item).Pedidos);
    }

    private static ComparacaoProdutoPedido Item(int codProd, decimal qtd) => new()
    {
        CodProd = codProd,
        QtdNota = qtd
    };

    private static PedidoCandidatoLinha Linha(
        long numero,
        int fornecedor,
        DateTime data,
        int codProd,
        decimal pedida,
        decimal? atendida,
        decimal preco) => new()
    {
        NumPedido = numero,
        CodForn = fornecedor,
        DataPedido = data,
        CodProd = codProd,
        QuantPed = pedida,
        QuantAtend = atendida,
        ValorUnit = preco
    };
}
