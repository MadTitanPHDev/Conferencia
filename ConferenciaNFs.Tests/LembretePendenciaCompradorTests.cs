using ConferenciaNFs.Infrastructure;
using ConferenciaNFs.Models;
using Xunit;

namespace ConferenciaNFs.Tests;

public class LembretePendenciaCompradorTests
{
    private static readonly DateTime Abertura = new(2026, 12, 1, 8, 0, 0);

    [Fact]
    public void DeveLembrar_PrimeiraAberturaEsperaDuasHoras()
    {
        Assert.False(LembretePendenciaComprador.DeveLembrar(Abertura.AddHours(1), null, Abertura));
        Assert.True(LembretePendenciaComprador.DeveLembrar(Abertura.AddHours(2), null, Abertura));
    }

    [Fact]
    public void DeveLembrar_RepeteDuasHorasDepoisDoUltimo()
    {
        var ultimo = Abertura.AddHours(3);
        Assert.False(LembretePendenciaComprador.DeveLembrar(ultimo.AddHours(1), ultimo, Abertura));
        Assert.True(LembretePendenciaComprador.DeveLembrar(ultimo.AddHours(2), ultimo, Abertura));
    }

    [Fact]
    public void Texto_SemRastreioNaoMostraPrazo()
    {
        var texto = LembretePendenciaComprador.Texto(
            new PendenciaAviso { NumNota = "31222", ApelidoLoja = "MANOEL GOU" },
            new DateTime(2026, 12, 1));

        Assert.Equal("Nota 31222 · MANOEL GOU", texto);
    }

    [Fact]
    public void Texto_RastreadoMostraDiasQueFaltam()
    {
        var texto = LembretePendenciaComprador.Texto(
            new PendenciaAviso
            {
                NumNota = "807574",
                ApelidoLoja = "PEREIRA BA",
                DataEmissao = "26/11/2026",
                RastrearPrazo = true,
                PrazoDevolucaoDias = 10
            },
            new DateTime(2026, 12, 1));

        Assert.Equal("Nota 807574 · PEREIRA BA · vence em 5 dia(s)", texto);
    }

    [Fact]
    public void Texto_PrazoVencidoENoDia()
    {
        var vencida = LembretePendenciaComprador.TextoPrazo(
            new PendenciaAviso
            {
                DataEmissao = "01/11/2026",
                RastrearPrazo = true,
                PrazoDevolucaoDias = 10
            },
            new DateTime(2026, 12, 1));
        var hoje = LembretePendenciaComprador.TextoPrazo(
            new PendenciaAviso
            {
                DataEmissao = "01/11/2026",
                RastrearPrazo = true,
                PrazoDevolucaoDias = 30
            },
            new DateTime(2026, 12, 1));

        Assert.Equal("vencida ha 20 dia(s)", vencida);
        Assert.Equal("vence hoje", hoje);
    }
}
