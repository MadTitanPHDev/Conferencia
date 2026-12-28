using System.Windows.Input;
using ConferenciaNFs.Data;
using ConferenciaNFs.Infrastructure;
using ConferenciaNFs.Models;

namespace ConferenciaNFs.ViewModels;

public sealed record LojaFiltro(int? Codigo, string Rotulo)
{
    // O ComboBox do app mostra o ToString do item escolhido.
    public override string ToString() => Rotulo;
}

public sealed record SituacaoFiltro(string? Codigo, string Rotulo)
{
    public override string ToString() => Rotulo;
}

/// <summary>Tela dos compradores: pedidos com o retorno do fornecedor, e sugestões de compra. Só leitura.</summary>
public sealed class CompradoresViewModel : ViewModelBase
{
    public const int LimiteLinhas = 500;
    private const string TodosMotivos = "Todos";

    private readonly VsmComprasReader _reader;
    private readonly NotaFiscalRepository _repository;

    private IReadOnlyDictionary<int, LojaVsmMap> _lojas = new Dictionary<int, LojaVsmMap>();
    private IReadOnlyDictionary<int, int> _numerosLoja = new Dictionary<int, int>();
    private IReadOnlyDictionary<string, string> _nomesFornecedor = new Dictionary<string, string>();
    private readonly Dictionary<int, string> _cnpjs = [];
    private readonly HashSet<int> _fornecedoresLidos = [];
    private readonly Dictionary<int, string> _nomesProduto = [];

    // Resultado da última busca; os quadros e o motivo filtram em cima dele.
    private IReadOnlyList<PedidoItemVsm> _itens = [];
    private IReadOnlyList<CasoPedido> _recusados = [];
    private Dictionary<(int Loja, int Produto), DepoisDoPedido> _depoisRecusados = [];
    private DateTime _inicioBusca;
    private DateTime _fimBusca;
    private int _versaoLista;
    private bool _trocandoMotivos;

    private bool _abaPedidos = true;
    private bool _ocupado;
    private FiltroPedidos _filtro = FiltroPedidos.Recusados;
    private DateTime? _pedidosDe = DateTime.Today.AddDays(-7);
    private DateTime? _pedidosAte = DateTime.Today;
    private LojaFiltro _pedidosLoja;
    private string _pedidosTexto = string.Empty;
    private IReadOnlyList<string> _motivos = [TodosMotivos];
    private string _motivo = TodosMotivos;
    private IReadOnlyList<CasoPedidoLinha> _casos = [];
    private CasoPedidoLinha? _casoSelecionado;
    private IReadOnlyList<PassoHistoria> _historia = [];
    private string _historiaMensagem = string.Empty;
    private string _mensagemPedidos = string.Empty;

    private DateTime? _sugestoesDe = DateTime.Today.AddDays(-3);
    private DateTime? _sugestoesAte = DateTime.Today;
    private LojaFiltro _sugestoesLoja;
    private SituacaoFiltro _situacao;
    private string _sugestoesTexto = string.Empty;
    private IReadOnlyList<SugestaoLinha> _sugestoes = [];
    private string _mensagemSugestoes = "Escolha uma loja ou digite um produto e clique em Buscar.";

    public CompradoresViewModel(VsmComprasReader reader, NotaFiscalRepository repository)
    {
        _reader = reader;
        _repository = repository;
        LojaOpcoes = [new LojaFiltro(null, "Todas")];
        _pedidosLoja = _sugestoesLoja = LojaOpcoes[0];
        _situacao = SituacaoOpcoes[0];
        Quadros =
        [
            new(FiltroPedidos.Todos, "Itens pedidos"),
            new(FiltroPedidos.Atendidos, "Atendidos"),
            new(FiltroPedidos.SemRetorno, "Sem retorno no VSM"),
            new(FiltroPedidos.Recusados, "Recusas", destaque: true) { Ativo = true },
            new(FiltroPedidos.SemSolucao, "Casos recusados ainda sem solução", destaque: true)
        ];
        MostrarPedidosCommand = new RelayCommand(_ => AbaPedidos = true);
        MostrarSugestoesCommand = new RelayCommand(_ => AbaPedidos = false);
        BuscarPedidosCommand = new AsyncRelayCommand(_ => BuscarPedidosAsync(), _ => !Ocupado);
        BuscarSugestoesCommand = new AsyncRelayCommand(_ => BuscarSugestoesAsync(), _ => !Ocupado);
        FiltrarCommand = new AsyncRelayCommand(
            q => q is QuadroPedidos quadro ? FiltrarAsync(quadro.Filtro) : Task.CompletedTask,
            _ => !Ocupado);
    }

    public IReadOnlyList<QuadroPedidos> Quadros { get; }
    public IReadOnlyList<LojaFiltro> LojaOpcoes { get; private set; }
    public IReadOnlyList<SituacaoFiltro> SituacaoOpcoes { get; } =
        [new(null, "Todas"), new("A", "Ativas"), new("I", "Excluídas")];

    public ICommand MostrarPedidosCommand { get; }
    public ICommand MostrarSugestoesCommand { get; }
    public ICommand BuscarPedidosCommand { get; }
    public ICommand BuscarSugestoesCommand { get; }
    public ICommand FiltrarCommand { get; }

    public bool AbaPedidos { get => _abaPedidos; set => SetProperty(ref _abaPedidos, value); }
    public DateTime? PedidosDe { get => _pedidosDe; set => SetProperty(ref _pedidosDe, value); }
    public DateTime? PedidosAte { get => _pedidosAte; set => SetProperty(ref _pedidosAte, value); }
    public LojaFiltro PedidosLoja { get => _pedidosLoja; set => SetProperty(ref _pedidosLoja, value); }
    public string PedidosTexto { get => _pedidosTexto; set => SetProperty(ref _pedidosTexto, value); }
    public DateTime? SugestoesDe { get => _sugestoesDe; set => SetProperty(ref _sugestoesDe, value); }
    public DateTime? SugestoesAte { get => _sugestoesAte; set => SetProperty(ref _sugestoesAte, value); }
    public LojaFiltro SugestoesLoja { get => _sugestoesLoja; set => SetProperty(ref _sugestoesLoja, value); }
    public SituacaoFiltro Situacao { get => _situacao; set => SetProperty(ref _situacao, value); }
    public string SugestoesTexto { get => _sugestoesTexto; set => SetProperty(ref _sugestoesTexto, value); }

    public FiltroPedidos Filtro
    {
        get => _filtro;
        private set
        {
            if (!SetProperty(ref _filtro, value))
                return;
            foreach (var quadro in Quadros)
                quadro.Ativo = quadro.Filtro == value;
        }
    }

    public IReadOnlyList<string> Motivos { get => _motivos; private set => SetProperty(ref _motivos, value); }

    public string Motivo
    {
        get => _motivo;
        set
        {
            if (value is null || !SetProperty(ref _motivo, value) || _trocandoMotivos)
                return;

            // O motivo só existe nas recusas.
            _ = ExecutarPedidosAsync(() => MostrarCasosAsync(
                Filtro is FiltroPedidos.Recusados or FiltroPedidos.SemSolucao ? Filtro : FiltroPedidos.Recusados));
        }
    }

    public IReadOnlyList<CasoPedidoLinha> Casos { get => _casos; private set => SetProperty(ref _casos, value); }

    public CasoPedidoLinha? CasoSelecionado
    {
        get => _casoSelecionado;
        set
        {
            if (!SetProperty(ref _casoSelecionado, value))
                return;
            _ = CarregarHistoriaAsync(value);
        }
    }

    public IReadOnlyList<PassoHistoria> Historia { get => _historia; private set => SetProperty(ref _historia, value); }
    public string HistoriaMensagem { get => _historiaMensagem; private set => SetProperty(ref _historiaMensagem, value); }
    public string MensagemPedidos { get => _mensagemPedidos; private set => SetProperty(ref _mensagemPedidos, value); }
    public IReadOnlyList<SugestaoLinha> Sugestoes { get => _sugestoes; private set => SetProperty(ref _sugestoes, value); }
    public string MensagemSugestoes { get => _mensagemSugestoes; private set => SetProperty(ref _mensagemSugestoes, value); }

    public bool Ocupado
    {
        get => _ocupado;
        private set
        {
            if (SetProperty(ref _ocupado, value))
                CommandManager.InvalidateRequerySuggested();
        }
    }

    public Task IniciarAsync() => ExecutarPedidosAsync(async () =>
    {
        _lojas = await _repository.ObterMapaLojasVsmAsync();
        _numerosLoja = PedidosCompradores.NumerosDasLojas(
            _lojas.Values, await _repository.ObterLojasCadastradasAsync());
        _nomesFornecedor = await _repository.ObterNomesFornecedorPorCnpjAsync();
        LojaOpcoes =
        [
            LojaOpcoes[0],
            .. _lojas.Values.OrderBy(l => NumeroLoja(l.CodLoja)).Select(l => new LojaFiltro(l.CodLoja, NomeLoja(l.CodLoja)))
        ];
        OnPropertyChanged(nameof(LojaOpcoes));
        await ConsultarPedidosAsync();
    });

    public Task BuscarPedidosAsync() => ExecutarPedidosAsync(ConsultarPedidosAsync);

    public Task FiltrarAsync(FiltroPedidos filtro) => ExecutarPedidosAsync(() =>
    {
        if (filtro is not (FiltroPedidos.Recusados or FiltroPedidos.SemSolucao))
            TrocarMotivos(Motivos);
        return MostrarCasosAsync(filtro);
    });

    private async Task ConsultarPedidosAsync()
    {
        if (ErroPeriodo(PedidosDe, PedidosAte) is { } erro)
        {
            MensagemPedidos = erro;
            return;
        }

        MensagemPedidos = "Buscando pedidos no VSM...";
        var inicio = PedidosDe!.Value.Date;
        var fim = PedidosAte!.Value.Date;
        var texto = PedidosTexto.Trim();

        var itens = await _reader.ListarItensPedidosAsync(inicio, fim, PedidosLoja.Codigo);
        if (texto.Length > 0 && !PedidosCompradores.EhNumero(texto))
            await CarregarNomesAsync(itens.Select(i => i.CodProd));
        itens = PedidosCompradores.Procurar(itens, texto, _nomesProduto);

        var recusados = PedidosCompradores.Agrupar(itens, FiltroPedidos.Recusados, NumeroLoja);
        var depois = await ListarDepoisAsync(recusados, itens, inicio, fim);

        _inicioBusca = inicio;
        _fimBusca = fim;
        _itens = itens;
        _recusados = recusados;
        _depoisRecusados = depois;

        AtualizarQuadros();
        TrocarMotivos(
        [
            TodosMotivos,
            .. recusados
                .Select(c => PedidosCompradores.TextoRetorno(c.Ultimo))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Order(StringComparer.CurrentCultureIgnoreCase)
        ]);
        await MostrarCasosAsync(Filtro);
    }

    private void AtualizarQuadros()
    {
        int Contar(string status) => _itens.Count(i => PedidosCompradores.Tem(i, status));

        foreach (var quadro in Quadros)
        {
            quadro.Valor = CompradoresTexto.Numero(quadro.Filtro switch
            {
                FiltroPedidos.Atendidos => Contar(PedidosCompradores.Atendido),
                FiltroPedidos.SemRetorno => Contar(PedidosCompradores.SemRetorno),
                FiltroPedidos.Recusados => Contar(PedidosCompradores.Recusado),
                FiltroPedidos.SemSolucao => _depoisRecusados.Values.Count(d => !d.TemSolucao),
                _ => _itens.Count
            });

            if (quadro.Filtro == FiltroPedidos.Recusados)
                quadro.Rotulo = $"Recusas, em {CompradoresTexto.Numero(_recusados.Count)} casos de produto e loja";
        }
    }

    private void TrocarMotivos(IReadOnlyList<string> motivos)
    {
        _trocandoMotivos = true;
        Motivos = motivos;
        Motivo = TodosMotivos;
        OnPropertyChanged(nameof(Motivo));
        _trocandoMotivos = false;
    }

    private async Task MostrarCasosAsync(FiltroPedidos filtro)
    {
        var versao = ++_versaoLista;
        var recusas = filtro is FiltroPedidos.Recusados or FiltroPedidos.SemSolucao;
        IReadOnlyList<CasoPedido> casos = recusas ? _recusados : PedidosCompradores.Agrupar(_itens, filtro, NumeroLoja);

        if (filtro == FiltroPedidos.SemSolucao)
            casos = casos.Where(c => !_depoisRecusados[c.Chave].TemSolucao).ToList();
        if (recusas && Motivo != TodosMotivos)
            casos = casos
                .Where(c => string.Equals(
                    PedidosCompradores.TextoRetorno(c.Ultimo), Motivo, StringComparison.OrdinalIgnoreCase))
                .ToList();

        var visiveis = casos.Take(LimiteLinhas).ToList();
        var produtos = visiveis.Select(c => c.Chave.Produto).Distinct().ToList();

        var nomes = CarregarNomesAsync(produtos);
        var fornecedores = CarregarFornecedoresAsync(visiveis.Select(c => c.Ultimo.CodForn));
        var depois = recusas
            ? Task.FromResult(_depoisRecusados)
            : ListarDepoisAsync(visiveis, _itens, _inicioBusca, _fimBusca);
        var sugestoes = _reader.ListarSugestoesDosProdutosAsync(
            visiveis.Select(c => c.Chave.Loja).Distinct().ToList(),
            produtos,
            _inicioBusca.AddDays(-EstoqueSugestao.DiasLimite),
            _fimBusca.AddDays(1));
        await Task.WhenAll(nomes, fornecedores, depois, sugestoes);

        if (versao != _versaoLista)
            return;

        var porChave = (await sugestoes).ToLookup(s => s.Chave);
        var mapaDepois = await depois;
        Filtro = filtro;
        Casos = visiveis.Select(c => new CasoPedidoLinha
        {
            Caso = c,
            Loja = NomeLoja(c.Chave.Loja),
            Produto = NomeProduto(c.Chave.Produto),
            Fornecedor = NomeFornecedor(c.Ultimo.CodForn),
            Depois = mapaDepois[c.Chave],
            Sugestao = porChave[c.Chave]
                .Where(s => s.Data < c.Ultimo.Momento
                    && EstoqueSugestao.Dias(s.Data, c.Ultimo.Momento) <= EstoqueSugestao.DiasLimite)
                .MaxBy(s => (s.Data, s.IdItem))
        }).ToList();
        CasoSelecionado = Casos.FirstOrDefault();

        MensagemPedidos = casos.Count == 0
            ? "Nenhum pedido encontrado com esses filtros."
            : $"Mostrando {CompradoresTexto.Numero(visiveis.Count)} de {CompradoresTexto.Numero(casos.Count)} casos"
                + " · Clique em um quadro acima para filtrar"
                + " · Clique em uma linha para ver a história do produto na loja.";
    }

    private async Task<Dictionary<(int Loja, int Produto), DepoisDoPedido>> ListarDepoisAsync(
        IReadOnlyList<CasoPedido> casos,
        IReadOnlyList<PedidoItemVsm> itens,
        DateTime inicio,
        DateTime fim)
    {
        var produtos = casos.Select(c => c.Chave.Produto).Distinct().ToList();
        var limite = fim.AddDays(PedidosCompradores.DiasDepois);
        var posteriores = _reader.ListarAtendidosAsync(produtos, fim.AddDays(1), limite);
        var notas = _reader.ListarNotasDosProdutosAsync(produtos, inicio, limite);
        await Task.WhenAll(posteriores, notas);

        var atendidos = itens
            .Where(i => PedidosCompradores.Tem(i, PedidosCompradores.Atendido))
            .Concat(await posteriores)
            .ToLookup(i => i.Chave);
        var notasPorChave = (await notas).ToLookup(n => n.Chave);
        return casos.ToDictionary(c => c.Chave, c => PedidosCompradores.Depois(c, atendidos, notasPorChave));
    }

    private async Task CarregarHistoriaAsync(CasoPedidoLinha? linha)
    {
        Historia = [];
        if (linha is null)
        {
            HistoriaMensagem = string.Empty;
            return;
        }

        HistoriaMensagem = "Buscando a história...";
        try
        {
            var (loja, produto) = linha.Caso.Chave;
            var limite = _fimBusca.AddDays(PedidosCompradores.DiasDepois);
            var pedidos = _reader.ListarPedidosDoProdutoAsync(loja, produto, _inicioBusca, limite);
            var notas = _reader.ListarNotasDosProdutosAsync([produto], _inicioBusca, limite);
            var sugestoes = _reader.ListarSugestoesDosProdutosAsync(
                [loja], [produto], _inicioBusca.AddDays(-PedidosCompradores.DiasSugestao), limite.AddDays(1));
            await Task.WhenAll(pedidos, notas, sugestoes);

            if (!ReferenceEquals(linha, CasoSelecionado))
                return;

            Historia = PedidosCompradores.SugestoesDosPedidos(await pedidos, await sugestoes).Select(PassoHistoria.De)
                .Concat((await pedidos).Select(PassoHistoria.De))
                .Concat((await notas).Where(n => n.CodLoja == loja).Select(PassoHistoria.De))
                .OrderBy(p => p.Momento)
                .ToList();
            HistoriaMensagem = string.Empty;
        }
        catch (Exception ex)
        {
            if (ReferenceEquals(linha, CasoSelecionado))
                HistoriaMensagem = $"Não foi possível ler a história no VSM: {ex.Message}";
        }
    }

    public async Task BuscarSugestoesAsync()
    {
        if (Ocupado)
            return;

        var texto = SugestoesTexto.Trim();
        if (SugestoesLoja.Codigo is null && texto.Length == 0)
        {
            MensagemSugestoes = "Escolha uma loja ou digite um produto. A lista de todas as lojas é grande demais.";
            return;
        }

        if (ErroPeriodo(SugestoesDe, SugestoesAte) is { } erro)
        {
            MensagemSugestoes = erro;
            return;
        }

        try
        {
            Ocupado = true;
            MensagemSugestoes = "Buscando sugestões no VSM...";

            IReadOnlyList<int> produtos = [];
            if (texto.Length > 0)
            {
                // Número curto é o código do VSM; os demais são EAN ou nome.
                produtos = PedidosCompradores.EhCodigoProduto(texto)
                    ? [int.Parse(texto)]
                    : await _reader.BuscarCodigosProdutoAsync(texto);
            }

            var itens = await _reader.BuscarSugestoesAsync(
                SugestoesDe!.Value.Date,
                SugestoesAte!.Value.Date.AddDays(1),
                SugestoesLoja.Codigo,
                Situacao.Codigo,
                texto.Length == 0 ? null : texto,
                produtos,
                LimiteLinhas + 1);
            var visiveis = itens.Take(LimiteLinhas).ToList();
            await CarregarNomesAsync(visiveis.Select(i => i.CodProd));

            Sugestoes = visiveis.Select(i => new SugestaoLinha(i, NomeLoja(i.CodLoja), NomeProduto(i.CodProd))).ToList();
            MensagemSugestoes = itens.Count switch
            {
                0 => "Nenhuma sugestão encontrada com esses filtros.",
                > LimiteLinhas => $"Mostrando as {LimiteLinhas} mais novas. Há mais: use o produto ou um período menor.",
                1 => "1 item sugerido.",
                _ => $"{itens.Count} itens sugeridos."
            };
        }
        catch (Exception ex)
        {
            MensagemSugestoes = $"Não foi possível ler as sugestões no VSM: {ex.Message}";
        }
        finally
        {
            Ocupado = false;
        }
    }

    private async Task ExecutarPedidosAsync(Func<Task> acao)
    {
        if (Ocupado)
            return;

        try
        {
            Ocupado = true;
            await acao();
        }
        catch (Exception ex)
        {
            MensagemPedidos = $"Não foi possível ler os pedidos: {ex.Message}";
        }
        finally
        {
            Ocupado = false;
        }
    }

    public static string? ErroPeriodo(DateTime? de, DateTime? ate)
    {
        if (de is null || ate is null)
            return "Informe as duas datas.";
        if (ate.Value.Date < de.Value.Date)
            return "A data final não pode ser anterior à data inicial.";
        return (ate.Value.Date - de.Value.Date).Days >= PedidosCompradores.DiasMaximo
            ? $"Escolha no máximo {PedidosCompradores.DiasMaximo} dias por busca, para não pesar no VSM."
            : null;
    }

    private async Task CarregarNomesAsync(IEnumerable<int> produtos)
    {
        var faltam = produtos.Distinct().Where(p => !_nomesProduto.ContainsKey(p)).ToList();
        if (faltam.Count == 0)
            return;

        var nomes = await _reader.ListarNomesProdutosAsync(faltam);
        foreach (var codigo in faltam)
            _nomesProduto[codigo] = nomes.GetValueOrDefault(codigo, string.Empty);
    }

    private async Task CarregarFornecedoresAsync(IEnumerable<int> codigos)
    {
        var faltam = codigos.Distinct().Where(c => !_fornecedoresLidos.Contains(c)).ToList();
        if (faltam.Count == 0)
            return;

        foreach (var (codigo, cnpj) in await _reader.ListarCnpjFornecedoresAsync(faltam))
            _cnpjs[codigo] = cnpj;
        _fornecedoresLidos.UnionWith(faltam);
    }

    private string NomeFornecedor(int codigo)
        => _cnpjs.TryGetValue(codigo, out var cnpj) && _nomesFornecedor.TryGetValue(cnpj, out var nome)
            ? nome
            : $"Cód. {codigo}";

    private string NomeProduto(int codigo)
        => _nomesProduto.GetValueOrDefault(codigo) is { Length: > 0 } nome ? nome : "Sem nome no VSM";

    private int NumeroLoja(int codigo) => _numerosLoja.GetValueOrDefault(codigo, int.MaxValue);

    private string NomeLoja(int codigo)
    {
        if (!_lojas.TryGetValue(codigo, out var loja))
            return $"Loja {codigo}";
        return string.IsNullOrWhiteSpace(loja.NomeExibicao) ? loja.ApelidoLoja : loja.NomeExibicao;
    }
}
