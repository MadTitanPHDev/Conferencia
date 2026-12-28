using ConferenciaNFs.Infrastructure;
using ConferenciaNFs.Models;
using Dapper;
using MySqlConnector;

namespace ConferenciaNFs.Data;

/// <summary>
/// Consultas da tela dos compradores (pedidos e sugestões). Nao grava nada no ERP.
/// </summary>
public sealed partial class VsmComprasReader
{
    private const int TimeoutCompradores = 60;

    /// <summary>Janela usada para achar o codigo do produto pelo nome ou EAN.</summary>
    private const int DiasBuscaProduto = 180;

    private const int LimiteProdutosBusca = 500;

    private const string SqlPedidoItem = """
        SELECT
            p.IDPEDIDO                  AS IdPedido,
            p.CODLOJA                   AS CodLoja,
            p.CODFORN                   AS CodForn,
            p.DATAPEDIDO                AS Data,
            p.HORAPEDIDO                AS Hora,
            p.DATARETORNO               AS DataRetorno,
            p.HORARETORNO               AS HoraRetorno,
            i.CODPROD                   AS CodProd,
            COALESCE(i.QUANTPED, 0)     AS Quantidade,
            i.QUANTATEND                AS Atendida,
            COALESCE(i.STATUSPROD, '')  AS Status,
            COALESCE(i.MSGRETORNO, '')  AS Mensagem,
            COALESCE(i.VALORUNIT, 0)    AS Valor,
            COALESCE(i.BARRAS, '')      AS Ean
        FROM pedido p
        INNER JOIN pedidoitens i ON i.IDPEDIDO = p.IDPEDIDO
        WHERE p.DATAPEDIDO >= @Inicio
          AND p.DATAPEDIDO <= @Fim
        """;

    /// <summary>Itens pedidos no intervalo, inclusive nas pontas.</summary>
    public Task<IReadOnlyList<PedidoItemVsm>> ListarItensPedidosAsync(
        DateTime inicio,
        DateTime fim,
        int? codLoja,
        CancellationToken cancellationToken = default)
        => ConsultarAsync<PedidoItemVsm>(
            SqlPedidoItem + (codLoja is null ? string.Empty : " AND p.CODLOJA = @CodLoja"),
            new { Inicio = inicio.Date, Fim = fim.Date, CodLoja = codLoja },
            cancellationToken);

    /// <summary>Itens atendidos desses produtos no intervalo, em qualquer loja.</summary>
    public async Task<IReadOnlyList<PedidoItemVsm>> ListarAtendidosAsync(
        IReadOnlyCollection<int> produtos,
        DateTime inicio,
        DateTime fim,
        CancellationToken cancellationToken = default)
        => produtos.Count == 0 || fim.Date < inicio.Date
            ? []
            : await ConsultarAsync<PedidoItemVsm>(
                SqlPedidoItem + " AND i.STATUSPROD = @Atendido AND i.CODPROD IN @Produtos",
                new { Inicio = inicio.Date, Fim = fim.Date, PedidosCompradores.Atendido, Produtos = produtos },
                cancellationToken);

    /// <summary>Todos os pedidos de um produto em uma loja, no intervalo.</summary>
    public Task<IReadOnlyList<PedidoItemVsm>> ListarPedidosDoProdutoAsync(
        int codLoja,
        int codProd,
        DateTime inicio,
        DateTime fim,
        CancellationToken cancellationToken = default)
        => ConsultarAsync<PedidoItemVsm>(
            SqlPedidoItem + " AND p.CODLOJA = @CodLoja AND i.CODPROD = @CodProd ORDER BY p.IDPEDIDO",
            new { Inicio = inicio.Date, Fim = fim.Date, CodLoja = codLoja, CodProd = codProd },
            cancellationToken);

    /// <summary>
    /// Notas emitidas no intervalo com esses produtos. Devolvidas e compras de consumo ficam de fora.
    /// </summary>
    public async Task<IReadOnlyList<NotaProdutoVsm>> ListarNotasDosProdutosAsync(
        IReadOnlyCollection<int> produtos,
        DateTime inicio,
        DateTime fim,
        CancellationToken cancellationToken = default)
        => produtos.Count == 0
            ? []
            : await ConsultarAsync<NotaProdutoVsm>(
                """
                SELECT
                    c.CODCOMPRA               AS CodCompra,
                    c.CODLOJA                 AS CodLoja,
                    i.CODPROD                 AS CodProd,
                    COALESCE(c.NUMNOTA, '')   AS NumNota,
                    COALESCE(c.STATUS, '')    AS Status,
                    COALESCE(c.REABERTA, '')  AS Reaberta,
                    c.DATAEMISSAO             AS DataEmissao,
                    c.DATACOMPRA              AS DataCompra,
                    SUM(i.QUANTITEMCOMPRA)    AS Quantidade
                FROM compras c
                INNER JOIN itens_compra i ON i.CODCOMPRA = c.CODCOMPRA
                WHERE c.DATACOMPRA >= @Inicio
                  AND c.DATAEMISSAO >= @Inicio
                  AND c.DATAEMISSAO < @FimExclusivo
                  AND c.STATUS <> @Devolvido
                  AND c.IDTIPOOPERACAO <> @Consumo
                  AND i.CODPROD IN @Produtos
                GROUP BY c.CODCOMPRA, c.CODLOJA, i.CODPROD, c.NUMNOTA, c.STATUS, c.REABERTA,
                         c.DATAEMISSAO, c.DATACOMPRA
                """,
                new
                {
                    Inicio = inicio.Date,
                    FimExclusivo = fim.Date.AddDays(1),
                    StatusCompraVsm.Devolvido,
                    Consumo = OutrasNotasAbertas.OperacaoConsumo,
                    Produtos = produtos
                },
                cancellationToken);

    /// <summary>Nome de cada produto na compra mais recente. Produto nunca comprado fica de fora.</summary>
    public async Task<IReadOnlyDictionary<int, string>> ListarNomesProdutosAsync(
        IReadOnlyCollection<int> produtos,
        CancellationToken cancellationToken = default)
    {
        var nomes = new Dictionary<int, string>();
        foreach (var lote in produtos.Where(p => p > 0).Distinct().Chunk(1000))
        {
            var linhas = await ConsultarAsync<(int CodProd, string? Nome)>(
                """
                SELECT i.CODPROD AS CodProd, MAX(i.NOMEPROD) AS Nome
                FROM (
                    SELECT CODPROD, MAX(CODCOMPRA) AS CODCOMPRA
                    FROM itens_compra
                    WHERE CODPROD IN @Produtos
                    GROUP BY CODPROD
                ) u
                INNER JOIN itens_compra i ON i.CODCOMPRA = u.CODCOMPRA AND i.CODPROD = u.CODPROD
                GROUP BY i.CODPROD
                """,
                new { Produtos = lote },
                cancellationToken);

            foreach (var (codProd, nome) in linhas)
                nomes[codProd] = nome?.Trim() ?? string.Empty;
        }

        return nomes;
    }

    /// <summary>CNPJ de cada fornecedor, visto nas notas de compra.</summary>
    public async Task<IReadOnlyDictionary<int, string>> ListarCnpjFornecedoresAsync(
        IReadOnlyCollection<int> codigos,
        CancellationToken cancellationToken = default)
    {
        if (codigos.Count == 0)
            return new Dictionary<int, string>();

        var linhas = await ConsultarAsync<(int CodForn, string? Cnpj)>(
            """
            SELECT CODFORN AS CodForn, MAX(CNPJFORN) AS Cnpj
            FROM compras
            WHERE CODFORN IN @Codigos AND CNPJFORN <> ''
            GROUP BY CODFORN
            """,
            new { Codigos = codigos },
            cancellationToken);

        return linhas
            .Select(l => (l.CodForn, Cnpj: CnpjNormalizer.Normalizar(l.Cnpj)))
            .Where(l => l.Cnpj.Length == 14)
            .ToDictionary(l => l.CodForn, l => l.Cnpj);
    }

    /// <summary>
    /// Sugestões calculadas pelo VSM (TIPO S) para esses produtos e lojas, geradas no intervalo.
    /// </summary>
    public async Task<IReadOnlyList<SugestaoItemVsm>> ListarSugestoesDosProdutosAsync(
        IReadOnlyCollection<int> lojas,
        IReadOnlyCollection<int> produtos,
        DateTime inicio,
        DateTime fim,
        CancellationToken cancellationToken = default)
    {
        if (lojas.Count == 0 || produtos.Count == 0)
            return [];

        return await ConsultarSugestoesAsync(
            " AND s.CODLOJA IN @Lojas AND i.CODPROD IN @Produtos AND i.TIPO = 'S'",
            string.Empty,
            inicio,
            fim,
            new { Lojas = lojas, Produtos = produtos },
            cancellationToken);
    }

    /// <summary>
    /// Itens sugeridos no intervalo, os mais novos primeiro. O texto casa com os produtos
    /// informados ou com o nome da sugestão. Situação: A, I ou null para todas.
    /// </summary>
    public Task<IReadOnlyList<SugestaoItemVsm>> BuscarSugestoesAsync(
        DateTime inicio,
        DateTime fim,
        int? codLoja,
        string? situacao,
        string? nomeSugestao,
        IReadOnlyCollection<int> produtos,
        int limite,
        CancellationToken cancellationToken = default)
    {
        var filtro = " AND i.QUANTPROD > 0";
        if (codLoja is not null)
            filtro += " AND s.CODLOJA = @CodLoja";
        if (situacao is not null)
            filtro += " AND i.STATUS = @Situacao";
        if (nomeSugestao is not null)
            filtro += produtos.Count == 0
                ? " AND s.NOMESUGESTAO LIKE @Nome"
                : " AND (s.NOMESUGESTAO LIKE @Nome OR i.CODPROD IN @Produtos)";

        return ConsultarSugestoesAsync(
            filtro,
            " ORDER BY s.DATASUGESTAO DESC, s.CODSUGESTAO DESC, i.IDSUGESTAOITEM LIMIT @Limite",
            inicio,
            fim,
            new
            {
                CodLoja = codLoja,
                Situacao = situacao,
                Nome = PadraoLike(nomeSugestao),
                Produtos = produtos,
                Limite = limite
            },
            cancellationToken);
    }

    /// <summary>
    /// Codigos dos produtos comprados nos ultimos meses cujo nome contem o texto, ou cujo EAN e o texto.
    /// </summary>
    public async Task<IReadOnlyList<int>> BuscarCodigosProdutoAsync(
        string texto,
        CancellationToken cancellationToken = default)
    {
        var ean = PedidosCompradores.EhNumero(texto);
        return await ConsultarAsync<int>(
            $"""
            SELECT DISTINCT i.CODPROD
            FROM compras c
            INNER JOIN itens_compra i ON i.CODCOMPRA = c.CODCOMPRA
            WHERE c.DATACOMPRA >= @Inicio
              AND {(ean ? "i.BARRAS_EAN = @Texto" : "i.NOMEPROD LIKE @Texto")}
            LIMIT {LimiteProdutosBusca}
            """,
            new { Inicio = DateTime.Today.AddDays(-DiasBuscaProduto), Texto = ean ? texto : PadraoLike(texto) },
            cancellationToken);
    }

    private async Task<IReadOnlyList<SugestaoItemVsm>> ConsultarSugestoesAsync(
        string filtro,
        string final,
        DateTime inicio,
        DateTime fimExclusivo,
        object extras,
        CancellationToken cancellationToken)
    {
        await using var connection = CriarConexao();
        await connection.OpenAsync(cancellationToken);

        // DATASUGESTAO nao tem indice. O codigo cresce com a data, entao o ultimo codigo
        // antes do intervalo serve de piso e evita varrer a tabela inteira.
        var piso = await connection.ExecuteScalarAsync<int?>(new CommandDefinition(
            """
            SELECT CODSUGESTAO FROM sugestoes
            WHERE DATASUGESTAO < @Inicio
            ORDER BY CODSUGESTAO DESC
            LIMIT 1
            """,
            new { Inicio = inicio },
            commandTimeout: TimeoutCompradores,
            cancellationToken: cancellationToken));

        var parametros = new DynamicParameters(extras);
        parametros.Add("Piso", piso ?? 0);
        parametros.Add("Inicio", inicio);
        parametros.Add("FimExclusivo", fimExclusivo);

        var linhas = await connection.QueryAsync<SugestaoItemVsm>(new CommandDefinition(
            $"""
            SELECT
                i.IDSUGESTAOITEM              AS IdItem,
                s.CODLOJA                     AS CodLoja,
                i.CODPROD                     AS CodProd,
                s.DATASUGESTAO                AS Data,
                COALESCE(s.NOMESUGESTAO, '')  AS Nome,
                i.STOCK                       AS Estoque,
                i.QUANTMIN                    AS Minimo,
                i.QUANTMAX                    AS Maximo,
                i.QUANTPROD                   AS Sugerido,
                COALESCE(i.PRECOCOMPRA, 0)    AS Preco,
                COALESCE(i.COMPRAR, '')       AS Comprar,
                COALESCE(i.TIPO, '')          AS Tipo,
                COALESCE(i.STATUS, '')        AS Status,
                i.DATAEXCLUSAO                AS DataExclusao
            FROM sugestoes s
            INNER JOIN sugestaoitens i
                ON i.CODSUGESTAO = s.CODSUGESTAO
               AND i.CODLOJA = s.CODLOJA
            WHERE s.CODSUGESTAO > @Piso
              AND s.DATASUGESTAO >= @Inicio
              AND s.DATASUGESTAO < @FimExclusivo
              {filtro}
            {final}
            """,
            parametros,
            commandTimeout: TimeoutCompradores,
            cancellationToken: cancellationToken));

        return linhas.AsList();
    }

    private async Task<IReadOnlyList<T>> ConsultarAsync<T>(
        string sql,
        object parametros,
        CancellationToken cancellationToken)
    {
        await using var connection = CriarConexao();
        await connection.OpenAsync(cancellationToken);
        var linhas = await connection.QueryAsync<T>(new CommandDefinition(
            sql,
            parametros,
            commandTimeout: TimeoutCompradores,
            cancellationToken: cancellationToken));
        return linhas.AsList();
    }

    private static string? PadraoLike(string? texto)
        => texto is null
            ? null
            : "%" + texto.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_") + "%";
}
