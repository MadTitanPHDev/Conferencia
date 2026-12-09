using ConferenciaNFs.Infrastructure;
using Xunit;

namespace ConferenciaNFs.Tests;

public class FiltroPeriodoDevolucaoTests
{
    [Fact]
    public void PontasVazias_MantemANota()
    {
        Assert.True(FiltroPeriodoDevolucao.Inclui("01/11/2026", null, null));
        Assert.True(FiltroPeriodoDevolucao.Inclui("01/11/2026", new DateTime(2026, 11, 1), null));
        Assert.True(FiltroPeriodoDevolucao.Inclui("01/11/2026", null, new DateTime(2026, 11, 30)));
    }

    [Fact]
    public void Intervalo_IncluiAsPontasEExcluiFora()
    {
        var inicio = new DateTime(2026, 11, 1);
        var fim = new DateTime(2026, 11, 30);

        Assert.True(FiltroPeriodoDevolucao.Inclui("01/11/2026", inicio, fim));
        Assert.True(FiltroPeriodoDevolucao.Inclui("15/11/2026", inicio, fim));
        Assert.True(FiltroPeriodoDevolucao.Inclui("30/11/2026", inicio, fim));
        Assert.False(FiltroPeriodoDevolucao.Inclui("31/10/2026", inicio, fim));
        Assert.False(FiltroPeriodoDevolucao.Inclui("01/12/2026", inicio, fim));
    }

    [Fact]
    public void IntervaloInvertidoOuDiaIlegivel_MantemANota()
    {
        Assert.True(FiltroPeriodoDevolucao.Inclui(
            "01/11/2026",
            new DateTime(2026, 11, 30),
            new DateTime(2026, 11, 1)));
        Assert.True(FiltroPeriodoDevolucao.Inclui("", new DateTime(2026, 11, 1), new DateTime(2026, 11, 30)));
        Assert.True(FiltroPeriodoDevolucao.Inclui("sem-data", new DateTime(2026, 11, 1), new DateTime(2026, 11, 30)));
    }
}
