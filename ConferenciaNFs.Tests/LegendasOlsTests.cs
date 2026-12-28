using ConferenciaNFs.Infrastructure;
using Xunit;

namespace ConferenciaNFs.Tests;

public class LegendasOlsTests
{
    [Theory]
    [InlineData("Luara", 1, 13)]
    [InlineData("Maju", 14, 26)]
    [InlineData("Maria", 27, 38)]
    public void LojasPerfumaria_FicamEmOrdemDeNumero(string pessoa, int primeira, int ultima)
    {
        var coluna = LegendasOls.LojasPerfumaria.Colunas.Single(c => c.Pessoa == pessoa);

        Assert.Equal(
            Enumerable.Range(primeira, ultima - primeira + 1),
            coluna.Itens.Select(i => int.Parse(i.Split(' ')[0])));
    }

    [Fact]
    public void LojasPerfumaria_UsamONumeroDaTelaDoVsm_NaoOCodLoja()
    {
        var luara = LegendasOls.LojasPerfumaria.Colunas.Single(c => c.Pessoa == "Luara");

        Assert.Equal(
            ["1 Barao", "2 Velasques", "3 Cohab", "4 Regente", "5 Rancharia", "6 Martinopolis"],
            luara.Itens.Take(6));
    }
}
