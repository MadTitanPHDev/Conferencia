using System.Globalization;
using System.Windows;
using ConferenciaNFs.Infrastructure;
using Xunit;

namespace ConferenciaNFs.Tests;

public class JanelaResponsivaTests
{
    private static readonly Rect Tela = new(0, 0, 1366, 728);

    [Fact]
    public void Encaixar_JanelaMaiorQueATela_Encolhe()
        => Assert.Equal(Tela, JanelaResponsiva.Encaixar(new Rect(-37, -46, 1440, 820), Tela));

    [Fact]
    public void Encaixar_JanelaQueCabe_NaoMuda()
    {
        var janela = new Rect(100, 40, 900, 600);
        Assert.Equal(janela, JanelaResponsiva.Encaixar(janela, Tela));
    }

    [Fact]
    public void Encaixar_JanelaForaDaBorda_VoltaParaDentro()
        => Assert.Equal(new Rect(466, 128, 900, 600), JanelaResponsiva.Encaixar(new Rect(700, 300, 900, 600), Tela));

    [Theory]
    [InlineData(300, "215;6", 1)]
    [InlineData(640, "215;6", 2)]
    [InlineData(1100, "215;6", 5)]
    [InlineData(3000, "215;6", 6)]
    [InlineData(700, "210;4;par", 2)]
    [InlineData(900, "210;4;par", 4)]
    public void Colunas_AcompanhamALargura(double largura, string parametro, int esperado)
        => Assert.Equal(
            esperado,
            new ColumnsFromWidthConverter().Convert(largura, typeof(int), parametro, CultureInfo.InvariantCulture));

    [Theory]
    [InlineData("S&amp;H Supply", "S&H Supply")]
    [InlineData("F&F DISTRIBUIDORA", "F&F DISTRIBUIDORA")]
    [InlineData(null, "")]
    public void TextoExibicao_CorrigeSoOCodigoDePagina(string? texto, string esperado)
        => Assert.Equal(esperado, TextoExibicao.Limpar(texto));
}
