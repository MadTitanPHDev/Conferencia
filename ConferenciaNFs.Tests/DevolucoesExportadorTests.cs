using ClosedXML.Excel;
using Xunit;
using ConferenciaNFs.Infrastructure;
using ConferenciaNFs.Models;

namespace ConferenciaNFs.Tests;

public class DevolucoesExportadorTests
{
    [Fact]
    public void Exportar_IncluiTotalDeDevolucoes()
    {
        var caminho = Path.Combine(Path.GetTempPath(), $"devolucoes-total-{Guid.NewGuid():N}.xlsx");
        try
        {
            var notas = new[]
            {
                Nota(1, "100"),
                Nota(2, "200")
            };

            DevolucoesExportador.Exportar(caminho, notas, new Dictionary<long, IReadOnlyList<DevolucaoItemPreNota>>());

            using var livro = new XLWorkbook(caminho);
            var planilha = livro.Worksheet("devolucoes");
            Assert.Equal("Total de devoluções", planilha.Cell(1, 1).GetString());
            Assert.Equal(2, planilha.Cell(1, 2).GetValue<int>());
            Assert.Equal("Loja", planilha.Cell(3, 2).GetString());
            Assert.Equal("100", planilha.Cell(4, 3).GetString());
        }
        finally
        {
            if (File.Exists(caminho))
                File.Delete(caminho);
        }
    }

    private static DevolucaoItem Nota(long id, string numero) => new()
    {
        Id = id,
        ApelidoLoja = "Loja",
        NumNota = numero,
        StatusDevolucao = StatusDevolucaoValues.Devolvida,
        DataEmissao = "01/11/2026"
    };
}
