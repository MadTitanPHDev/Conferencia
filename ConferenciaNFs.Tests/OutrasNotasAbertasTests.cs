using ConferenciaNFs.Infrastructure;
using ConferenciaNFs.Models;
using ConferenciaNFs.ViewModels;
using Xunit;

namespace ConferenciaNFs.Tests;

public class OutrasNotasAbertasTests
{
    private static readonly DateTime Hoje = new(2026, 12, 28);

    private static NotaAbertaProdutoVsm Nota(int cod, int dias, decimal qtd, int prod = 10)
        => new() { CodProd = prod, CodCompra = cod, NumNota = $"N{cod}", DataCompra = Hoje.AddDays(-dias), Quantidade = qtd, CnpjForn = "123" };

    [Fact]
    public void Limite_Aceita30DiasERecusa31()
    {
        var r = OutrasNotasAbertas.PorProduto([Nota(1, 30, 1, prod: 30), Nota(2, 31, 1, prod: 31)], 99, Hoje);
        Assert.True(r.ContainsKey(30));
        Assert.False(r.ContainsKey(31));
    }

    [Fact]
    public void IgnoraAPropriaNotaEOrdenaPelaEntrada()
    {
        var r = OutrasNotasAbertas.PorProduto([Nota(5, 0, 1), Nota(3, 11, 1), Nota(4, 13, 1)], 5, Hoje);
        Assert.Equal([4, 3], r[10].Select(n => n.CodCompra));
    }

    [Theory]
    [InlineData(0, "28/12")]
    [InlineData(7, "21/12")]
    [InlineData(8, "20/12 (8 dias)")]
    public void Data_MostraOsDiasSoQuandoPassaDe7(int dias, string esperado)
        => Assert.Equal(esperado, OutrasNotasAbertas.TextoData(Hoje.AddDays(-dias), Hoje));

    [Fact]
    public void Textos_SingularPluralEMuitasNotas()
    {
        Assert.Equal("Mais 1 em 1 nota", OutrasNotasAbertas.TextoTotal([Nota(1, 0, 1)]));
        NotaAbertaProdutoVsm[] tres = [Nota(1, 0, 1), Nota(2, 0, 2.5m), Nota(3, 0, 1)];
        Assert.Equal("Mais 4,5 em 3 notas", OutrasNotasAbertas.TextoTotal(tres));
        Assert.Equal("N1, N2 +1", OutrasNotasAbertas.TextoNumeros(tres));
        Assert.Equal(string.Empty, OutrasNotasAbertas.TextoResumo(0));
        Assert.StartsWith("1 produto desta nota", OutrasNotasAbertas.TextoResumo(1));
        Assert.StartsWith("4 produtos desta nota", OutrasNotasAbertas.TextoResumo(4));
    }

    [Theory]
    [InlineData(3, "5")]
    [InlineData(0, "2")]
    public void Linha_TotalSoSomaEstaNotaSeElaEstaEmAberto(int destaNota, string total)
    {
        var linha = new ItemNotaPrecoLinha(new ItemCompraVsm { CodProd = 10, QuantItemCompra = 3 });
        Assert.False(linha.TemOutrasNotas);

        linha.AplicarOutrasNotas(
            [Nota(1, 13, 1), Nota(2, 1, 1)],
            new OutraNotaDetalhe("99 (esta nota)", "F", "", "3", false),
            destaNota,
            Hoje);

        Assert.True(linha.TemOutrasNotas);
        Assert.Equal("Mais 2 em 2 notas", linha.OutrasTexto);
        Assert.Equal(total, linha.OutrasTotalTexto);
        Assert.Equal(3, linha.OutrasNotas.Count);
        Assert.True(linha.OutrasNotas[1].Antiga);
        Assert.False(linha.OutrasNotas[2].Antiga);
        Assert.Equal("123", linha.OutrasNotas[1].Fornecedor);
    }

    [Theory]
    [InlineData("A", true)]
    [InlineData(" a ", true)]
    [InlineData("F", false)]
    [InlineData("D", false)]
    [InlineData(null, false)]
    public void EmAberto_SoALetraA(string? status, bool esperado)
        => Assert.Equal(esperado, StatusCompraVsm.EstaAberta(status));
}
