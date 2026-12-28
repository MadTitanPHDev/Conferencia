using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using ConferenciaNFs.Data;
using ConferenciaNFs.Infrastructure;
using ConferenciaNFs.Models;

namespace ConferenciaNFs.ViewModels;

public sealed class PreNotaViewModel : ViewModelBase
{
    private readonly NotaFiscalRepository _repository;
    private readonly VsmComprasReader? _reader;
    private readonly NotaFiscal _nota;
    private readonly PreNotaModo _modo;
    private readonly DevolucaoItem? _devolucao;
    private bool _isCarregando;
    private string _mensagem = "Carregando itens...";
    private bool _confirmou;
    private string _motivoLote = string.Empty;
    private string _classeLote = string.Empty;
    private string _filtroTexto = string.Empty;
    private string _observacaoDevolucao = string.Empty;

    public PreNotaViewModel(
        NotaFiscalRepository repository,
        VsmComprasReader? reader,
        NotaFiscal nota,
        PreNotaModo modo = PreNotaModo.Criacao,
        DevolucaoItem? devolucao = null,
        string? linkPrint = null)
    {
        _repository = repository;
        _reader = reader;
        _nota = nota;
        _modo = modo;
        _devolucao = devolucao;
        LinkPrint = (linkPrint ?? string.Empty).Trim();
        Linhas = new ObservableCollection<PreNotaLinha>();
        LinhasView = CollectionViewSource.GetDefaultView(Linhas);
        LinhasView.Filter = PassaFiltro;
        Motivos = new ObservableCollection<string>();
        Classes = new ObservableCollection<string>(ClasseDevolucaoValues.Todas);
        ConfirmarCommand = new AsyncRelayCommand(
            _ => ConfirmarAsync(),
            _ => PodeEditar && !IsCarregando && Linhas.Count > 0);
        CompararPrecosCommand = new AsyncRelayCommand(_ => CompararPrecosAsync(), _ => !IsCarregando && Linhas.Count > 0);
        AplicarMotivoClasseMarcadosCommand = new RelayCommand(
            _ => AplicarMotivoClasseMarcados(),
            _ => PodeEditar && !IsCarregando);
        AlternarSelecaoTodosCommand = new RelayCommand(
            _ => AlternarSelecaoTodos(),
            _ => PodeEditar && !IsCarregando && LinhasVisiveis.Any());
        LimparFiltroCommand = new RelayCommand(_ => FiltroTexto = string.Empty, _ => TemFiltro);
        _ = CarregarAsync();
    }

    public ObservableCollection<PreNotaLinha> Linhas { get; }
    public ICollectionView LinhasView { get; }
    public ObservableCollection<string> Motivos { get; }
    public ObservableCollection<string> Classes { get; }
    public ICommand ConfirmarCommand { get; }
    public ICommand CompararPrecosCommand { get; }
    public ICommand AplicarMotivoClasseMarcadosCommand { get; }
    public ICommand AlternarSelecaoTodosCommand { get; }
    public ICommand LimparFiltroCommand { get; }

    public bool Confirmou => _confirmou;

    public IReadOnlyList<long> NotasRepintadas { get; private set; } = [];

    public IReadOnlyList<DevolucaoItemPreNota> ItensGravados { get; private set; } = [];

    public bool PodeEditar =>
        _modo == PreNotaModo.Criacao
        || (_modo == PreNotaModo.ConfirmacaoFila && _devolucao?.PodeConcluir == true);

    public string Titulo => _modo == PreNotaModo.ConfirmacaoFila
        ? $"Confirmar itens · {_nota.NumNota} · {_nota.ApelidoLoja}"
        : $"Pré-nota · {_nota.NumNota} · {_nota.ApelidoLoja}";

    public string TextoBotaoConfirmar => _modo == PreNotaModo.ConfirmacaoFila
        ? "Salvar itens"
        : "Confirmar e devolver";

    public string TextoCancelar => PodeEditar ? "Cancelar" : "Fechar";

    public string MotivoLote
    {
        get => _motivoLote;
        set => SetProperty(ref _motivoLote, value ?? string.Empty);
    }

    public string ClasseLote
    {
        get => _classeLote;
        set => SetProperty(ref _classeLote, value ?? string.Empty);
    }

    public string FiltroTexto
    {
        get => _filtroTexto;
        set
        {
            if (!SetProperty(ref _filtroTexto, value ?? string.Empty))
                return;

            LinhasView.Refresh();
            NotificarFiltroESelecao();
        }
    }

    public bool TemFiltro => !string.IsNullOrWhiteSpace(FiltroTexto);

    public string TextoFiltroItens
    {
        get
        {
            var visiveis = LinhasVisiveis.Count();
            if (!TemFiltro)
                return visiveis == 1 ? "1 item" : $"{visiveis} itens";

            return visiveis == 0
                ? $"Nenhum item com “{FiltroTexto.Trim()}”"
                : $"{visiveis} de {Linhas.Count}";
        }
    }

    public string TextoResumo
    {
        get
        {
            var marcados = Linhas.Where(l => l.Selecionado).ToList();
            var quantidade = marcados.Sum(l => l.QuantidadeDevolver);
            var valor = marcados.Sum(l => l.QuantidadeDevolver * l.CustoNota);
            return $"{marcados.Count} marcado(s) · {quantidade:#,##0.###} un. · R$ {valor:N2}";
        }
    }

    public bool TodosSelecionados
    {
        get
        {
            var visiveis = LinhasVisiveis.ToList();
            return visiveis.Count > 0 && visiveis.All(l => l.Selecionado);
        }
    }

    private IEnumerable<PreNotaLinha> LinhasVisiveis => Linhas.Where(LinhaPassaFiltro);

    public string TextoSelecionarTodos =>
        TodosSelecionados ? "Desmarcar todos" : "Selecionar todos";

    public bool IsCarregando
    {
        get => _isCarregando;
        private set
        {
            if (!SetProperty(ref _isCarregando, value))
                return;
            ((AsyncRelayCommand)ConfirmarCommand).RaiseCanExecuteChanged();
            ((AsyncRelayCommand)CompararPrecosCommand).RaiseCanExecuteChanged();
        }
    }

    public string Mensagem
    {
        get => _mensagem;
        private set => SetProperty(ref _mensagem, value);
    }

    public string ObservacaoDevolucao
    {
        get => _observacaoDevolucao;
        private set
        {
            if (!SetProperty(ref _observacaoDevolucao, value))
                return;
            OnPropertyChanged(nameof(TemObservacaoDevolucao));
        }
    }

    public bool TemObservacaoDevolucao => !string.IsNullOrWhiteSpace(ObservacaoDevolucao);

    public string LinkPrint { get; }

    public bool TemLinkPrint => LinkPrintPendencia.Validar(LinkPrint) is null;

    public string TextoLinkPrint =>
        TemLinkPrint ? LinkPrint : "Esta pendência foi enviada sem link de print.";

    public void CopiarLink()
    {
        if (!TemLinkPrint)
        {
            Mensagem = "Esta pendência não tem link de print.";
            return;
        }

        try
        {
            Clipboard.SetText(LinkPrint);
            Mensagem = "Link do print copiado.";
        }
        catch
        {
            Mensagem = "Não foi possível copiar o link do print.";
        }
    }

    public Action? Fechar { get; set; }

    private async Task CarregarAsync()
    {
        try
        {
            IsCarregando = true;
            await CarregarObservacaoDevolucaoAsync();
            var motivos = await _repository.ListarMotivosDevolucaoAsync(somenteAtivos: true);
            Motivos.Clear();
            foreach (var motivo in motivos)
                Motivos.Add(motivo.Descricao);

            IReadOnlyList<ItemNotaSnapshot> itens =
                await ItemNotaSnapshotServico.GarantirAsync(_repository, _reader, _nota);
            var preNota = _devolucao is null
                ? []
                : await _repository.ObterItensPreNotaAsync(_devolucao.Id);
            var porSequencia = preNota.ToDictionary(i => i.Sequencia);

            if (itens.Count == 0 && preNota.Count > 0)
            {
                itens = preNota.Select(i => new ItemNotaSnapshot
                {
                    NotaFiscalId = _nota.Id,
                    Sequencia = i.Sequencia,
                    CodProd = i.CodProd,
                    NomeProd = i.NomeProd,
                    BarrasEan = i.BarrasEan,
                    QuantItemCompra = i.Quantidade,
                    CustoNota = i.CustoNota
                }).ToList();
            }

            LimparLinhas();
            foreach (var item in itens)
            {
                var linha = new PreNotaLinha(item);
                if (porSequencia.TryGetValue(item.Sequencia, out var marcado))
                {
                    linha.Selecionado = true;
                    linha.QuantidadeDevolver = marcado.Quantidade;
                    linha.Motivo = marcado.Motivo;
                    linha.Classe = marcado.Classe;
                }

                linha.PropertyChanged += OnLinhaPropertyChanged;
                Linhas.Add(linha);
            }

            PreencherLoteComValoresJaGravados();

            ((AsyncRelayCommand)ConfirmarCommand).RaiseCanExecuteChanged();
            LinhasView.Refresh();
            OnPropertyChanged(nameof(TextoResumo));
            NotificarFiltroESelecao();

            if (Linhas.Count == 0)
            {
                Mensagem = "Não há itens desta nota. Abra os itens com o VSM no ar ou sincronize o dia.";
                return;
            }

            if (!PodeEditar)
            {
                Mensagem = "Itens já confirmados nesta devolução (somente leitura).";
                return;
            }

            Mensagem = _modo == PreNotaModo.ConfirmacaoFila
                ? "Confira os produtos, quantidades, motivo e classe. Salvar mantém a devolução pendente."
                : Motivos.Count == 0
                    ? "Cadastre um motivo em Motivos de devolução antes de confirmar."
                    : "Pesquise por nome ou código de barras, marque os produtos (ou use Selecionar todos) e a quantidade. Depois aplique motivo e classe aos marcados.";
        }
        catch (Exception ex)
        {
            Mensagem = "Não foi possível carregar os itens.";
            MessageBox.Show($"Erro ao preparar a pré-nota:\n{ex.Message}", "Devolução",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            IsCarregando = false;
        }
    }

    private void LimparLinhas()
    {
        foreach (var linha in Linhas)
            linha.PropertyChanged -= OnLinhaPropertyChanged;
        Linhas.Clear();
    }

    private void OnLinhaPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(PreNotaLinha.Selecionado)
            or nameof(PreNotaLinha.QuantidadeDevolver))
        {
            OnPropertyChanged(nameof(TextoResumo));
            NotificarFiltroESelecao();
        }
    }

    private void AlternarSelecaoTodos()
    {
        var marcar = !TodosSelecionados;
        foreach (var linha in LinhasVisiveis)
            linha.Selecionado = marcar;

        OnPropertyChanged(nameof(TextoResumo));
        NotificarFiltroESelecao();
        CommandManager.InvalidateRequerySuggested();
    }

    private void NotificarFiltroESelecao()
    {
        OnPropertyChanged(nameof(TemFiltro));
        OnPropertyChanged(nameof(TextoFiltroItens));
        OnPropertyChanged(nameof(TextoSelecionarTodos));
        CommandManager.InvalidateRequerySuggested();
    }

    private bool PassaFiltro(object obj) =>
        obj is PreNotaLinha linha && LinhaPassaFiltro(linha);

    private bool LinhaPassaFiltro(PreNotaLinha linha)
    {
        var termo = FiltroTexto.Trim();
        if (string.IsNullOrEmpty(termo))
            return true;

        if (linha.NomeProd.Contains(termo, StringComparison.OrdinalIgnoreCase))
            return true;

        if (linha.CodProd.ToString().Contains(termo, StringComparison.OrdinalIgnoreCase))
            return true;

        var ean = EanNormalizer.Normalizar(linha.BarrasEan);
        var termoEan = EanNormalizer.Normalizar(termo);
        if (termoEan.Length > 0 && ean.Contains(termoEan, StringComparison.Ordinal))
            return true;

        return (linha.BarrasEan ?? string.Empty)
            .Contains(termo, StringComparison.OrdinalIgnoreCase);
    }

    private void PreencherLoteComValoresJaGravados()
    {
        var marcados = Linhas
            .Where(l => l.Selecionado && !string.IsNullOrWhiteSpace(l.Motivo))
            .ToList();

        if (marcados.Count > 0)
        {
            var motivo = marcados
                .GroupBy(l => l.Motivo.Trim(), StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(g => g.Count())
                .First()
                .Key;
            var classe = marcados
                .GroupBy(l => l.Classe.Trim(), StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(g => g.Count())
                .Select(g => g.Key)
                .FirstOrDefault(c => !string.IsNullOrWhiteSpace(c))
                ?? string.Empty;

            GarantirMotivoNaLista(motivo);
            MotivoLote = Motivos.FirstOrDefault(m =>
                string.Equals(m, motivo, StringComparison.OrdinalIgnoreCase)) ?? motivo;

            var classeLista = Classes.FirstOrDefault(c =>
                string.Equals(c, classe, StringComparison.OrdinalIgnoreCase));
            if (classeLista is not null)
                ClasseLote = classeLista;
        }

        if (string.IsNullOrWhiteSpace(MotivoLote) && Motivos.Count > 0)
            MotivoLote = Motivos[0];
        if (string.IsNullOrWhiteSpace(ClasseLote) && Classes.Count > 0)
            ClasseLote = Classes[0];
    }

    private void GarantirMotivoNaLista(string motivo)
    {
        if (string.IsNullOrWhiteSpace(motivo))
            return;
        if (Motivos.Any(m => string.Equals(m, motivo, StringComparison.OrdinalIgnoreCase)))
            return;
        Motivos.Insert(0, motivo);
    }

    private void AplicarMotivoClasseMarcados()
    {
        foreach (var linha in Linhas.Where(l => l.Selecionado))
        {
            linha.Motivo = MotivoLote;
            linha.Classe = ClasseLote;
        }
    }

    private async Task CarregarObservacaoDevolucaoAsync()
    {
        if (_devolucao is null)
        {
            ObservacaoDevolucao = string.Empty;
            return;
        }

        var historico = await _repository.ObterObservacoesDevolucaoAsync(_devolucao.Id);
        var texto = DevolucaoObservacaoHistorico.Juntar(historico);
        if (string.IsNullOrWhiteSpace(texto))
            texto = _devolucao.Observacao?.Trim() ?? string.Empty;
        ObservacaoDevolucao = texto.Trim();
    }

    private async Task ConfirmarAsync()
    {
        var erro = PreNotaValidador.Validar(Linhas);
        if (erro is not null)
        {
            MessageBox.Show(erro, "Pre-nota", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        try
        {
            IsCarregando = true;
            var escolhidos = Linhas.Where(l => l.Selecionado).Select(l => l.ParaGravacao()).ToList();
            ItensGravados = escolhidos;
            if (_modo == PreNotaModo.ConfirmacaoFila)
            {
                if (_devolucao is null)
                    throw new InvalidOperationException("Devolução não informada.");

                await _repository.ConfirmarDevolucaoComItensAsync(
                    _devolucao.Id,
                    _nota.Id,
                    escolhidos);
            }
            else
            {
                NotasRepintadas = await _repository.ConfirmarPreNotaAsync(_nota.Id, escolhidos);
            }

            _confirmou = true;
            Fechar?.Invoke();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Erro ao gravar a pré-nota:\n{ex.Message}", "Devolução",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            IsCarregando = false;
        }
    }

    private async Task CompararPrecosAsync()
    {
        try
        {
            IsCarregando = true;
            var tabelas = await _repository.ListarPrecosImportacoesAsync();
            if (tabelas.Count == 0)
            {
                MessageBox.Show(
                    "Nenhuma tabela importada. Use Tabelas de preço no menu.",
                    "Buscar preço",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            var ids = tabelas.Select(t => t.Id).ToList();
            var eans = Linhas
                .SelectMany(l => new[] { l.BarrasEan, l.BarrasEanTrib })
                .Where(EanNormalizer.EhValido)
                .ToList();
            var mapa = await _repository.ObterPrecosPorEansAsync(ids, eans);
            var verde = 0;
            var azul = 0;
            var vermelho = 0;
            var cinza = 0;
            var ambar = 0;

            foreach (var linha in Linhas)
            {
                var temEan = EanNormalizer.EhValido(linha.BarrasEan) || EanNormalizer.EhValido(linha.BarrasEanTrib);
                if (!temEan)
                {
                    linha.AplicarSemEan();
                    ambar++;
                    continue;
                }

                var escolha = ComparacaoPrecoTabela.Localizar(
                    linha.BarrasEan,
                    linha.BarrasEanTrib,
                    mapa,
                    _nota.ApelidoLoja);
                if (escolha is null)
                {
                    linha.AplicarForaDaPlanilha();
                    cinza++;
                    continue;
                }

                linha.AplicarTabela(
                    escolha.Value.Item,
                    linha.CustoNota,
                    ComparacaoPrecoTabela.NotaIncluiSt(0, _nota.ApelidoLoja),
                    string.Empty,
                    escolha.Value.PeloEanTributario);
                switch (linha.ComparacaoResultado)
                {
                    case ComparacaoPrecoValores.Verde:
                        verde++;
                        break;
                    case ComparacaoPrecoValores.AzulClaro:
                        azul++;
                        break;
                    case ComparacaoPrecoValores.Vermelho:
                        vermelho++;
                        break;
                }
            }

            var rotulo = tabelas.Count == 1 ? "1 tabela" : $"{tabelas.Count} tabelas";
            Mensagem = $"Preço ({rotulo}): {verde} verde · {azul} azul · {vermelho} vermelho · {cinza} fora · {ambar} sem EAN.";
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Erro ao comparar preços:\n{ex.Message}", "Buscar preço",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            IsCarregando = false;
        }
    }
}
