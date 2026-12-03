using ConferenciaNFs.Infrastructure;
using ConferenciaNFs.Models;
using Xunit;

namespace ConferenciaNFs.Tests;

public class PendenciaConferenciaLeituraTests
{
    [Theory]
    [InlineData("Aberta", true)]
    [InlineData("Cancelada", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void ApareceNaLista_SoPendenciaAberta(string? status, bool esperado)
    {
        Assert.Equal(esperado, PendenciaConferenciaLeitura.ApareceNaLista(status));
    }

    [Theory]
    [InlineData("Ficou", true)]
    [InlineData("Devolvida", true)]
    [InlineData("Aberta", false)]
    [InlineData("Cancelada", false)]
    public void ApareceComoConcluida_SoRespostaGravada(string status, bool esperado)
    {
        Assert.Equal(esperado, PendenciaConferenciaLeitura.ApareceComoConcluida(status));
    }

    [Fact]
    public void JuntarObservacao_MantemAsDuas()
    {
        Assert.Equal("PBM | Preco divergente", PendenciaConferenciaLeitura.JuntarObservacao("PBM", "Preco divergente"));
        Assert.Equal("PBM", PendenciaConferenciaLeitura.JuntarObservacao("PBM", "PBM"));
        Assert.Equal("So a pendencia", PendenciaConferenciaLeitura.JuntarObservacao("  ", "So a pendencia"));
    }

    [Fact]
    public void Resposta_FicarVoltaVerdeSemFila()
    {
        Assert.Equal(StatusConferenciaValues.Verde, RespostaPendenciaEfeito.StatusNota(ficarComDivergencia: true));
        Assert.Equal(StatusPendenciaCompraValues.Ficou, RespostaPendenciaEfeito.StatusPendencia(ficarComDivergencia: true));
        Assert.False(RespostaPendenciaEfeito.EntraNaFilaDevolucao(ficarComDivergencia: true));
    }

    [Fact]
    public void Resposta_DevolverEntraNaFila()
    {
        Assert.Equal(StatusConferenciaValues.Vermelho, RespostaPendenciaEfeito.StatusNota(ficarComDivergencia: false));
        Assert.Equal(StatusPendenciaCompraValues.Devolvida, RespostaPendenciaEfeito.StatusPendencia(ficarComDivergencia: false));
        Assert.True(RespostaPendenciaEfeito.EntraNaFilaDevolucao(ficarComDivergencia: false));
        Assert.Null(RespostaPendenciaEfeito.ValidarJustificativa("Preco aceito pelo laboratorio"));
        Assert.Equal("Escreva a justificativa da resposta.", RespostaPendenciaEfeito.ValidarJustificativa("  "));
    }

    [Fact]
    public void TextoItens_JuntaNomesNaOrdem()
    {
        var texto = PendenciaConferenciaLeitura.TextoItens(
        [
            new PendenciaCompraItem { Sequencia = 2, NomeProd = "Batom", CodProd = 2 },
            new PendenciaCompraItem { Sequencia = 1, NomeProd = "Creme", CodProd = 1 }
        ]);

        Assert.Equal("Creme · Batom", texto);
    }

    [Fact]
    public void CopiarDestino_VisivelSemPendenciaRecebeADaCopia()
    {
        var visivel = Nota(2, "26/10/2026");
        var copia = Nota(1, "24/10/2026");
        copia.DestinoPendencia = "Maria";
        copia.EnviadoPorPendencia = "Paulo";
        copia.ItensPendencia = "Creme";
        copia.ObservacaoPendencia = "mais caro";

        PendenciaConferenciaLeitura.CopiarDestinoParaVisivel(visivel, [copia, visivel]);

        Assert.Equal("Maria", visivel.DestinoPendencia);
        Assert.Equal("Paulo", visivel.EnviadoPorPendencia);
        Assert.Equal("Creme", visivel.ItensPendencia);
        Assert.Equal("mais caro", visivel.ObservacaoPendencia);
    }

    [Fact]
    public void TextoItensDetalhe_IncluiQuantidadeEMotivo()
    {
        var texto = PendenciaConferenciaLeitura.TextoItensDetalhe(
        [
            new PendenciaCompraItem
            {
                Sequencia = 2,
                NomeProd = "Zoloft",
                Quantidade = 1.5m,
                Motivo = "preco"
            },
            new PendenciaCompraItem
            {
                Sequencia = 1,
                NomeProd = "Atensina",
                Quantidade = 2m,
                Motivo = "  "
            }
        ]);

        Assert.Equal("Atensina · qtd 2; Zoloft · qtd 1,5 · preco", texto);
    }

    [Fact]
    public void TextoFaixa_AmareloEnviadoMostraItem()
    {
        var texto = PendenciaConferenciaLeitura.TextoFaixa(
            StatusConferenciaValues.Amarelo,
            "Mayara",
            "Atensina · qtd 2 · preco",
            temDevolucao: false,
            itensDevolucao: string.Empty);

        Assert.Equal("Aguardando Mayara: Atensina · qtd 2 · preco", texto);
    }

    [Fact]
    public void ObservacaoParaExibir_UsaAPendenciaQuandoANotaEstaVazia()
    {
        Assert.Equal(
            "mais caro",
            PendenciaConferenciaLeitura.ObservacaoParaExibir("  ", "mais caro"));
        Assert.Equal(
            "PBM",
            PendenciaConferenciaLeitura.ObservacaoParaExibir("PBM", "mais caro"));
        Assert.Equal(
            "sem pedido é do Rafa",
            PendenciaConferenciaLeitura.ObservacaoParaExibir(string.Empty, "sem pedido\n\né do Rafa"));
    }

    [Fact]
    public void RotuloAguardando_IncluiOComprador()
    {
        Assert.Equal("Aguardando Hillary", PendenciaConferenciaLeitura.RotuloAguardando("Hillary"));
        Assert.Equal(string.Empty, PendenciaConferenciaLeitura.RotuloAguardando("  "));
    }

    [Fact]
    public void TextoFaixa_AmareloSemEnvioFicaVazio()
    {
        var texto = PendenciaConferenciaLeitura.TextoFaixa(
            StatusConferenciaValues.Amarelo,
            string.Empty,
            string.Empty,
            temDevolucao: false,
            itensDevolucao: string.Empty);

        Assert.Equal(string.Empty, texto);
    }

    [Fact]
    public void TextoFaixa_DevolucaoMostraItem()
    {
        var texto = PendenciaConferenciaLeitura.TextoFaixa(
            StatusConferenciaValues.Vermelho,
            string.Empty,
            string.Empty,
            temDevolucao: true,
            itensDevolucao: "Neomicina · qtd 11 · avaria");

        Assert.Equal("Devolução: Neomicina · qtd 11 · avaria", texto);
    }

    [Fact]
    public void TextoFaixa_DevolucaoSemItemAvisa()
    {
        var texto = PendenciaConferenciaLeitura.TextoFaixa(
            StatusConferenciaValues.Laranja,
            string.Empty,
            string.Empty,
            temDevolucao: true,
            itensDevolucao: string.Empty);

        Assert.Equal("Devolução sem item gravado.", texto);
    }

    [Fact]
    public void CopiarDevolucao_LaranjaRecebeItensDaCopia()
    {
        var visivel = Nota(2, "26/10/2026");
        visivel.StatusConferencia = StatusConferenciaValues.Laranja;
        var dona = Nota(1, "24/10/2026");
        dona.StatusConferencia = StatusConferenciaValues.Vermelho;
        dona.TemDevolucao = true;
        dona.ItensDevolucao = "Creme · qtd 1 · avaria";

        PendenciaConferenciaLeitura.CopiarDevolucaoParaVisivel(visivel, [dona, visivel]);

        Assert.True(visivel.TemDevolucao);
        Assert.Equal("Creme · qtd 1 · avaria", visivel.ItensDevolucao);
    }

    [Fact]
    public void CopiarDestino_AmareloSoDaConferenciaNaoGanhaDestino()
    {
        var visivel = Nota(2, "26/10/2026");
        var outra = Nota(9, "26/10/2026");
        outra.CodCompra = 99;
        outra.NumNota = "999";
        outra.DestinoPendencia = "Luara";

        PendenciaConferenciaLeitura.CopiarDestinoParaVisivel(visivel, [outra, visivel]);

        Assert.Equal(string.Empty, visivel.DestinoPendencia);
    }

    private static NotaFiscal Nota(long id, string dia) => new()
    {
        Id = id,
        ApelidoLoja = "2",
        NumNota = "100",
        CnpjForn = "1",
        DiaConferencia = dia,
        CodCompra = 10,
        StatusConferencia = StatusConferenciaValues.Amarelo
    };
}
