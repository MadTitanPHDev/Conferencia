using Xunit;
using ConferenciaNFs.Infrastructure;
using Npgsql;

namespace ConferenciaNFs.Tests;

public class ModoTesteTests
{
    private const string Equipe = "Host=servidor;Port=5432;Database=conferencia_nfs_1;Username=u;Password=p";

    [Fact]
    public void VersaoNormal_NaoFicaEmModoTeste() => Assert.False(ModoTeste.Ativo);

    [Theory]
    [InlineData(Equipe)]
    [InlineData("Host=servidor;Database=conferencia2;Username=u")]
    [InlineData("Host=servidor;Database=testedb;Username=u")]
    [InlineData("Host=servidor;Username=u")]
    [InlineData("")]
    [InlineData(null)]
    public void OutroBanco_EhRecusado(string? conexao)
        => Assert.Throws<InvalidOperationException>(() => ModoTeste.ExigirBancoDeTeste(conexao));

    [Fact]
    public void Configuracao_TrocaSoOBancoEDesligaSincronizacao()
    {
        var teste = ModoTeste.CriarConfiguracao(new AppSettings
        {
            ConnectionString = Equipe,
            MysqlConnectionString = "Server=vsm",
            SincronizarVsm = true,
            PessoaIdNestePc = 7
        });

        var conexao = new NpgsqlConnectionStringBuilder(teste.ConnectionString);
        Assert.Equal("TESTEdb", conexao.Database);
        Assert.Equal("servidor", conexao.Host);
        Assert.Equal("Server=vsm", teste.MysqlConnectionString);
        Assert.False(teste.SincronizarVsm);
        Assert.Equal(0, teste.PessoaIdNestePc);
        ModoTeste.ExigirBancoDeTeste(teste.ConnectionString);
    }

    [Fact]
    public void Configuracao_SemConexaoInstalada_ContinuaVaziaENaoAbre()
    {
        var teste = ModoTeste.CriarConfiguracao(new AppSettings());
        Assert.Equal(string.Empty, teste.ConnectionString);
        Assert.Throws<InvalidOperationException>(() => ModoTeste.ExigirBancoDeTeste(teste.ConnectionString));
    }
}
