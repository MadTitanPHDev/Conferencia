using ConferenciaNFs.Infrastructure;
using ConferenciaNFs.Models;
using ConferenciaNFs.ViewModels;
using Xunit;

namespace ConferenciaNFs.Tests;

public class EstoqueSugestaoTests
{
    private static readonly DateTime Entrada = new(2026, 12, 28, 11, 36, 15);

    private static EstoqueSugestaoVsm Saldo(DateTime data, decimal estoque, long id = 1, int prod = 10)
        => new() { CodProd = prod, DataSugestao = data, IdItem = id, Estoque = estoque, Minimo = 2, Maximo = 4 };

    [Fact]
    public void UsaOSaldoMaisNovoAntesDaEntrada()
    {
        var r = EstoqueSugestao.MaisRecentes(
        [
            Saldo(Entrada.AddDays(-5), 3),
            Saldo(Entrada.AddMinutes(-1), 7),
            Saldo(Entrada, 50),
            Saldo(Entrada.AddHours(1), 99)
        ], Entrada);

        Assert.Equal(7, r[10].Estoque);
    }

    [Fact]
    public void MesmaHora_FicaComOUltimoItemGravado()
    {
        var data = Entrada.AddDays(-1);
        var r = EstoqueSugestao.MaisRecentes([Saldo(data, 5, id: 9), Saldo(data, 1, id: 2)], Entrada);
        Assert.Equal(5, r[10].Estoque);
    }

    [Fact]
    public void Limite_Aceita30DiasERecusa31()
    {
        var r = EstoqueSugestao.MaisRecentes(
            [Saldo(Entrada.AddDays(-30), 1, prod: 30), Saldo(Entrada.AddDays(-31), 1, prod: 31)], Entrada);
        Assert.True(r.ContainsKey(30));
        Assert.False(r.ContainsKey(31));
    }

    [Theory]
    [InlineData(0, "28/12")]
    [InlineData(7, "21/12")]
    [InlineData(8, "20/12 (8 dias)")]
    [InlineData(27, "01/12 (27 dias)")]
    public void Data_MostraOsDiasSoQuandoPassaDe7(int dias, string esperado)
        => Assert.Equal(esperado, EstoqueSugestao.TextoData(Entrada.AddDays(-dias), Entrada));

    [Fact]
    public void Linha_MostraSaldoNegativoEAntigo()
    {
        var linha = new ItemNotaPrecoLinha(new ItemCompraVsm { CodProd = 10 });
        Assert.Equal(string.Empty, linha.EstoqueTexto);

        linha.AplicarEstoque(Saldo(Entrada.AddDays(-11), -1), Entrada);

        Assert.Equal("-1", linha.EstoqueTexto);
        Assert.Equal("17/12 (11 dias)", linha.EstoqueDataTexto);
        Assert.Equal("2", linha.EstoqueMinTexto);
        Assert.Equal("4", linha.EstoqueMaxTexto);
        Assert.True(linha.EstoqueNegativo);
        Assert.True(linha.EstoqueAntigo);
    }

    [Fact]
    public void Linha_SemSaldo_MostraSemRegistro()
    {
        var linha = new ItemNotaPrecoLinha(new ItemCompraVsm { CodProd = 10 });
        linha.AplicarEstoque(null, Entrada);

        Assert.Equal("—", linha.EstoqueTexto);
        Assert.Equal("sem registro", linha.EstoqueDataTexto);
        Assert.False(linha.EstoqueNegativo);
        Assert.True(linha.EstoqueSemRegistro);
    }
}
