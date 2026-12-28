using ConferenciaNFs.Infrastructure;
using ConferenciaNFs.Models;
using ConferenciaNFs.ViewModels;
using Xunit;

namespace ConferenciaNFs.Tests;

public class PedidosCompradoresTests
{
    private static readonly DateTime Dia = new(2026, 12, 23);

    private static PedidoItemVsm Pedido(int id, string status, int loja = 1, int produto = 10, int dia = 0, string motivo = "", string ean = "789")
        => new()
        {
            IdPedido = id, Status = status, CodLoja = loja, CodProd = produto, Data = Dia.AddDays(dia),
            Hora = TimeSpan.FromHours(10), Mensagem = motivo, Ean = ean, Quantidade = 2, Atendida = status == "F" ? 2 : null
        };

    private static NotaProdutoVsm Nota(int emissao, int loja = 1, int produto = 10, int cod = 1)
        => new() { CodCompra = cod, CodLoja = loja, CodProd = produto, DataEmissao = Dia.AddDays(emissao), DataCompra = Dia.AddDays(emissao + 1) };

    private static DepoisDoPedido Depois(CasoPedido caso, PedidoItemVsm[] atendidos, NotaProdutoVsm[] notas)
        => PedidosCompradores.Depois(caso, atendidos.ToLookup(a => a.Chave), notas.ToLookup(n => n.Chave));

    [Fact]
    public void Agrupar_JuntaRecusasDoMesmoProdutoNaLoja_ESeparaLojas()
    {
        var casos = PedidosCompradores.Agrupar(
            [Pedido(3, "X", motivo: "NOVO"), Pedido(1, "X", motivo: "ANTIGO"), Pedido(2, "X", loja: 2), Pedido(4, "F")],
            FiltroPedidos.Recusados,
            loja => loja);

        Assert.Equal(2, casos.Count);
        Assert.Equal(2, casos[0].Pedidos.Count);
        Assert.Equal("NOVO", PedidosCompradores.TextoRetorno(casos[0].Ultimo));
        Assert.Equal((2, 10), casos[1].Chave);
    }

    [Fact]
    public void Agrupar_Todos_NaoFiltraStatus()
        => Assert.Equal(3, PedidosCompradores.Agrupar([Pedido(1, "X"), Pedido(2, "A"), Pedido(3, "F")], FiltroPedidos.Todos, loja => loja)[0].Pedidos.Count);

    [Fact]
    public void Agrupar_SegueONumeroDaEquipe_NaoOCodLoja()
    {
        var numeros = PedidosCompradores.NumerosDasLojas(LojaVsmMapSeed.Lojas, LojaOrdemSeed.LojasPadrao);
        var casos = PedidosCompradores.Agrupar(
            Enumerable.Range(1, 6).Select(loja => Pedido(loja, "X", loja: loja)),
            FiltroPedidos.Recusados,
            loja => numeros[loja]);

        // CODLOJA: 1 Barao, 3 Velasques, 4 Cohab, 5 Regente, 2 Rancharia, 6 Martinopolis.
        Assert.Equal([1, 3, 4, 5, 2, 6], casos.Select(c => c.Chave.Loja));
        Assert.Equal(LojaVsmMapSeed.Lojas.Count, numeros.Count);
    }

    [Fact]
    public void Depois_SoContaPedidoAtendidoMaisNovo_DaMesmaLoja()
    {
        var caso = new CasoPedido([Pedido(5, "X")]);

        Assert.False(Depois(caso, [Pedido(4, "F"), Pedido(6, "F", loja: 2)], []).TemSolucao);
        Assert.Equal(6, Depois(caso, [Pedido(7, "F"), Pedido(6, "F")], []).Atendido!.IdPedido);
    }

    [Fact]
    public void Depois_SoContaNotaEmitidaDoDiaDoPedidoEmDiante()
    {
        var caso = new CasoPedido([Pedido(5, "X")]);

        Assert.False(Depois(caso, [], [Nota(-1), Nota(0, loja: 2)]).TemSolucao);
        Assert.Equal(8, Depois(caso, [], [Nota(2, cod: 9), Nota(0, cod: 8)]).Nota!.CodCompra);
    }

    [Theory]
    [InlineData("1", 2)]        // número do pedido: mantém os dois pedidos do produto na loja
    [InlineData("10", 3)]       // código do produto
    [InlineData("0789", 3)]     // EAN com zero à esquerda
    [InlineData("gel oni", 3)]  // nome, palavras em qualquer ordem
    [InlineData("nada", 0)]
    [InlineData("  ", 4)]
    public void Procurar(string texto, int esperado)
    {
        PedidoItemVsm[] itens = [Pedido(1, "X"), Pedido(2, "F"), Pedido(3, "A", loja: 2), Pedido(4, "A", produto: 11, ean: "555")];
        var nomes = new Dictionary<int, string> { [10] = "ONICUT GEL 5ML", [11] = "LABIRIN" };

        Assert.Equal(esperado, PedidosCompradores.Procurar(itens, texto, nomes).Count);
    }

    [Fact]
    public void SugestoesDosPedidos_PegaAUltimaAntesDeCadaPedido_AteSeteDias()
    {
        SugestaoItemVsm Sugestao(int id, double dias) => new() { IdItem = id, Data = Dia.AddDays(dias) };
        SugestaoItemVsm[] sugestoes = [Sugestao(1, -8), Sugestao(2, -3), Sugestao(3, -1), Sugestao(4, 5)];

        Assert.Equal([3], PedidosCompradores.SugestoesDosPedidos([Pedido(1, "X"), Pedido(2, "X")], sugestoes).Select(s => s.IdItem));
        Assert.Empty(PedidosCompradores.SugestoesDosPedidos([Pedido(1, "X")], [Sugestao(1, -8), Sugestao(4, 5)]));
    }

    [Theory]
    [InlineData("X", "FALTA", "FALTA")]
    [InlineData("X", " ", "Recusado sem motivo")]
    [InlineData("A", "", "Sem retorno")]
    [InlineData("F", "ACEITO", "Atendido 2 de 2")]
    [InlineData("Z", "", "Z")]
    public void TextoRetorno(string status, string motivo, string esperado)
        => Assert.Equal(esperado, PedidosCompradores.TextoRetorno(Pedido(1, status, motivo: motivo)));

    [Theory]
    [InlineData("143149", true)]
    [InlineData("78912345", false)]
    [InlineData("12a", false)]
    [InlineData("", false)]
    public void EhCodigoProduto(string texto, bool esperado) => Assert.Equal(esperado, PedidosCompradores.EhCodigoProduto(texto));

    [Theory]
    [InlineData("S", "Automático")]
    [InlineData("M", "Manual")]
    [InlineData("E", "E")]
    public void TextoOrigem(string tipo, string esperado) => Assert.Equal(esperado, PedidosCompradores.TextoOrigem(tipo));

    [Fact]
    public void ErroPeriodo_LimitaADuracaoEAOrdem()
    {
        Assert.Null(CompradoresViewModel.ErroPeriodo(Dia, Dia));
        Assert.Null(CompradoresViewModel.ErroPeriodo(Dia, Dia.AddDays(PedidosCompradores.DiasMaximo - 1)));
        Assert.NotNull(CompradoresViewModel.ErroPeriodo(Dia, Dia.AddDays(PedidosCompradores.DiasMaximo)));
        Assert.NotNull(CompradoresViewModel.ErroPeriodo(Dia, Dia.AddDays(-1)));
        Assert.NotNull(CompradoresViewModel.ErroPeriodo(null, Dia));
    }
}
