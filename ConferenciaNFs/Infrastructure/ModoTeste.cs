using System.IO;
using Npgsql;

namespace ConferenciaNFs.Infrastructure;

/// <summary>
/// Versao de teste, compilada com "-c Teste". Usa configuracao propria e so aceita o banco
/// de teste. Nas versoes Debug e Release, <see cref="Ativo"/> e sempre falso.
/// </summary>
public static class ModoTeste
{
    /// <summary>Unico banco PostgreSQL que a versao de teste pode abrir.</summary>
    public const string BancoPermitido = "conferencia2";

    // Propriedade, e nao const, para o compilador nao marcar codigo inalcancavel.
    public static bool Ativo { get; } =
#if MODO_TESTE
        true;
#else
        false;
#endif

    /// <summary>Fica ao lado do executavel de teste, longe do %AppData% do app instalado.</summary>
    public static string PastaDados => Path.Combine(AppContext.BaseDirectory, "dados-teste");

    /// <summary>Lanca erro se a conexao apontar para qualquer banco que nao seja o de teste.</summary>
    public static void ExigirBancoDeTeste(string? connectionString)
    {
        var banco = new NpgsqlConnectionStringBuilder(connectionString ?? string.Empty).Database;
        if (string.Equals(banco, BancoPermitido, StringComparison.Ordinal))
            return;

        throw new InvalidOperationException(
            $"VERSAO DE TESTE: so pode abrir o banco \"{BancoPermitido}\", " +
            $"mas a configuracao aponta para \"{banco}\". Nada foi gravado.");
    }

    /// <summary>
    /// Parte da configuracao do app instalado (servidor, usuario e senha) e troca so o banco.
    /// A sincronizacao automatica com o VSM comeca desligada.
    /// </summary>
    public static AppSettings CriarConfiguracao(AppSettings instalada)
    {
        var conexao = string.Empty;
        if (!string.IsNullOrWhiteSpace(instalada.ConnectionString))
        {
            conexao = new NpgsqlConnectionStringBuilder(instalada.ConnectionString)
            {
                Database = BancoPermitido
            }.ConnectionString;
        }

        return new AppSettings
        {
            ConnectionString = conexao,
            MysqlConnectionString = instalada.MysqlConnectionString,
            TemaEscuro = instalada.TemaEscuro,
            SincronizarVsm = false
        };
    }
}
