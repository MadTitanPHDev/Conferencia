using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using ConferenciaNFs.Data;
using ConferenciaNFs.Infrastructure;
using ConferenciaNFs.Models;

namespace ConferenciaNFs.ViewModels;

public sealed class DivergenciaPreNotaViewModel : ViewModelBase
{
    private readonly NotaFiscalRepository _repository;
    private readonly VsmComprasReader? _reader;
    private readonly NotaFiscal _nota;
    private readonly long? _pendenciaId;
    private bool _podeEditar = true;
    private Pessoa? _pessoaSelecionada;
    private string _observacao = string.Empty;
    private string _justificativa = string.Empty;
    private string _motivoLote = string.Empty;
    private Pessoa? _compradorLote;
    private string _filtroTexto = string.Empty;
    private string _mensagem = "Carregando itens...";
    private bool _isCarregando;
    private bool _confirmou;

    public DivergenciaPreNotaViewModel(
        NotaFiscalRepository repository,
        VsmComprasReader? reader,
        NotaFiscal nota,
        long? pendenciaId = null)
    {
        _repository = repository;
        _reader = reader;
        _nota = nota;
        _pendenciaId = pendenciaId;
        Linhas = new ObservableCollection<DivergenciaLinha>();
        LinhasView = CollectionViewSource.GetDefaultView(Linhas);
        LinhasView.Filter = PassaFiltro;
        Pessoas = new ObservableCollection<Pessoa>();
        DestinosTroca = new ObservableCollection<Pessoa>();
        Compradores = new ObservableCollection<PessoaEnvioLinha>();
        ConfirmarCommand = new AsyncRelayCommand(_ => ConfirmarAsync(), _ => PodeConfirmar);
        AplicarCompradorCommand = new RelayCommand(_ => AplicarComprador(), _ => PodeEditar && Linhas.Any(l => l.Selecionado));
        FicarCommand = new AsyncRelayCommand(_ => ResponderAsync(ficar: true), _ => PodeResponder);
        DevolverCommand = new AsyncRelayCommand(_ => ResponderAsync(ficar: false), _ => PodeResponder);
        AlternarSelecaoTodosCommand = new RelayCommand(_ => AlternarSelecaoTodos(), _ => LinhasVisiveis.Any());
        LimparFiltroCommand = new RelayCommand(_ => FiltroTexto = string.Empty, _ => TemFiltro);
        CopiarEanCommand = new RelayCommand(p => CopiarEan(p as DivergenciaLinha), p => p is DivergenciaLinha);
        CopiarLinkPrintCommand = new RelayCommand(_ => CopiarLinkPrint(), _ => TemLinkPrint);
        PassarFilaCommand = new AsyncRelayCommand(_ => PassarFilaAsync(), _ => PodePassarFila);
        _ = CarregarAsync();
    }

    public ObservableCollection<DivergenciaLinha> Linhas { get; }
    public ICollectionView LinhasView { get; }
    public ObservableCollection<Pessoa> Pessoas { get; }
    public ObservableCollection<Pessoa> DestinosTroca { get; }
    public ObservableCollection<PessoaEnvioLinha> Compradores { get; }

    public bool EscolhendoCompradores => !_pendenciaId.HasValue;
    public ICommand ConfirmarCommand { get; }
    public ICommand AplicarCompradorCommand { get; }
    public ICommand FicarCommand { get; }
    public ICommand DevolverCommand { get; }
    public ICommand AlternarSelecaoTodosCommand { get; }
    public ICommand LimparFiltroCommand { get; }
    public ICommand CopiarEanCommand { get; }
    public ICommand CopiarLinkPrintCommand { get; }
    public ICommand PassarFilaCommand { get; }

    private DivergenciaLinha? _linhaSelecionada;

    public DivergenciaLinha? LinhaSelecionada
    {
        get => _linhaSelecionada;
        set => SetProperty(ref _linhaSelecionada, value);
    }

    public bool Confirmou => _confirmou;
    public string PessoaDestino { get; private set; } = string.Empty;
    public string ItensEnviados { get; private set; } = string.Empty;
    public string ItensEnviadosDetalhe { get; private set; } = string.Empty;
    public string ObservacaoEnviada { get; private set; } = string.Empty;
    public Action? Fechar { get; set; }

    public string Titulo => $"Divergência · {_nota.NumNota} · {_nota.ApelidoLoja}";

    public bool PodeEditar
    {
        get => _podeEditar;
        private set
        {
            if (!SetProperty(ref _podeEditar, value))
                return;
            OnPropertyChanged(nameof(TextoBotaoConfirmar));
            OnPropertyChanged(nameof(TextoCancelar));
            OnPropertyChanged(nameof(MostrarResposta));
            ((AsyncRelayCommand)ConfirmarCommand).RaiseCanExecuteChanged();
            ((AsyncRelayCommand)FicarCommand).RaiseCanExecuteChanged();
            ((AsyncRelayCommand)DevolverCommand).RaiseCanExecuteChanged();
            ((AsyncRelayCommand)PassarFilaCommand).RaiseCanExecuteChanged();
        }
    }

    public string TextoBotaoConfirmar => _pendenciaId.HasValue
        ? "Salvar"
        : "Enviar e deixar amarelo";

    public bool MostrarResposta => _pendenciaId.HasValue && PodeEditar;

    public bool MostrarLinkPrint => _pendenciaId.HasValue;

    public string MensagemResultado { get; private set; } = string.Empty;

    public string TextoRemetente { get; private set; } = string.Empty;

    public string TextoPassagem { get; private set; } = string.Empty;

    private long _pessoaDonaId;
    private Pessoa? _destinoTroca;

    public Pessoa? DestinoTroca
    {
        get => _destinoTroca;
        set
        {
            if (!SetProperty(ref _destinoTroca, value))
                return;
            ((AsyncRelayCommand)PassarFilaCommand).RaiseCanExecuteChanged();
        }
    }

    private bool PodePassarFila =>
        MostrarResposta
        && !IsCarregando
        && DestinoTroca is { Id: > 0 }
        && DestinoTroca.Id != _pessoaDonaId;

    public string TextoDistribuidora { get; private set; } = string.Empty;

    public string EnviadoPorNome { get; private set; } = string.Empty;

    public string TextoCancelar => PodeEditar ? "Cancelar" : "Fechar";

    private bool PodeConfirmar =>
        PodeEditar
        && !IsCarregando
        && Linhas.Any(l => l.Selecionado)
        && (_pendenciaId.HasValue
            ? PessoaSelecionada is not null
            : Linhas.Any(l => l.CompradorId > 0) && TemLinkPrint);

    private bool PodeResponder =>
        PodeEditar
        && _pendenciaId.HasValue
        && !IsCarregando
        && Linhas.Count > 0
        && PessoaSelecionada is not null
        && RespostaPendenciaEfeito.ValidarJustificativa(Justificativa) is null;

    public Pessoa? CompradorLote
    {
        get => _compradorLote;
        set => SetProperty(ref _compradorLote, value);
    }

    public string MotivoLote
    {
        get => _motivoLote;
        set => SetProperty(ref _motivoLote, value ?? string.Empty);
    }

    public Pessoa? PessoaSelecionada
    {
        get => _pessoaSelecionada;
        set
        {
            if (!SetProperty(ref _pessoaSelecionada, value))
                return;
            ((AsyncRelayCommand)ConfirmarCommand).RaiseCanExecuteChanged();
        }
    }

    public string Observacao
    {
        get => _observacao;
        set => SetProperty(ref _observacao, value ?? string.Empty);
    }

    private string _linkPrint = string.Empty;

    public string LinkPrint
    {
        get => _linkPrint;
        set
        {
            if (!SetProperty(ref _linkPrint, value ?? string.Empty))
                return;

            OnPropertyChanged(nameof(TemLinkPrint));
            OnPropertyChanged(nameof(TextoLinkPrint));
            ((AsyncRelayCommand)ConfirmarCommand).RaiseCanExecuteChanged();
            ((RelayCommand)CopiarLinkPrintCommand).RaiseCanExecuteChanged();
        }
    }

    public bool TemLinkPrint => LinkPrintPendencia.Validar(LinkPrint) is null;

    public string TextoLinkPrint =>
        TemLinkPrint ? LinkPrint.Trim() : "Esta pendência foi enviada sem link de print.";

    public string Justificativa
    {
        get => _justificativa;
        set
        {
            if (!SetProperty(ref _justificativa, value ?? string.Empty))
                return;

            ((AsyncRelayCommand)FicarCommand).RaiseCanExecuteChanged();
            ((AsyncRelayCommand)DevolverCommand).RaiseCanExecuteChanged();
            ((AsyncRelayCommand)PassarFilaCommand).RaiseCanExecuteChanged();
        }
    }

    public string FiltroTexto
    {
        get => _filtroTexto;
        set
        {
            if (!SetProperty(ref _filtroTexto, value ?? string.Empty))
                return;
            LinhasView.Refresh();
            NotificarFiltro();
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
                ? $"Nenhum item com \"{FiltroTexto.Trim()}\""
                : $"{visiveis} de {Linhas.Count}";
        }
    }

    public string TextoResumo
    {
        get
        {
            var marcados = Linhas.Where(l => l.Selecionado).ToList();
            var quantidade = marcados.Sum(l => l.Quantidade);
            var valor = marcados.Sum(l => l.TotalItem);
            return $"{marcados.Count} marcado(s) · {quantidade:#,##0.###} un. · R$ {valor:N2}";
        }
    }

    public string TextoSelecionarTodos =>
        LinhasVisiveis.Any() && LinhasVisiveis.All(l => l.Selecionado)
            ? "Desmarcar todos"
            : "Selecionar todos";

    public bool IsCarregando
    {
        get => _isCarregando;
        private set
        {
            if (!SetProperty(ref _isCarregando, value))
                return;
            ((AsyncRelayCommand)ConfirmarCommand).RaiseCanExecuteChanged();
            ((AsyncRelayCommand)FicarCommand).RaiseCanExecuteChanged();
            ((AsyncRelayCommand)DevolverCommand).RaiseCanExecuteChanged();
            ((AsyncRelayCommand)PassarFilaCommand).RaiseCanExecuteChanged();
        }
    }

    public string Mensagem
    {
        get => _mensagem;
        private set => SetProperty(ref _mensagem, value);
    }

    private IEnumerable<DivergenciaLinha> LinhasVisiveis => Linhas.Where(LinhaPassaFiltro);

    private async Task CarregarAsync()
    {
        try
        {
            IsCarregando = true;
            PendenciaCompraResumo? gravada = _pendenciaId is long id
                ? await _repository.ObterPendenciaAsync(id)
                : null;
            PodeEditar = gravada is null || PendenciaConferenciaLeitura.ApareceNaLista(gravada.StatusPendencia);

            var pessoas = await _repository.ListarPessoasAsync(somenteAtivos: true);
            Pessoas.Clear();
            foreach (var pessoa in pessoas)
            {
                Pessoas.Add(pessoa);
                var linhaPessoa = new PessoaEnvioLinha(pessoa.Id, pessoa.Nome);
                linhaPessoa.PropertyChanged += (_, _) =>
                    ((AsyncRelayCommand)ConfirmarCommand).RaiseCanExecuteChanged();
                Compradores.Add(linhaPessoa);
            }
            if (gravada is { PessoaId: > 0 }
                && Pessoas.All(p => p.Id != gravada.PessoaId))
            {
                Pessoas.Insert(0, new Pessoa
                {
                    Id = gravada.PessoaId,
                    Nome = gravada.PessoaNome,
                    Ativo = false
                });
            }

            DestinosTroca.Clear();
            var donaId = gravada?.PessoaId ?? 0;
            foreach (var pessoa in Pessoas.Where(p => p.Ativo && p.Id != donaId))
                DestinosTroca.Add(pessoa);

            var foto = await ItemNotaSnapshotServico.GarantirAsync(_repository, _reader, _nota);
            var fotoPorSequencia = foto.ToDictionary(i => i.Sequencia);

            foreach (var linha in Linhas)
                linha.PropertyChanged -= OnLinhaPropertyChanged;
            Linhas.Clear();

            if (gravada is not null)
            {
                foreach (var marcado in gravada.Itens.OrderBy(i => i.Sequencia))
                {
                    var baseItem = fotoPorSequencia.TryGetValue(marcado.Sequencia, out var daNota)
                        ? daNota
                        : new ItemNotaSnapshot
                        {
                            NotaFiscalId = _nota.Id,
                            Sequencia = marcado.Sequencia,
                            CodProd = marcado.CodProd,
                            NomeProd = marcado.NomeProd,
                            BarrasEan = marcado.BarrasEan,
                            QuantItemCompra = marcado.Quantidade,
                            CustoNota = marcado.CustoNota
                        };
                    var linha = new DivergenciaLinha(baseItem)
                    {
                        Selecionado = true,
                        Quantidade = marcado.Quantidade
                    };
                    linha.DefinirComprador(gravada.PessoaId, gravada.PessoaNome, marcado.Motivo);
                    linha.PropertyChanged += OnLinhaPropertyChanged;
                    Linhas.Add(linha);
                }
            }
            else
            {
                foreach (var item in foto)
                {
                    var linha = new DivergenciaLinha(item);
                    linha.PropertyChanged += OnLinhaPropertyChanged;
                    Linhas.Add(linha);
                }
            }

            if (gravada is not null)
            {
                Observacao = gravada.Observacao;
                LinkPrint = gravada.LinkPrint;
                PessoaSelecionada = Pessoas.FirstOrDefault(p => p.Id == gravada.PessoaId);
                _pessoaDonaId = gravada.PessoaId;
                EnviadoPorNome = gravada.EnviadoPorNome;
                TextoPassagem = string.IsNullOrWhiteSpace(gravada.TransferidaDeNome)
                    ? string.Empty
                    : $"Passada de {gravada.TransferidaDeNome.Trim()}.";
                TextoDistribuidora = string.IsNullOrWhiteSpace(gravada.NomeDistribuidora)
                    ? TextoExibicao.Limpar(_nota.NomeForn)
                    : TextoExibicao.Limpar(gravada.NomeDistribuidora);
                TextoRemetente = string.IsNullOrWhiteSpace(gravada.EnviadoPorNome)
                    ? string.Empty
                    : $"Enviado por {gravada.EnviadoPorNome}";
            }
            else
            {
                var remetente = Pessoas.FirstOrDefault(p => p.Id == AppSettingsStore.Instance.Data.PessoaIdNestePc);
                EnviadoPorNome = remetente?.Nome ?? string.Empty;
                TextoRemetente = remetente is null
                    ? "Escolha quem usa este PC no menu antes de enviar."
                    : $"Você está enviando como {remetente.Nome}";
            }

            OnPropertyChanged(nameof(TextoRemetente));
            OnPropertyChanged(nameof(TextoPassagem));
            OnPropertyChanged(nameof(TextoDistribuidora));

            await PreencherComparacaoPedidoAsync(foto);
            OnPropertyChanged(nameof(TextoResumo));
            NotificarFiltro();

            if (!PodeEditar)
            {
                Mensagem = "Divergência concluída. Itens em somente leitura.";
                return;
            }

            if (Pessoas.Count == 0)
            {
                Mensagem = "Cadastre uma pessoa em Pessoas antes de enviar.";
                return;
            }

            if (Linhas.Count == 0)
            {
                Mensagem = "Não há itens desta nota. Abra os itens com o VSM no ar ou sincronize o dia.";
                return;
            }

            Mensagem = _pendenciaId.HasValue
                ? "Somente os itens enviados nesta pendência."
                : "Marque os produtos, a quantidade e um ou mais compradores. A nota continua na conferência, em amarelo.";
        }
        catch (Exception ex)
        {
            Mensagem = "Não foi possível carregar a divergência.";
            MessageBox.Show($"Erro ao preparar a divergência:\n{ex.Message}", "Divergência",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            IsCarregando = false;
        }
    }

    private async Task PreencherComparacaoPedidoAsync(IReadOnlyList<ItemNotaSnapshot> foto)
    {
        var porProduto = new Dictionary<int, ComparacaoProdutoPedido>();
        var codCompra = _nota.CodCompra ?? foto.Select(i => i.CodCompra ?? 0).FirstOrDefault(c => c > 0);

        if (_reader is not null && codCompra > 0)
        {
            try
            {
                var comparacoes = await _reader.ListarComparacaoPedidosAsync(codCompra);
                foreach (var item in comparacoes)
                    porProduto[item.CodProd] = item;
            }
            catch
            {
                // Sem o VSM, a linha ainda mostra o desconto gravado na foto da nota.
            }
        }

        foreach (var linha in Linhas)
        {
            if (!porProduto.TryGetValue(linha.CodProd, out var comparacao))
            {
                comparacao = new ComparacaoProdutoPedido
                {
                    CodProd = linha.CodProd,
                    QtdNota = linha.QuantidadeNota,
                    ValorItem = linha.Item.ValorItemCompra,
                    DescontoNota = linha.Item.Desconto,
                    PrecoUnitarioNota = linha.CustoNota
                };
            }

            linha.DefinirComparacaoPedido(ComparacaoPedidoNota.Exibir(comparacao));
        }

        if (LinhaSelecionada is null)
            LinhaSelecionada = Linhas.FirstOrDefault();
    }

    private void OnLinhaPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DivergenciaLinha.Selecionado) or nameof(DivergenciaLinha.Quantidade))
        {
            OnPropertyChanged(nameof(TextoResumo));
            NotificarFiltro();
        }
    }

    public bool CopiarEanDaSelecionada() => CopiarEan(LinhaSelecionada);

    private bool CopiarEan(DivergenciaLinha? linha)
    {
        if (linha is null)
            return false;

        var ean = linha.EanParaCopiar;
        if (!EanNormalizer.EhValido(ean))
        {
            Mensagem = $"{linha.NomeProd} não tem código de barras para copiar.";
            return false;
        }

        try
        {
            Clipboard.SetText(ean);
            Mensagem = $"Código {ean} copiado.";
            return true;
        }
        catch
        {
            Mensagem = "Não foi possível copiar o código de barras.";
            return false;
        }
    }

    private async Task PassarFilaAsync()
    {
        if (_pendenciaId is not long pendenciaId || DestinoTroca is not { Id: > 0 } destino)
            return;

        var confirmar = MessageBox.Show(
            $"A nota {_nota.NumNota} passa para {destino.Nome}.\n\nEla continua amarela, com os mesmos itens, motivo, remetente e link do print.",
            "Passar divergência",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (confirmar != MessageBoxResult.Yes)
            return;

        try
        {
            IsCarregando = true;
            await _repository.TransferirPendenciaAbertaAsync(pendenciaId, destino.Id);
            MensagemResultado = $"Nota {_nota.NumNota} passou para {destino.Nome}.";
            _confirmou = true;
            Fechar?.Invoke();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Erro ao passar a divergência:\n{ex.Message}", "Divergência",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            IsCarregando = false;
        }
    }

    public void CopiarLinkDaResposta() => CopiarLinkPrint();

    private void CopiarLinkPrint()
    {
        if (!TemLinkPrint)
            return;

        try
        {
            Clipboard.SetText(LinkPrint.Trim());
            Mensagem = "Link do print copiado.";
        }
        catch
        {
            Mensagem = "Não foi possível copiar o link do print.";
        }
    }

    private void AlternarSelecaoTodos()
    {
        var marcar = !LinhasVisiveis.All(l => l.Selecionado);
        foreach (var linha in LinhasVisiveis)
            linha.Selecionado = marcar;
        OnPropertyChanged(nameof(TextoResumo));
        NotificarFiltro();
    }

    private void NotificarFiltro()
    {
        OnPropertyChanged(nameof(TemFiltro));
        OnPropertyChanged(nameof(TextoFiltroItens));
        OnPropertyChanged(nameof(TextoSelecionarTodos));
        CommandManager.InvalidateRequerySuggested();
    }

    private bool PassaFiltro(object obj) => obj is DivergenciaLinha linha && LinhaPassaFiltro(linha);

    private bool LinhaPassaFiltro(DivergenciaLinha linha)
    {
        var termo = FiltroTexto.Trim();
        if (termo.Length == 0)
            return true;

        if (linha.NomeProd.Contains(termo, StringComparison.OrdinalIgnoreCase))
            return true;
        if (linha.CodProd.ToString().Contains(termo, StringComparison.OrdinalIgnoreCase))
            return true;

        var ean = EanNormalizer.Normalizar(linha.BarrasEan);
        var termoEan = EanNormalizer.Normalizar(termo);
        if (termoEan.Length > 0 && ean.Contains(termoEan, StringComparison.Ordinal))
            return true;

        return (linha.BarrasEan ?? string.Empty).Contains(termo, StringComparison.OrdinalIgnoreCase);
    }

    private void AplicarComprador()
    {
        if (CompradorLote is null)
        {
            MessageBox.Show("Escolha o comprador.", "Divergência",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (string.IsNullOrWhiteSpace(MotivoLote))
        {
            MessageBox.Show("Escreva o motivo.", "Divergência",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var marcados = Linhas.Where(l => l.Selecionado).ToList();
        if (marcados.Count == 0)
        {
            MessageBox.Show("Marque ao menos um item.", "Divergência",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        foreach (var linha in marcados)
            linha.DefinirComprador(CompradorLote.Id, CompradorLote.Nome, MotivoLote.Trim());

        ((AsyncRelayCommand)ConfirmarCommand).RaiseCanExecuteChanged();
        Mensagem = $"{marcados.Count} item(ns) para {CompradorLote.Nome}.";
    }

    private async Task ResponderAsync(bool ficar)
    {
        if (_pendenciaId is not long pendenciaId)
            return;

        var erroJustificativa = RespostaPendenciaEfeito.ValidarJustificativa(Justificativa);
        if (erroJustificativa is not null)
        {
            MessageBox.Show(erroJustificativa, "Divergência",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var confirmar = MessageBox.Show(
            ficar
                ? $"A nota {_nota.NumNota} volta para Verde, com a observação desta divergência.\n\nA pendência fica concluída e não é apagada."
                : $"A nota {_nota.NumNota} entra na fila de devoluções com os itens marcados.\n\nA pendência fica concluída como devolvida e não é apagada.",
            ficar ? "Ficar com a divergência" : "Devolver",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirmar != MessageBoxResult.Yes)
            return;

        var pessoaId = PessoaSelecionada?.Id ?? 0;
        var erro = DivergenciaValidador.Validar(Linhas, pessoaId);
        if (erro is not null)
        {
            MessageBox.Show(erro, "Divergência", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        try
        {
            IsCarregando = true;
            var escolhidos = Linhas.Where(l => l.Selecionado).Select(l => l.ParaGravacao()).ToList();
            await _repository.RegistrarPendenciaDivergenciaAsync(
                _nota.Id,
                pessoaId,
                Observacao,
                escolhidos);
            var status = await _repository.ResponderPendenciaAsync(
                pendenciaId,
                ficar,
                Justificativa.Trim());
            MensagemResultado = status == StatusConferenciaValues.Amarelo
                ? $"Resposta gravada. A nota {_nota.NumNota} continua amarela até os outros compradores responderem."
                : ficar
                    ? $"Nota {_nota.NumNota} voltou para Verde."
                    : status == StatusConferenciaValues.Laranja
                        ? $"A mesma compra já estava na fila. A nota {_nota.NumNota} ficou como já vista."
                        : $"Nota {_nota.NumNota} entrou na fila de devoluções.";
            _confirmou = true;
            Fechar?.Invoke();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Erro ao responder a divergência:\n{ex.Message}", "Divergência",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            IsCarregando = false;
        }
    }

    private async Task ConfirmarAsync()
    {
        if (!PodeEditar)
            return;

        if (_pendenciaId.HasValue)
        {
            var pessoaId = PessoaSelecionada?.Id ?? 0;
            var erroAtual = DivergenciaValidador.Validar(Linhas, pessoaId);
            if (erroAtual is not null)
            {
                MessageBox.Show(erroAtual, "Divergência", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
        }
        else
        {
            var erroEnvio = DivergenciaValidador.ValidarAtribuidos(Linhas);
            if (erroEnvio is not null)
            {
                MessageBox.Show(erroEnvio, "Divergência", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var erroLink = LinkPrintPendencia.Validar(LinkPrint);
            if (erroLink is not null)
            {
                MessageBox.Show(erroLink, "Divergência", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
        }

        try
        {
            IsCarregando = true;
            if (_pendenciaId.HasValue)
            {
                var escolhidos = Linhas.Where(l => l.Selecionado).Select(l => l.ParaGravacao()).ToList();
                await _repository.RegistrarPendenciaDivergenciaAsync(
                    _nota.Id,
                    PessoaSelecionada!.Id,
                    Observacao,
                    escolhidos);
                PessoaDestino = PessoaSelecionada.Nome;
                ItensEnviados = PendenciaConferenciaLeitura.TextoItens(escolhidos);
                ItensEnviadosDetalhe = PendenciaConferenciaLeitura.TextoItensDetalhe(escolhidos);
                ObservacaoEnviada = Observacao.Trim();
            }
            else
            {
                var link = LinkPrint.Trim();
                var grupos = Linhas.Where(l => l.CompradorId > 0).GroupBy(l => l.CompradorId).ToList();
                foreach (var grupo in grupos)
                {
                    var escolhidos = grupo.Select(l => l.ParaGravacao()).ToList();
                    var motivos = string.Join(" · ", grupo.Select(l => l.Motivo.Trim()).Where(m => m.Length > 0).Distinct());
                    await _repository.RegistrarPendenciaDivergenciaAsync(
                        _nota.Id,
                        grupo.Key,
                        motivos,
                        escolhidos,
                        AppSettingsStore.Instance.Data.PessoaIdNestePc,
                        link);
                }

                PessoaDestino = string.Join(", ", grupos.Select(g => g.First().CompradorNome).Distinct());
                var enviados = Linhas.Where(l => l.CompradorId > 0).Select(l => l.ParaGravacao()).ToList();
                ItensEnviados = PendenciaConferenciaLeitura.TextoItens(enviados);
                ItensEnviadosDetalhe = PendenciaConferenciaLeitura.TextoItensDetalhe(enviados);
                ObservacaoEnviada = string.Join(
                    " | ",
                    enviados.Select(i => (i.Motivo ?? string.Empty).Trim()).Where(m => m.Length > 0).Distinct());
            }

            _confirmou = true;
            Fechar?.Invoke();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Erro ao gravar a divergência:\n{ex.Message}", "Divergência",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            IsCarregando = false;
        }
    }
}

public sealed class PessoaEnvioLinha : ViewModelBase
{
    private bool _selecionada;

    public PessoaEnvioLinha(long id, string nome)
    {
        Id = id;
        Nome = nome;
    }

    public long Id { get; }
    public string Nome { get; }

    public bool Selecionada
    {
        get => _selecionada;
        set => SetProperty(ref _selecionada, value);
    }
}
