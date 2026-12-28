using ConferenciaNFs.Infrastructure;
using ConferenciaNFs.Models;
using Dapper;
using MySqlConnector;

namespace ConferenciaNFs.Data;

/// <summary>
/// Leitura das notas de compra no VSM (MySQL). Nao grava nada no ERP.
/// </summary>
public sealed partial class VsmComprasReader
{
    private readonly string _connectionString;

    public VsmComprasReader(string connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException(
                "MysqlConnectionString nao configurada. Edite app-settings.json na pasta do aplicativo.");

        _connectionString = connectionString.Trim();
    }

    public bool EstaConfigurado => !string.IsNullOrWhiteSpace(_connectionString);

    private const string SqlComprasBase = """
            SELECT
                c.CODCOMPRA      AS CodCompra,
                c.CODLOJA        AS CodLoja,
                c.NUMNOTA        AS NumNota,
                c.DATAEMISSAO    AS DataEmissao,
                c.DATACOMPRA     AS DataCompra,
                c.CODFORN        AS CodForn,
                c.CNPJFORN       AS CnpjForn,
                c.VALORNOTA      AS ValorNota,
                c.STATUS         AS Status,
                COALESCE(c.REABERTA, '') AS Reaberta,
                c.NFECHAVEACESSO AS NfeChaveAcesso,
                c.SERIENOTA      AS SerieNota
            FROM compras c
            WHERE c.DATACOMPRA >= @Inicio AND c.DATACOMPRA < @FimExclusivo
            """;

    public async Task TestarConexaoAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = CriarConexao();
        await connection.OpenAsync(cancellationToken);
        await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT 1",
            cancellationToken: cancellationToken));
    }

    /// <summary>
    /// Notas cuja data de entrada no VSM (DATACOMPRA) e o dia informado.
    /// Todas as letras de STATUS entram.
    /// </summary>
    public Task<IReadOnlyList<CompraVsm>> ListarPorDataCompraAsync(
        DateTime dataCompra,
        CancellationToken cancellationToken = default)
        => ListarPorIntervaloDataCompraAsync(dataCompra, dataCompra, cancellationToken);

    /// <summary>
    /// Notas cuja DATACOMPRA cai no intervalo, inclusive nas pontas. Uma ida ao VSM cobre
    /// todos os dias; quem chama separa por dia depois.
    /// </summary>
    public async Task<IReadOnlyList<CompraVsm>> ListarPorIntervaloDataCompraAsync(
        DateTime inicio,
        DateTime fim,
        CancellationToken cancellationToken = default)
    {
        if (fim.Date < inicio.Date)
            throw new ArgumentException("A data final nao pode ser anterior a data inicial.", nameof(fim));

        await using var connection = CriarConexao();
        await connection.OpenAsync(cancellationToken);

        var parametros = new { Inicio = inicio.Date, FimExclusivo = fim.Date.AddDays(1) };

        var registros = (await connection.QueryAsync<CompraVsm>(new CommandDefinition(
            SqlComprasBase,
            parametros,
            commandTimeout: 90,
            cancellationToken: cancellationToken))).AsList();

        await PreencherNomesFornecedorAsync(connection, registros, cancellationToken);
        return registros;
    }

    private static async Task PreencherNomesFornecedorAsync(
        MySqlConnection connection,
        IReadOnlyList<CompraVsm> compras,
        CancellationToken cancellationToken)
    {
        var codigos = compras
            .Select(c => c.CodForn)
            .Where(c => c > 0)
            .Distinct()
            .ToArray();

        if (codigos.Length == 0)
            return;

        try
        {
            var nomes = await connection.QueryAsync<(int CodForn, string? Nome)>(new CommandDefinition(
                """
                SELECT CODFORN AS CodForn, NOME AS Nome
                FROM fornecedor
                WHERE CODFORN IN @Codigos
                """,
                new { Codigos = codigos },
                commandTimeout: 30,
                cancellationToken: cancellationToken));

            var mapa = nomes
                .Where(x => !string.IsNullOrWhiteSpace(x.Nome))
                .GroupBy(x => x.CodForn)
                .ToDictionary(g => g.Key, g => g.First().Nome!.Trim());

            foreach (var compra in compras)
            {
                if (mapa.TryGetValue(compra.CodForn, out var nome))
                    compra.NomeForn = nome;
            }
        }
        catch (Exception)
        {
            // Schema antigo ou tabela ausente: segue so com CNPJ da compra.
        }
    }

    /// <summary>
    /// Itens da nota no VSM. Nao grava nada no ERP.
    /// </summary>
    public async Task<IReadOnlyList<ItemCompraVsm>> ListarItensPorCodCompraAsync(
        int codCompra,
        CancellationToken cancellationToken = default)
    {
        if (codCompra <= 0)
            return [];

        const string sql = """
            SELECT
                i.CODCOMPRA        AS CodCompra,
                c.CODLOJA          AS CodLoja,
                i.SEQUENCIA        AS Sequencia,
                i.NUMNOTA          AS NumNota,
                i.CODPROD          AS CodProd,
                i.NOMEPROD         AS NomeProd,
                i.QUANTITEMCOMPRA  AS QuantItemCompra,
                i.VALORITEMCOMPRA  AS ValorItemCompra,
                i.VALORITEMFABRICA AS ValorItemFabrica,
                i.DESCONTO         AS Desconto,
                IFNULL(i.CUSTO_VALORST, 0)    AS CustoValorSt,
                IFNULL(i.CUSTO_VALORFCPST, 0) AS CustoValorFcpSt,
                i.CUSTOUNIT        AS CustoUnit,
                i.PRECOVENDANOVO   AS PrecoVendaNovo,
                i.QUANTDEVOL       AS QuantDevol,
                i.QUANTCONFERIDA   AS QuantConferida,
                i.CODPRODDISTR     AS CodProdDistr,
                i.BARRAS_EAN       AS BarrasEan,
                i.BARRAS_EANTRIB   AS BarrasEanTrib,
                i.NUMLOTE          AS NumLote,
                i.DATAVALIDADE     AS DataValidade
            FROM itens_compra i
            LEFT JOIN compras c ON c.CODCOMPRA = i.CODCOMPRA
            WHERE i.CODCOMPRA = @CodCompra
            ORDER BY i.SEQUENCIA
            """;

        await using var connection = CriarConexao();
        await connection.OpenAsync(cancellationToken);

        var registros = await connection.QueryAsync<ItemCompraVsm>(new CommandDefinition(
            sql,
            new { CodCompra = codCompra },
            cancellationToken: cancellationToken));

        return registros.AsList();
    }

    /// <summary>
    /// Saldo, minimo e maximo de cada produto da nota, da ultima sugestao de compra gerada
    /// antes da entrada. Null quando a nota nao existe no VSM. Nao grava nada no ERP.
    /// </summary>
    public async Task<EstoqueDaNota?> ListarEstoqueDaNotaAsync(
        int codCompra,
        IReadOnlyCollection<int> produtos,
        CancellationToken cancellationToken = default)
    {
        var codigos = produtos.Where(p => p > 0).Distinct().ToArray();
        if (codCompra <= 0 || codigos.Length == 0)
            return null;

        await using var connection = CriarConexao();
        await connection.OpenAsync(cancellationToken);

        var compra = await connection.QueryFirstOrDefaultAsync<CompraEntradaConsulta>(new CommandDefinition(
            """
            SELECT CODLOJA AS CodLoja, DATACOMPRA AS DataCompra, HORACOMPRA AS HoraCompra
            FROM compras
            WHERE CODCOMPRA = @CodCompra
            """,
            new { CodCompra = codCompra },
            commandTimeout: 30,
            cancellationToken: cancellationToken));

        if (compra is null)
            return null;

        var entrada = compra.DataCompra is DateTime data
            ? data.Date + (compra.HoraCompra ?? TimeSpan.Zero)
            : DateTime.Now;

        // TIPO S = item calculado pelo VSM. Item incluido a mao entra depois da data da
        // sugestao, entao a data do saldo dele nao seria confiavel.
        var linhas = await connection.QueryAsync<EstoqueSugestaoVsm>(new CommandDefinition(
            """
            SELECT
                si.CODPROD               AS CodProd,
                s.DATASUGESTAO           AS DataSugestao,
                si.IDSUGESTAOITEM        AS IdItem,
                COALESCE(si.STOCK, 0)    AS Estoque,
                COALESCE(si.QUANTMIN, 0) AS Minimo,
                COALESCE(si.QUANTMAX, 0) AS Maximo
            FROM sugestoes s
            INNER JOIN sugestaoitens si
                ON si.CODSUGESTAO = s.CODSUGESTAO
               AND si.CODLOJA = s.CODLOJA
            WHERE s.CODLOJA = @CodLoja
              AND s.DATASUGESTAO >= @Inicio
              AND s.DATASUGESTAO < @Entrada
              AND si.CODPROD IN @Codigos
              AND si.TIPO = 'S'
            """,
            new
            {
                compra.CodLoja,
                Inicio = entrada.Date.AddDays(-EstoqueSugestao.DiasLimite),
                Entrada = entrada,
                Codigos = codigos
            },
            commandTimeout: 30,
            cancellationToken: cancellationToken));

        return new EstoqueDaNota(entrada, EstoqueSugestao.MaisRecentes(linhas, entrada));
    }

    /// <summary>
    /// Outras notas em aberto da mesma loja que trazem os produtos informados, com entrada
    /// nos ultimos 30 dias. Compras de consumo ficam de fora. Nao grava nada no ERP.
    /// </summary>
    public async Task<IReadOnlyList<NotaAbertaProdutoVsm>> ListarOutrasNotasAbertasAsync(
        int codCompra,
        IReadOnlyCollection<int> produtos,
        DateTime hoje,
        CancellationToken cancellationToken = default)
    {
        var codigos = produtos.Where(p => p > 0).Distinct().ToArray();
        if (codCompra <= 0 || codigos.Length == 0)
            return [];

        await using var connection = CriarConexao();
        await connection.OpenAsync(cancellationToken);

        var linhas = await connection.QueryAsync<NotaAbertaProdutoVsm>(new CommandDefinition(
            """
            SELECT
                i.CODPROD                 AS CodProd,
                c.CODCOMPRA               AS CodCompra,
                c.NUMNOTA                 AS NumNota,
                COALESCE(c.CNPJFORN, '')  AS CnpjForn,
                c.DATACOMPRA              AS DataCompra,
                SUM(i.QUANTITEMCOMPRA)    AS Quantidade
            FROM compras atual
            INNER JOIN compras c
                ON c.CODLOJA = atual.CODLOJA
               AND c.CODCOMPRA <> atual.CODCOMPRA
            INNER JOIN itens_compra i
                ON i.CODCOMPRA = c.CODCOMPRA
            WHERE atual.CODCOMPRA = @CodCompra
              AND c.STATUS = @Aberta
              AND c.DATACOMPRA >= @Inicio
              AND c.IDTIPOOPERACAO <> @Consumo
              AND i.CODPROD IN @Codigos
            GROUP BY i.CODPROD, c.CODCOMPRA, c.NUMNOTA, c.CNPJFORN, c.DATACOMPRA
            """,
            new
            {
                CodCompra = codCompra,
                StatusCompraVsm.Aberta,
                Inicio = hoje.Date.AddDays(-OutrasNotasAbertas.DiasLimite),
                Consumo = OutrasNotasAbertas.OperacaoConsumo,
                Codigos = codigos
            },
            commandTimeout: 30,
            cancellationToken: cancellationToken));

        return linhas.AsList();
    }

    private sealed class CompraEntradaConsulta
    {
        public int CodLoja { get; set; }
        public DateTime? DataCompra { get; set; }
        public TimeSpan? HoraCompra { get; set; }
    }

    /// <summary>
    /// Escolhe os pedidos da mesma loja, entre 7 dias antes da emissão e a entrada,
    /// que cobrem os produtos da nota. Atendido vazio usa a quantidade pedida.
    /// </summary>
    public async Task<IReadOnlyList<ComparacaoProdutoPedido>> ListarComparacaoPedidosAsync(
        int codCompra,
        CancellationToken cancellationToken = default)
    {
        if (codCompra <= 0)
            return [];

        const string sqlItens = """
            SELECT
                i.CODPROD AS CodProd,
                SUM(i.QUANTITEMCOMPRA) AS QtdNota,
                SUM(i.VALORITEMCOMPRA) AS ValorItem,
                SUM(i.DESCONTO) AS DescontoNota,
                CASE
                    WHEN SUM(i.QUANTITEMCOMPRA) = 0 THEN 0
                    ELSE SUM(i.CUSTOUNIT * i.QUANTITEMCOMPRA) / SUM(i.QUANTITEMCOMPRA)
                END AS PrecoUnitarioNota
            FROM itens_compra i
            WHERE i.CODCOMPRA = @CodCompra
            GROUP BY i.CODPROD
            """;

        const string sqlPedidos = """
            SELECT
                p.NUMPEDIDO AS NumPedido,
                p.CODFORN AS CodForn,
                p.DATAPEDIDO AS DataPedido,
                c.CODFORN AS CodFornNota,
                COALESCE(c.DATAEMISSAO, c.DATACOMPRA) AS DataReferencia,
                pi.CODPROD AS CodProd,
                COALESCE(pi.QUANTPED, 0) AS QuantPed,
                pi.QUANTATEND AS QuantAtend,
                COALESCE(pi.VALORUNIT, 0) AS ValorUnit,
                COALESCE(pi.PERCDESCFORN, 0) AS PercDescForn
            FROM compras c
            INNER JOIN pedido p
                ON p.CODLOJA = c.CODLOJA
               AND p.DATAPEDIDO >= DATE_SUB(COALESCE(c.DATAEMISSAO, c.DATACOMPRA), INTERVAL 7 DAY)
               AND p.DATAPEDIDO <= CASE
                    WHEN c.DATACOMPRA IS NULL THEN COALESCE(c.DATAEMISSAO, c.DATACOMPRA)
                    WHEN c.DATAEMISSAO IS NULL THEN c.DATACOMPRA
                    WHEN c.DATACOMPRA >= c.DATAEMISSAO THEN c.DATACOMPRA
                    ELSE c.DATAEMISSAO
               END
            INNER JOIN pedidoitens pi ON pi.IDPEDIDO = p.IDPEDIDO
            WHERE c.CODCOMPRA = @CodCompra
              AND EXISTS (
                  SELECT 1
                  FROM itens_compra ix
                  WHERE ix.CODCOMPRA = c.CODCOMPRA
                    AND ix.CODPROD = pi.CODPROD
              )
            """;

        await using var connection = CriarConexao();
        await connection.OpenAsync(cancellationToken);

        var itens = (await connection.QueryAsync<ComparacaoProdutoPedido>(new CommandDefinition(
            sqlItens,
            new { CodCompra = codCompra },
            commandTimeout: 60,
            cancellationToken: cancellationToken))).AsList();

        var linhas = (await connection.QueryAsync<PedidoCandidatoConsulta>(new CommandDefinition(
            sqlPedidos,
            new { CodCompra = codCompra },
            commandTimeout: 60,
            cancellationToken: cancellationToken))).AsList();

        if (linhas.Count == 0)
            return itens;

        var candidatos = linhas.Select(l => new PedidoCandidatoLinha
        {
            NumPedido = l.NumPedido,
            CodForn = l.CodForn,
            DataPedido = l.DataPedido,
            CodProd = l.CodProd,
            QuantPed = l.QuantPed,
            QuantAtend = l.QuantAtend,
            ValorUnit = l.ValorUnit,
            PercDescForn = l.PercDescForn
        }).ToList();

        return SelecaoPedidoNota.Cruzar(
            itens,
            candidatos,
            linhas[0].CodFornNota,
            linhas[0].DataReferencia);
    }

    private sealed class PedidoCandidatoConsulta
    {
        public long NumPedido { get; set; }
        public int CodForn { get; set; }
        public DateTime? DataPedido { get; set; }
        public int CodFornNota { get; set; }
        public DateTime? DataReferencia { get; set; }
        public int CodProd { get; set; }
        public decimal QuantPed { get; set; }
        public decimal? QuantAtend { get; set; }
        public decimal ValorUnit { get; set; }
        public decimal PercDescForn { get; set; }
    }

    public const int LimiteBuscaEan = 400;

    private static readonly string SqlCustoEntrada = $"""
        (i.VALORITEMCOMPRA - IFNULL(i.DESCONTO, 0)
         + CASE WHEN c.CODLOJA = {CustoItemNota.CodLojaParana}
                THEN IFNULL(i.CUSTO_VALORST, 0) + IFNULL(i.CUSTO_VALORFCPST, 0)
                ELSE 0 END)
        """;

    /// <summary>
    /// Notas em que o EAN aparece, a partir de uma data de compra. Nao grava nada no ERP.
    /// </summary>
    public async Task<IReadOnlyList<ItemEanPesquisaVsm>> BuscarItensPorEanAsync(
        string ean,
        DateTime dataInicio,
        decimal? custoMinimo,
        DateTime? dataFim = null,
        CancellationToken cancellationToken = default)
    {
        var eanNormalizado = NormalizarEan(ean);
        if (eanNormalizado.Length < 8)
            return [];

        var sql = $"""
            SELECT
                i.CODCOMPRA        AS CodCompra,
                c.CODLOJA          AS CodLoja,
                i.NUMNOTA          AS NumNota,
                c.DATACOMPRA       AS DataCompra,
                c.CNPJFORN         AS CnpjForn,
                c.VALORNOTA        AS ValorNota,
                i.CODPROD          AS CodProd,
                i.NOMEPROD         AS NomeProd,
                i.QUANTITEMCOMPRA  AS QuantItemCompra,
                {SqlCustoEntrada} AS CustoUnit,
                i.BARRAS_EAN       AS BarrasEan
            FROM itens_compra i
            INNER JOIN compras c ON c.CODCOMPRA = i.CODCOMPRA
            WHERE (i.BARRAS_EAN = @Ean OR i.BARRAS_EANTRIB = @Ean)
              AND c.DATACOMPRA >= @DataInicio
              AND (@DataFim IS NULL OR c.DATACOMPRA < @DataFim)
              AND (@CustoMinimo IS NULL OR {SqlCustoEntrada} > @CustoMinimo)
            ORDER BY c.DATACOMPRA DESC, i.CODCOMPRA DESC
            LIMIT @Limite
            """;

        await using var connection = CriarConexao();
        await connection.OpenAsync(cancellationToken);

        var registros = await connection.QueryAsync<ItemEanPesquisaVsm>(new CommandDefinition(
            sql,
            new
            {
                Ean = eanNormalizado,
                DataInicio = dataInicio.Date,
                DataFim = dataFim?.Date.AddDays(1),
                CustoMinimo = custoMinimo,
                Limite = LimiteBuscaEan
            },
            commandTimeout: 90,
            cancellationToken: cancellationToken));

        return registros.AsList();
    }

    public async Task<IReadOnlyDictionary<int, (string Status, string Reaberta)>> ListarSituacaoPorCodCompraAsync(
        IReadOnlyCollection<int> codigos,
        CancellationToken cancellationToken = default)
    {
        var distintos = codigos.Where(c => c > 0).Distinct().ToArray();
        if (distintos.Length == 0)
            return new Dictionary<int, (string, string)>();

        await using var connection = CriarConexao();
        await connection.OpenAsync(cancellationToken);

        var mapa = new Dictionary<int, (string Status, string Reaberta)>();
        foreach (var lote in distintos.Chunk(400))
        {
            var linhas = await connection.QueryAsync<(int CodCompra, string? Status, string? Reaberta)>(
                new CommandDefinition(
                    """
                    SELECT CODCOMPRA AS CodCompra,
                           COALESCE(STATUS, '') AS Status,
                           COALESCE(REABERTA, '') AS Reaberta
                    FROM compras
                    WHERE CODCOMPRA IN @Codigos
                    """,
                    new { Codigos = lote },
                    commandTimeout: 60,
                    cancellationToken: cancellationToken));

            foreach (var linha in linhas)
                mapa[linha.CodCompra] = (linha.Status?.Trim() ?? string.Empty, linha.Reaberta?.Trim() ?? string.Empty);
        }

        return mapa;
    }

    public async Task<IReadOnlyList<ItemVigiadoVsm>> ListarItensVigiadosAsync(
        IReadOnlyCollection<int> codigos,
        IReadOnlyCollection<string> eans,
        CancellationToken cancellationToken = default)
    {
        var codigosValidos = codigos.Where(c => c > 0).Distinct().ToArray();
        var eansValidos = eans.Where(e => !string.IsNullOrWhiteSpace(e)).Distinct(StringComparer.Ordinal).ToArray();
        if (codigosValidos.Length == 0 || eansValidos.Length == 0)
            return [];

        var achados = new List<ItemVigiadoVsm>();
        await using var connection = CriarConexao();
        await connection.OpenAsync(cancellationToken);
        foreach (var lote in codigosValidos.Chunk(400))
        {
            var linhas = await connection.QueryAsync<ItemVigiadoVsm>(new CommandDefinition(
                """
                SELECT i.CODCOMPRA AS CodCompra,
                       COALESCE(i.NOMEPROD, '') AS NomeProd,
                       COALESCE(i.QUANTITEMCOMPRA, 0) AS Quantidade,
                       COALESCE(i.BARRAS_EAN, '') AS BarrasEan,
                       COALESCE(i.BARRAS_EANTRIB, '') AS BarrasEanTrib
                FROM itens_compra i
                WHERE i.CODCOMPRA IN @Codigos
                  AND (
                        i.BARRAS_EAN IN @Eans
                     OR i.BARRAS_EANTRIB IN @Eans
                     OR TRIM(LEADING '0' FROM i.BARRAS_EAN) IN @Eans
                     OR TRIM(LEADING '0' FROM i.BARRAS_EANTRIB) IN @Eans
                  )
                """,
                new { Codigos = lote, Eans = eansValidos },
                commandTimeout: 60,
                cancellationToken: cancellationToken));
            achados.AddRange(linhas);
        }

        return achados;
    }

    public static string NormalizarEan(string? ean)
    {
        if (string.IsNullOrWhiteSpace(ean))
            return string.Empty;

        var chars = ean.Where(char.IsDigit).ToArray();
        return new string(chars);
    }

    private MySqlConnection CriarConexao() => new(_connectionString);
}
