using ConferenciaNFs.Infrastructure;
using Xunit;

namespace ConferenciaNFs.Tests;

public class CruzamentoPlanilhaDevolucaoTests
{
    [Fact]
    public void CodLojaDaAba_LeONumeroEntreParenteses()
    {
        Assert.Equal(27, CruzamentoPlanilhaDevolucao.CodLojaDaAba("FLÓRIDA PAULISTA (27)"));
        Assert.Equal(1, CruzamentoPlanilhaDevolucao.CodLojaDaAba("BARÃO (1)"));
        Assert.Null(CruzamentoPlanilhaDevolucao.CodLojaDaAba("Sem codigo"));
    }

    [Fact]
    public void ChaveNumero_IgnoraTituloELoja()
    {
        Assert.Equal(string.Empty, CruzamentoPlanilhaDevolucao.ChaveNumero("CONTROLE DE DEVOLUÇÕES"));
        Assert.Equal(string.Empty, CruzamentoPlanilhaDevolucao.ChaveNumero("LOJA 6 - MARTINÓPOLIS"));
        Assert.Equal("7189135", CruzamentoPlanilhaDevolucao.ChaveNumero("7189135"));
        Assert.Equal("7189135", CruzamentoPlanilhaDevolucao.ChaveNumero("007189135"));
    }

    [Fact]
    public void Faltantes_SoApontaNumeroAusenteNaAbaDaLoja()
    {
        var planilha = CruzamentoPlanilhaDevolucao.IndexarAbas(
        [
            ("FLÓRIDA PAULISTA (27)", ["CONTROLE DE DEVOLUÇÕES", "7189135"]),
            ("BARÃO (1)", ["CONTROLE DE DEVOLUÇÕES"])
        ]);

        var faltam = CruzamentoPlanilhaDevolucao.Faltantes(
        [
            (1L, "7189135", "FLORIDA PA", "05/11/2026", "10/11/2026 14:00"),
            (2L, "80011", "BARAO", "02/11/2026", "10/11/2026 14:00"),
            (3L, "900", "BARAO", "01/10/2026", "15/10/2026 09:00")
        ],
        planilha);

        Assert.Single(faltam);
        Assert.Equal(2L, faltam[0].Id);
        Assert.Equal("80011", faltam[0].NumNota);
    }

    [Fact]
    public void Faltantes_Lojas2a5_UsamONumeroDaAbaDaPlanilha()
    {
        var planilha = CruzamentoPlanilhaDevolucao.IndexarAbas(
        [
            ("VELASQUES (2)", ["CONTROLE DE DEVOLUÇÕES"]),
            ("COHAB (3)", ["CONTROLE DE DEVOLUÇÕES"]),
            ("REGENTE (4)", ["CONTROLE DE DEVOLUÇÕES"]),
            ("RANCHARIA (5)", ["CONTROLE DE DEVOLUÇÕES", "28682316"]),
            ("MARTINOPOLIS (6)", ["CONTROLE DE DEVOLUÇÕES", "11111"])
        ]);

        var faltam = CruzamentoPlanilhaDevolucao.Faltantes(
        [
            (1L, "28682316", "RANCHARIA", "10/11/2026", "10/11/2026 16:32"),
            (2L, "11111", "MARTINOPOL", "10/11/2026", "10/11/2026 16:32"),
            (3L, "22222", "VELASQUES", "10/11/2026", "10/11/2026 16:32")
        ],
        planilha);

        Assert.Single(faltam);
        Assert.Equal("22222", faltam[0].NumNota);
    }

    [Fact]
    public void ContarPendentesNaPlanilha_ContaSoPendenteQueJaEstaNaAba()
    {
        var planilha = CruzamentoPlanilhaDevolucao.IndexarAbas(
        [
            ("RANCHARIA (5)", ["28682316"]),
            ("PARAPUÃ (26)", ["936705"])
        ]);

        var total = CruzamentoPlanilhaDevolucao.ContarPendentesNaPlanilha(
        [
            ("Pendente", "28682316", "RANCHARIA"),
            ("Pendente", "936705", "PARAPUÃ"),
            ("Pendente", "11111", "RANCHARIA"),
            ("Devolvida", "28682316", "RANCHARIA")
        ],
        planilha);

        Assert.Equal(2, total);
    }

    [Fact]
    public void ClassificarColunaE_VaziaContinuaPendente()
    {
        var planilha = CruzamentoPlanilhaDevolucao.IndexarColunaE(
        [
            ("PEREIRA BARRETO (36)", new (string, string)[] { ("807574", ""), ("135489", "01/12/2026") })
        ]);

        var vazia = CruzamentoPlanilhaDevolucao.ClassificarColunaE(36, "807574", planilha);
        var feita = CruzamentoPlanilhaDevolucao.ClassificarColunaE(36, "0135489", planilha);
        var fora = CruzamentoPlanilhaDevolucao.ClassificarColunaE(36, "999999", planilha);

        Assert.True(vazia.Encontrada);
        Assert.True(vazia.ColunaEVazia);
        Assert.True(feita.Encontrada);
        Assert.False(feita.ColunaEVazia);
        Assert.Equal("01/12/2026", feita.TextoE);
        Assert.False(fora.Encontrada);
    }
}
