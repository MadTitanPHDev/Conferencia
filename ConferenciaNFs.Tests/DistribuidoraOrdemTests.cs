using ConferenciaNFs.Models;
using Xunit;

namespace ConferenciaNFs.Tests;

public class DistribuidoraOrdemTests
{
    [Fact]
    public void SemNome_VaiParaOFimSemMudarAOrdemDasOutras()
    {
        Distribuidora[] lista =
        [
            new() { CnpjForn = "00014757000134", NomeForn = "" },
            new() { CnpjForn = "48344725000808", NomeForn = "48.344.725/0008-08" },
            new() { CnpjForn = "52101820000173", NomeForn = "FRANCIELLI 12345678901" },
            new() { CnpjForn = "10962349000168", NomeForn = "I9 DISTRIBUICAO" }
        ];

        Assert.Equal(
            ["52101820000173", "10962349000168", "00014757000134", "48344725000808"],
            Distribuidora.SemNomePorUltimo(lista).Select(d => d.CnpjForn));
    }
}
