using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using ConferenciaNFs.Data;
using ConferenciaNFs.Infrastructure;
using ConferenciaNFs.Models;
using ConferenciaNFs.Views;
using Microsoft.Win32;

namespace ConferenciaNFs.ViewModels;

public sealed class DashboardViewModel : ViewModelBase, IDisposable
{
    private static readonly TimeSpan IntervaloSyncVsm = TimeSpan.FromMinutes(30);

    private readonly NotaFiscalRepository _repository;
    private readonly VsmSyncService? _syncVsm;
    private DispatcherTimer? _timerSyncVsm;
    private DispatcherTimer? _timerAvisoPendencia;
    private readonly HashSet<long> _pendenciasConhecidas = [];
    private readonly HashSet<long> _resolucoesConhecidas = [];
    private bool _restaurandoPessoaNestePc;
    private bool _avisoPendenciaJaLeu;
    private bool _resolucaoJaLeu;
    private bool _avisoPendenciaEmCurso;
    private DateTime _lembretePendenciaAbriuEm = DateTime.Now;
    private bool _isCarregando;
    private bool _estaSincronizando;
    private bool _estaVazio = true;
    private string _mensagemStatus = "Importe um CSV ou sincronize o VSM para começar.";
    private DateTime? _dataInicio;
    private DateTime? _dataFim;
    private IReadOnlyList<string> _diasAtivos = [];
    private CancellationTokenSource? _ctsCarregamento;
    private bool _suspenderCarregamento;
    private bool _herancaStatusImportacao;
    private int _totalPendencias;
    private int _totalNotasNovas;
    private int _totalNotas;
    private PaginaAtiva _pagina = PaginaAtiva.Hoje;
    private ConferenciaViewModel? _conferenciaAtual;
    private DevolucoesViewModel? _devolucoesAtual;
    private PendenciasCompraViewModel? _pendenciasAtual;
    private double _progressoSync;

    private enum PaginaAtiva
    {
        Hoje,
        Conferencia,
        Devolucoes,
        Pendencias
    }

    public DashboardViewModel(NotaFiscalRepository repository, VsmSyncService? syncVsm = null)
    {
        _repository = repository;
        _syncVsm = syncVsm;
        Lojas = new ObservableCollection<LojaPendencia>();
        PessoasCadastro = new ObservableCollection<Pessoa>();

        (_dataInicio, _dataFim) = IntervaloDeAbertura();

        ImportarCsvCommand = new AsyncRelayCommand(_ => ImportarCsvAsync());
        SincronizarVsmCommand = new AsyncRelayCommand(_ => SincronizarVsmManualAsync(), _ => PodeSincronizarVsm);
        AtualizarCommand = new AsyncRelayCommand(_ => InicializarAsync());
        AbrirConferenciaCommand = new RelayCommand(AbrirConferencia, param => param is LojaPendencia);
        GerenciarLojasCommand = new RelayCommand(GerenciarLojas);
        GerenciarDistribuidorasCommand = new RelayCommand(GerenciarDistribuidoras);
        ImportarDistribuidorasCommand = new AsyncRelayCommand(_ => ImportarDistribuidorasAsync());
        GerenciarPrecosCommand = new RelayCommand(GerenciarPrecos);
        GerenciarMotivosCommand = new RelayCommand(GerenciarMotivos);
        GerenciarPessoasCommand = new RelayCommand(GerenciarPessoas);
        DevolucoesCommand = new RelayCommand(AbrirDevolucoes);
        PendenciasCompraCommand = new RelayCommand(AbrirPendencias);
        VoltarHojeCommand = new RelayCommand(_ => VoltarHoje());
        PesquisarNotaCommand = new RelayCommand(PesquisarNota);
        PesquisarProdutoCommand = new RelayCommand(PesquisarProduto);
        ConsultaCmedCommand = new RelayCommand(AbrirConsultaCmed);
        AlertasItemCommand = new RelayCommand(AbrirAlertasItem);
        CompradoresCommand = new RelayCommand(AbrirCompradores);
        ExportarTodasCommand = new AsyncRelayCommand(_ => ExportarTodasAsync(), _ => PodeExportarTodas);
        RecalcularHerancaDiaCommand = new AsyncRelayCommand(
            _ => RecalcularHerancaDiaAsync(),
            _ => PodeRecalcularHerancaDia);
        MigrarSqliteCommand = new AsyncRelayCommand(_ => MigrarSqliteAsync());
        PresetOntemCommand = new RelayCommand(_ => AplicarPresetOntem());
        PresetDesdeSabadoCommand = new RelayCommand(_ => AplicarPresetDesdeSabado());
        PresetHojeCommand = new RelayCommand(_ => AplicarPresetHoje());
        BuscarAtualizacaoCommand = new AsyncRelayCommand(_ => BuscarAtualizacaoAsync());

        _ = InicializarAsync();
    }

    private bool IntervaloPronto => DataCompraParser.IntervaloValido(DataInicio, DataFim);

    private bool PodeExportarTodas =>
        IntervaloPronto && !EstaVazio && !IsCarregando;

    private bool PodeRecalcularHerancaDia =>
        HerancaStatusImportacao && IntervaloPronto && !EstaVazio && !IsCarregando;

    public ObservableCollection<LojaPendencia> Lojas { get; }
    public ObservableCollection<Pessoa> PessoasCadastro { get; }

    public Pessoa? PessoaNestePc
    {
        get => PessoasCadastro.FirstOrDefault(p => p.Id == AppSettingsStore.Instance.Data.PessoaIdNestePc);
        set
        {
            if (_restaurandoPessoaNestePc)
                return;

            var id = value?.Id ?? 0;
            if (AppSettingsStore.Instance.Data.PessoaIdNestePc == id)
                return;

            AppSettingsStore.Instance.Data.PessoaIdNestePc = id;
            AppSettingsStore.Instance.Salvar();
            OnPropertyChanged();
            _avisoPendenciaJaLeu = false;
            _resolucaoJaLeu = false;
            _pendenciasConhecidas.Clear();
            _resolucoesConhecidas.Clear();
            _lembretePendenciaAbriuEm = DateTime.Now;
            _ = VerificarAvisosPendenciaAsync();
        }
    }

    public int VolumeNotificacao
    {
        get => AvisoPendenciaSom.NormalizarPercentual(AppSettingsStore.Instance.Data.VolumeNotificacao);
        set
        {
            var limitado = AvisoPendenciaSom.NormalizarPercentual(value);
            if (AppSettingsStore.Instance.Data.VolumeNotificacao == limitado)
                return;

            AppSettingsStore.Instance.Data.VolumeNotificacao = limitado;
            AppSettingsStore.Instance.Salvar();
            OnPropertyChanged();
        }
    }

    public DateTime? DataInicio
    {
        get => _dataInicio;
        set => AlterarIntervalo(value, _dataFim, inicioMudou: true);
    }

    public DateTime? DataFim
    {
        get => _dataFim;
        set => AlterarIntervalo(_dataInicio, value, inicioMudou: false);
    }

    public string DataSelecionadaTexto =>
        IntervaloPronto
            ? DataCompraParser.FormatarIntervalo(DataInicio!.Value, DataFim!.Value)
            : "Intervalo inválido";

    public string TituloPagina
    {
        get
        {
            if (_pagina == PaginaAtiva.Conferencia && _conferenciaAtual is not null)
                return _conferenciaAtual.TituloConferencia;

            if (_pagina == PaginaAtiva.Devolucoes)
                return "Fila de devoluções";

            if (_pagina == PaginaAtiva.Pendencias)
                return "Divergências enviadas";

            return IntervaloPronto
                ? $"Conferência {DataSelecionadaTexto}"
                : "Conferência";
        }
    }

    public string ResumoPagina =>
        IntervaloPronto
            ? $"{_totalPendencias} com pendências · {_totalNotasNovas} novas · {_totalNotas} notas"
            : string.Empty;

    public bool IsCarregando
    {
        get => _isCarregando;
        private set
        {
            if (!SetProperty(ref _isCarregando, value))
                return;

            AtualizarComandosDoDia();
        }
    }

    public bool EstaVazio
    {
        get => _estaVazio;
        private set
        {
            if (!SetProperty(ref _estaVazio, value))
                return;

            AtualizarComandosDoDia();
            NotificarVisibilidadePainelHoje();
        }
    }

    public string MensagemStatus
    {
        get => _mensagemStatus;
        private set => SetProperty(ref _mensagemStatus, value);
    }

    public bool EstaSincronizando
    {
        get => _estaSincronizando;
        private set
        {
            if (!SetProperty(ref _estaSincronizando, value))
                return;

            AtualizarComandosDoDia();
        }
    }

    public double ProgressoSync
    {
        get => _progressoSync;
        private set => SetProperty(ref _progressoSync, value);
    }

    public bool MostrarPainelHoje => _pagina == PaginaAtiva.Hoje;

    public bool MostrarConferencia =>
        _pagina == PaginaAtiva.Conferencia && _conferenciaAtual is not null;

    public bool MostrarDevolucoes =>
        _pagina == PaginaAtiva.Devolucoes && _devolucoesAtual is not null;

    public bool MostrarPendencias =>
        _pagina == PaginaAtiva.Pendencias && _pendenciasAtual is not null;

    public bool MostrarEmptyHoje => MostrarPainelHoje && EstaVazio;

    public bool MostrarCardsHoje => MostrarPainelHoje && !EstaVazio;

    public ConferenciaViewModel? ConferenciaAtual
    {
        get => _conferenciaAtual;
        private set
        {
            if (!SetProperty(ref _conferenciaAtual, value))
                return;

            OnPropertyChanged(nameof(MostrarConferencia));
            OnPropertyChanged(nameof(TituloPagina));
            OnPropertyChanged(nameof(ResumoPagina));
        }
    }

    public DevolucoesViewModel? DevolucoesAtual
    {
        get => _devolucoesAtual;
        private set
        {
            if (!SetProperty(ref _devolucoesAtual, value))
                return;

            OnPropertyChanged(nameof(MostrarDevolucoes));
            OnPropertyChanged(nameof(MostrarPendencias));
            OnPropertyChanged(nameof(TituloPagina));
            OnPropertyChanged(nameof(ResumoPagina));
        }
    }

    public PendenciasCompraViewModel? PendenciasAtual
    {
        get => _pendenciasAtual;
        private set
        {
            if (!SetProperty(ref _pendenciasAtual, value))
                return;

            OnPropertyChanged(nameof(MostrarPendencias));
            OnPropertyChanged(nameof(TituloPagina));
            OnPropertyChanged(nameof(ResumoPagina));
        }
    }

    public bool HerancaStatusImportacao
    {
        get => _herancaStatusImportacao;
        set
        {
            if (!SetProperty(ref _herancaStatusImportacao, value))
                return;

            AtualizarComandosDoDia();
            _ = SalvarHerancaStatusImportacaoAsync(value);
        }
    }

    public bool SyncVsmDisponivel => _syncVsm is not null;

    public bool MostrarBotaoSincronizarVsm =>
        PoliticaSyncVsm.DeveSincronizar(SyncVsmDisponivel, SincronizarVsmNestePc);

    public bool SincronizarVsmNestePc
    {
        get => AppSettingsStore.Instance.Data.SincronizarVsm;
        set
        {
            if (AppSettingsStore.Instance.Data.SincronizarVsm == value)
                return;

            AppSettingsStore.Instance.Data.SincronizarVsm = value;
            AppSettingsStore.Instance.Salvar();
            OnPropertyChanged();
            OnPropertyChanged(nameof(MostrarBotaoSincronizarVsm));
            AtualizarComandosDoDia();

            if (value)
            {
                IniciarTimerSyncVsm();
                _ = ExecutarCargaAsync(exibirErroSync: false);
            }
            else
            {
                PararTimerSyncVsm();
            }
        }
    }

    public ICommand ImportarCsvCommand { get; }
    public ICommand SincronizarVsmCommand { get; }
    public ICommand AtualizarCommand { get; }
    public ICommand AbrirConferenciaCommand { get; }
    public ICommand GerenciarLojasCommand { get; }
    public ICommand GerenciarDistribuidorasCommand { get; }
    public ICommand ImportarDistribuidorasCommand { get; }
    public ICommand GerenciarPrecosCommand { get; }
    public ICommand GerenciarMotivosCommand { get; }
    public ICommand GerenciarPessoasCommand { get; }
    public ICommand DevolucoesCommand { get; }
    public ICommand PendenciasCompraCommand { get; }
    public ICommand VoltarHojeCommand { get; }
    public ICommand PesquisarNotaCommand { get; }
    public ICommand PesquisarProdutoCommand { get; }
    public ICommand CompradoresCommand { get; }
    public ICommand ConsultaCmedCommand { get; }
    public ICommand AlertasItemCommand { get; }
    public ICommand ExportarTodasCommand { get; }
    public ICommand RecalcularHerancaDiaCommand { get; }
    public ICommand MigrarSqliteCommand { get; }
    public ICommand PresetOntemCommand { get; }
    public ICommand PresetDesdeSabadoCommand { get; }
    public ICommand PresetHojeCommand { get; }
    public ICommand BuscarAtualizacaoCommand { get; }

    public string VersaoInstalada => AppUpdateService.ObterVersaoInstalada();

    /// <summary>
    /// Retoma o intervalo da sessao anterior, mas so enquanto ele ainda termina hoje.
    /// Virado o dia, o ponto de partida volta a ser o dia anterior.
    /// </summary>
    private static (DateTime inicio, DateTime fim) IntervaloDeAbertura()
    {
        var padrao = DataCompraParser.DiaPadraoAbertura();
        var dados = AppSettingsStore.Instance.Data;

        var inicio = DataCompraParser.TentarConverter(dados.UltimoIntervaloInicio);
        var fim = DataCompraParser.TentarConverter(dados.UltimoIntervaloFim);

        if (fim?.Date != DateTime.Today || !DataCompraParser.IntervaloValido(inicio, fim))
            return (padrao, padrao);

        return (inicio!.Value.Date, fim.Value.Date);
    }

    private void SalvarIntervaloEscolhido()
    {
        var dados = AppSettingsStore.Instance.Data;
        dados.UltimoIntervaloInicio = _dataInicio.HasValue
            ? DataCompraParser.Formatar(_dataInicio.Value)
            : string.Empty;
        dados.UltimoIntervaloFim = _dataFim.HasValue
            ? DataCompraParser.Formatar(_dataFim.Value)
            : string.Empty;

        AppSettingsStore.Instance.Salvar();
    }

    private void AplicarPresetOntem()
    {
        var ontem = DataCompraParser.DiaPadraoAbertura();
        DefinirIntervalo(ontem, ontem);
    }

    private void AplicarPresetDesdeSabado()
        => DefinirIntervalo(DataCompraParser.UltimoSabado(DateTime.Today), DateTime.Today);

    private void AplicarPresetHoje()
    {
        var hoje = DateTime.Today;
        DefinirIntervalo(hoje, hoje);
    }

    /// <summary>
    /// Troca as duas pontas de uma vez, para que um preset dispare uma unica recarga
    /// em vez das duas que sairiam ao mexer em "De" e depois em "Ate".
    /// </summary>
    private void DefinirIntervalo(DateTime inicio, DateTime fim)
    {
        var a = inicio.Date;
        var b = fim.Date < a ? a : fim.Date;

        var mudou = _dataInicio != a || _dataFim != b;
        _dataInicio = a;
        _dataFim = b;
        OnPropertyChanged(nameof(DataInicio));
        OnPropertyChanged(nameof(DataFim));
        OnPropertyChanged(nameof(DataSelecionadaTexto));
        OnPropertyChanged(nameof(TituloPagina));
        OnPropertyChanged(nameof(ResumoPagina));
        AtualizarComandosDoDia();

        if (_suspenderCarregamento)
            return;

        SalvarIntervaloEscolhido();

        // Mesmo sem mudanca de datas o preset recarrega: e o que o usuario espera do clique.
        _ = mudou ? AbrirDiaAsync() : ExecutarCargaAsync(exibirErroSync: false, apenasDiasQuentes: true);
    }

    private void AlterarIntervalo(DateTime? inicio, DateTime? fim, bool inicioMudou)
    {
        var a = inicio?.Date;
        var b = fim?.Date;
        if (a.HasValue && b.HasValue && b < a)
        {
            if (inicioMudou)
                b = a;
            else
                a = b;
        }

        var mudou = _dataInicio != a || _dataFim != b;
        _dataInicio = a;
        _dataFim = b;
        OnPropertyChanged(nameof(DataInicio));
        OnPropertyChanged(nameof(DataFim));
        OnPropertyChanged(nameof(DataSelecionadaTexto));
        OnPropertyChanged(nameof(TituloPagina));
        OnPropertyChanged(nameof(ResumoPagina));
        AtualizarComandosDoDia();

        if (!mudou || _suspenderCarregamento)
            return;

        VoltarHoje(recarregarLojas: false);
        SalvarIntervaloEscolhido();
        _ = AbrirDiaAsync();
    }

    private async Task InicializarAsync()
    {
        if (!DataInicio.HasValue || !DataFim.HasValue)
        {
            _suspenderCarregamento = true;
            var padrao = DataCompraParser.DiaPadraoAbertura();
            _dataInicio = padrao;
            _dataFim = padrao;
            OnPropertyChanged(nameof(DataInicio));
            OnPropertyChanged(nameof(DataFim));
            OnPropertyChanged(nameof(DataSelecionadaTexto));
            OnPropertyChanged(nameof(TituloPagina));
        OnPropertyChanged(nameof(ResumoPagina));
            _suspenderCarregamento = false;
        }

        await CarregarConfiguracoesAsync();
        await CarregarPessoasNestePcAsync();
        await AbrirDiaAsync();
        IniciarTimerSyncVsm();
        IniciarTimerAvisoPendencia();
        _ = VerificarAvisosPendenciaAsync();
    }

    private async Task CarregarPessoasNestePcAsync()
    {
        try
        {
            var pessoas = await _repository.ListarPessoasAsync(somenteAtivos: true);
            _restaurandoPessoaNestePc = true;
            try
            {
                PessoasCadastro.Clear();
                foreach (var pessoa in pessoas)
                    PessoasCadastro.Add(pessoa);
                OnPropertyChanged(nameof(PessoaNestePc));
            }
            finally
            {
                _restaurandoPessoaNestePc = false;
            }
        }
        catch
        {
            // A escolha de quem usa o PC pode ser feita quando o banco responder.
        }
    }

    private bool PodeSincronizarVsm =>
        PoliticaSyncVsm.DeveSincronizar(SyncVsmDisponivel, SincronizarVsmNestePc)
        && IntervaloPronto
        && !IsCarregando
        && !_estaSincronizando;

    private void IniciarTimerSyncVsm()
    {
        if (!PoliticaSyncVsm.DeveSincronizar(SyncVsmDisponivel, SincronizarVsmNestePc)
            || _timerSyncVsm is not null)
            return;

        _timerSyncVsm = new DispatcherTimer { Interval = IntervaloSyncVsm };
        _timerSyncVsm.Tick += OnTimerSyncVsm;
        _timerSyncVsm.Start();
    }

    private void PararTimerSyncVsm()
    {
        if (_timerSyncVsm is null)
            return;

        _timerSyncVsm.Stop();
        _timerSyncVsm.Tick -= OnTimerSyncVsm;
        _timerSyncVsm = null;
    }

    private void OnTimerSyncVsm(object? sender, EventArgs e)
        => _ = ExecutarCargaAsync(exibirErroSync: false, apenasDiasQuentes: true);

    private Task AbrirDiaAsync() => ExecutarCargaAsync(exibirErroSync: false);

    private Task SincronizarVsmManualAsync() => ExecutarCargaAsync(exibirErroSync: true);

    /// <summary>
    /// Sincroniza e recarrega o intervalo. Uma carga nova cancela a anterior para que
    /// a mais lenta nao sobrescreva a tela com o resultado de um intervalo ja trocado.
    /// </summary>
    private async Task ExecutarCargaAsync(bool exibirErroSync, bool apenasDiasQuentes = false)
    {
        using var cts = new CancellationTokenSource();
        CancelarCargaPendente();
        _ctsCarregamento = cts;

        try
        {
            await SincronizarVsmCoreAsync(exibirErroSync, apenasDiasQuentes, cts.Token);
            await CarregarLojasAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            // O intervalo mudou durante a carga; a chamada mais recente assume.
        }
        finally
        {
            if (ReferenceEquals(_ctsCarregamento, cts))
                _ctsCarregamento = null;
        }
    }

    private void CancelarCargaPendente()
    {
        try
        {
            _ctsCarregamento?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // A carga anterior ja terminou por conta propria.
        }
    }

    private async Task SincronizarVsmCoreAsync(
        bool exibirErro,
        bool apenasDiasQuentes,
        CancellationToken cancellationToken)
    {
        if (!PoliticaSyncVsm.DeveSincronizar(SyncVsmDisponivel, SincronizarVsmNestePc)
            || !IntervaloPronto
            || _estaSincronizando)
            return;

        var inicio = DataInicio!.Value;
        var fim = DataFim!.Value;

        if (apenasDiasQuentes)
        {
            // DATACOMPRA e a data em que a nota entrou no VSM, entao dias passados nao
            // recebem nota nova. A atualizacao automatica so reve hoje e ontem.
            var primeiroDiaQuente = DateTime.Today.AddDays(-1);
            if (inicio < primeiroDiaQuente)
                inicio = primeiroDiaQuente;

            if (fim < inicio)
                return;
        }

        var periodo = DataCompraParser.FormatarIntervalo(inicio, fim);

        try
        {
            EstaSincronizando = true;
            ProgressoSync = 0;
            MensagemStatus = $"Sincronizando notas do VSM em {periodo}...";

            var sync = _syncVsm;
            if (sync is null)
                return;

            IProgress<VsmSyncProgress> progresso = new Progress<VsmSyncProgress>(p =>
            {
                ProgressoSync = p.Total <= 0 ? 0 : (double)p.Etapa / p.Total;
                if (!string.IsNullOrWhiteSpace(p.Texto))
                    MensagemStatus = p.Texto;
            });
            var resultado = await Task.Run(
                () => sync.SincronizarIntervaloAsync(inicio, fim, cancellationToken, progresso),
                cancellationToken);
            var detalheIgnoradas = resultado.Ignoradas > 0
                ? $" · {resultado.Ignoradas} ignorada(s)"
                : string.Empty;
            var detalheRelocadas = resultado.Relocadas > 0
                ? $" · {resultado.Relocadas} realocada(s)"
                : string.Empty;
            MensagemStatus =
                $"VSM {periodo}: {resultado.Inseridas} nova(s), " +
                $"{resultado.Atualizadas} atualizada(s), {resultado.Lidas} lida(s)" +
                $"{detalheIgnoradas}{detalheRelocadas}.";
            if (resultado.AlertasItem.Count > 0)
            {
                AvisoPendenciaSom.Tocar();
                AvisoPendenciaJanela.MostrarItens(resultado.AlertasItem);
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            MensagemStatus = "Não foi possível sincronizar com o VSM.";
            if (exibirErro)
            {
                MessageBox.Show(
                    $"Erro ao sincronizar com o VSM:\n{ex.Message}\n\n" +
                    "O CSV continua disponível como alternativa.",
                    "Sincronização VSM",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }
        finally
        {
            EstaSincronizando = false;
            ProgressoSync = 0;
        }
    }

    public void Dispose()
    {
        CancelarCargaPendente();
        PararTimerSyncVsm();
        PararTimerAvisoPendencia();
    }

    private void IniciarTimerAvisoPendencia()
    {
        if (_timerAvisoPendencia is not null)
            return;

        _timerAvisoPendencia = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        _timerAvisoPendencia.Tick += (_, _) => _ = VerificarAvisosPendenciaAsync();
        _timerAvisoPendencia.Start();
    }

    private void PararTimerAvisoPendencia()
    {
        if (_timerAvisoPendencia is null)
            return;

        _timerAvisoPendencia.Stop();
        _timerAvisoPendencia = null;
    }

    private async Task VerificarAvisosPendenciaAsync()
    {
        if (_avisoPendenciaEmCurso)
            return;

        var pessoaId = AppSettingsStore.Instance.Data.PessoaIdNestePc;
        if (pessoaId <= 0)
        {
            _avisoPendenciaJaLeu = false;
            _resolucaoJaLeu = false;
            _pendenciasConhecidas.Clear();
            _resolucoesConhecidas.Clear();
            return;
        }

        _avisoPendenciaEmCurso = true;
        try
        {
            var atuais = await _repository.ListarAvisosPendenciaAsync(pessoaId);
            var novas = AvisoPendenciaNovas.Separar(
                atuais,
                _pendenciasConhecidas,
                aviso => aviso.Id,
                ref _avisoPendenciaJaLeu);

            IReadOnlyList<PendenciaAviso> resolvidas = [];
            var nomeNestePc = PessoasCadastro.FirstOrDefault(p => p.Id == pessoaId)?.Nome;
            if (EquipeConferencia.EhMembro(nomeNestePc))
            {
                var concluidas = await _repository.ListarResolucoesPendenciaAsync();
                resolvidas = AvisoPendenciaNovas.Separar(
                    concluidas,
                    _resolucoesConhecidas,
                    aviso => aviso.Id,
                    ref _resolucaoJaLeu);
            }

            var agora = DateTime.Now;
            var lembrar = atuais.Count > 0
                && LembretePendenciaComprador.DeveLembrar(
                    agora,
                    UltimoLembreteDaPessoa(pessoaId),
                    _lembretePendenciaAbriuEm);

            if (novas.Count > 0 || resolvidas.Count > 0 || lembrar)
            {
                AvisoPendenciaSom.Tocar();
                AvisoPendenciaJanela.Mostrar(novas);
                AvisoPendenciaJanela.MostrarResolucoes(resolvidas);
                if (lembrar)
                {
                    var linhas = atuais
                        .Select(aviso => LembretePendenciaComprador.Texto(aviso, agora))
                        .ToList();
                    AvisoPendenciaJanela.MostrarLembrete(linhas);
                    GravarLembretePendencia(pessoaId, agora);
                }
            }

            await VerificarAvisosDevolucaoAsync(nomeNestePc);
        }
        catch
        {
            // Aviso é auxiliar: a lista de divergências continua disponível.
        }
        finally
        {
            _avisoPendenciaEmCurso = false;
        }
    }

    private static DateTime? UltimoLembreteDaPessoa(long pessoaId)
    {
        var dados = AppSettingsStore.Instance.Data;
        if (dados.LembretePendenciaPessoaId != pessoaId)
            return null;

        return DateTime.TryParseExact(
            dados.LembretePendenciaEm,
            "yyyy-MM-dd HH:mm:ss",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var data)
            ? data
            : null;
    }

    private static void GravarLembretePendencia(long pessoaId, DateTime agora)
    {
        var dados = AppSettingsStore.Instance.Data;
        dados.LembretePendenciaPessoaId = pessoaId;
        dados.LembretePendenciaEm = agora.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        AppSettingsStore.Instance.Salvar();
    }

    private async Task VerificarAvisosDevolucaoAsync(string? nomeNestePc)
    {
        if (!AvisoDevolucaoPrazo.DeveReceber(nomeNestePc))
            return;

        var avisos = await _repository.ListarAvisosDevolucaoPendentesAsync();
        if (avisos.Count == 0)
            return;

        AvisoPendenciaSom.Tocar();
        AvisoPendenciaJanela.MostrarDevolucoes(avisos);
        await _repository.MarcarAvisosDevolucaoAsync(avisos.Select(a => a.Id).ToArray());
    }

    private async Task CarregarConfiguracoesAsync()
    {
        try
        {
            _herancaStatusImportacao = await _repository.ObterHerancaStatusImportacaoAsync();
            OnPropertyChanged(nameof(HerancaStatusImportacao));
            AtualizarComandosDoDia();
        }
        catch (Exception ex)
        {
            MensagemStatus = "Erro ao carregar configurações.";
            MessageBox.Show($"Erro ao carregar configurações:\n{ex.Message}", "Erro",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async Task SalvarHerancaStatusImportacaoAsync(bool ativa)
    {
        try
        {
            await _repository.SalvarHerancaStatusImportacaoAsync(ativa);
            MensagemStatus = ativa
                ? "Herança de status na importação ativada."
                : "Herança de status na importação desativada.";
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Erro ao salvar configuração:\n{ex.Message}", "Erro",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async Task CarregarLojasAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            IsCarregando = true;

            if (!IntervaloPronto)
            {
                Lojas.Clear();
                EstaVazio = true;
                _diasAtivos = [];
                AplicarResumoDia(new ResumoDiaConferencia());
                MensagemStatus = DataInicio.HasValue && DataFim.HasValue
                    ? $"Intervalo inválido. Máximo de {DataCompraParser.MaxDiasIntervaloPadrao} dia(s)."
                    : "Selecione a data inicial e a data final para conferir.";
                return;
            }

            var dias = await _repository.ResolverChavesIntervaloAsync(
                DataInicio!.Value,
                DataFim!.Value,
                cancellationToken);

            MensagemStatus = $"Carregando lojas de {DataSelecionadaTexto}...";

            var lojas = await _repository.ObterPendenciasPorLojaAsync(dias, cancellationToken);
            var resumo = await _repository.ObterResumoDiaAsync(dias, cancellationToken);
            var notasComAlerta = await _repository.ListarNotasComAlertaItemAsync(dias, cancellationToken);
            MarcarAlertasNasLojas(lojas, notasComAlerta);

            cancellationToken.ThrowIfCancellationRequested();

            _diasAtivos = dias;
            Lojas.Clear();
            foreach (var loja in lojas)
                Lojas.Add(loja);

            EstaVazio = Lojas.Count == 0;
            AplicarResumoDia(resumo);
            MensagemStatus = EstaVazio
                ? $"Nenhuma loja com notas em {DataSelecionadaTexto}."
                : $"{Lojas.Count} loja(s) em {DataSelecionadaTexto}.";

            AtualizarComandosDoDia();
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            MensagemStatus = "Erro ao carregar dados.";
            MessageBox.Show($"Erro ao carregar pendências:\n{ex.Message}", "Erro",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            // Uma carga cancelada nao libera a tela: quem a substituiu ainda esta rodando.
            if (!cancellationToken.IsCancellationRequested)
            {
                IsCarregando = false;
                AtualizarComandosDoDia();
            }
        }
    }

    private async Task ImportarCsvAsync()
    {
        if (!IntervaloPronto)
        {
            MessageBox.Show(
                "Selecione um intervalo válido (data inicial até data final, no máximo " +
                $"{DataCompraParser.MaxDiasIntervaloPadrao} dias) antes de importar o CSV.",
                "Aviso",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        var dialog = new OpenFileDialog
        {
            Title = "Selecione o arquivo CSV de notas fiscais",
            Filter = "Arquivos CSV (*.csv)|*.csv|Todos os arquivos (*.*)|*.*",
            CheckFileExists = true
        };

        if (dialog.ShowDialog() != true)
            return;

        try
        {
            IsCarregando = true;
            MensagemStatus = "Importando CSV...";

            var diaConferencia = DataCompraParser.Formatar(DataFim!.Value);
            var inseridos = await _repository.ImportarCsvAsync(dialog.FileName, diaConferencia);
            MensagemStatus = $"{inseridos} nota(s) nova(s) importada(s) para {diaConferencia}.";

            MessageBox.Show(
                $"{inseridos} nota(s) nova(s) importada(s) para o dia {diaConferencia}.\n" +
                "Todas as linhas do CSV ficam na data final do intervalo, independente da data de compra de cada nota.",
                "Importação concluída",
                MessageBoxButton.OK,
                MessageBoxImage.Information);

            await CarregarLojasAsync();
        }
        catch (Exception ex)
        {
            MensagemStatus = "Erro na importação.";
            MessageBox.Show($"Erro ao importar CSV:\n{ex.Message}", "Erro",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            IsCarregando = false;
        }
    }

    private void AbrirConferencia(object? parameter)
    {
        if (parameter is not LojaPendencia loja)
            return;

        if (_diasAtivos.Count == 0)
        {
            MessageBox.Show("Selecione um intervalo antes de abrir a conferência.", "Aviso",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        DevolucoesAtual = null;
        PendenciasAtual = null;
        ConferenciaAtual = new ConferenciaViewModel(_repository, loja.ApelidoLoja, _diasAtivos, _syncVsm?.Reader)
        {
            AoFechar = () => VoltarHoje()
        };
        _pagina = PaginaAtiva.Conferencia;
        NotificarPagina();
    }

    private void VoltarHoje() => VoltarHoje(recarregarLojas: true);

    private void VoltarHoje(bool recarregarLojas)
    {
        var estavaFora = _pagina != PaginaAtiva.Hoje
            || _conferenciaAtual is not null
            || _devolucoesAtual is not null
            || _pendenciasAtual is not null;

        ConferenciaAtual = null;
        DevolucoesAtual = null;
        PendenciasAtual = null;
        _pagina = PaginaAtiva.Hoje;
        NotificarPagina();

        if (recarregarLojas && estavaFora)
            _ = CarregarLojasAsync();
    }

    private void NotificarPagina()
    {
        OnPropertyChanged(nameof(MostrarPainelHoje));
        OnPropertyChanged(nameof(MostrarConferencia));
        OnPropertyChanged(nameof(MostrarDevolucoes));
        OnPropertyChanged(nameof(MostrarPendencias));
        OnPropertyChanged(nameof(TituloPagina));
        OnPropertyChanged(nameof(ResumoPagina));
        NotificarVisibilidadePainelHoje();
    }

    private void NotificarVisibilidadePainelHoje()
    {
        OnPropertyChanged(nameof(MostrarEmptyHoje));
        OnPropertyChanged(nameof(MostrarCardsHoje));
    }

    private async Task RecalcularHerancaDiaAsync()
    {
        if (!HerancaStatusImportacao)
        {
            MessageBox.Show(
                "Ative a herança de status antes de recalcular.",
                "Aviso",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        if (_diasAtivos.Count == 0)
        {
            MessageBox.Show("Selecione um intervalo antes de recalcular.", "Aviso",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var confirmar = MessageBox.Show(
            $"Recalcular status herdados das notas de {DataSelecionadaTexto}?\n\n" +
            "Só herda quem já foi conferido em outro dia (loja + nota + CNPJ, chave NFe ou CodCompra).\n" +
            "Verde/Azul no histórico viram Laranja. Pendente no histórico não pinta nada.\n" +
            "Laranja sem conferência anterior volta para branco.\n" +
            "Notas que o operador já conferiu hoje (exceto Laranja automático) permanecem.\n" +
            "Devoluções não serão alteradas.",
            "Recalcular herança do dia",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirmar != MessageBoxResult.Yes)
            return;

        try
        {
            IsCarregando = true;
            MensagemStatus = "Recalculando status herdados...";

            var atualizadas = await _repository.RecalcularHerancaImportacaoIntervaloAsync(_diasAtivos);

            MensagemStatus = $"{atualizadas} nota(s) atualizada(s) em {DataSelecionadaTexto}.";
            MessageBox.Show(
                $"{atualizadas} nota(s) atualizada(s) com base no histórico anterior.",
                "Recálculo concluído",
                MessageBoxButton.OK,
                MessageBoxImage.Information);

            await CarregarLojasAsync();
        }
        catch (Exception ex)
        {
            MensagemStatus = "Erro ao recalcular herança.";
            MessageBox.Show($"Erro ao recalcular:\n{ex.Message}", "Erro",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            IsCarregando = false;
        }
    }

    private void AplicarResumoDia(ResumoDiaConferencia resumo)
    {
        _totalPendencias = resumo.Pendencias;
        _totalNotasNovas = resumo.NotasNovas;
        _totalNotas = resumo.TotalNotas;
        OnPropertyChanged(nameof(TituloPagina));
        OnPropertyChanged(nameof(ResumoPagina));
    }

    private static void MarcarAlertasNasLojas(
        IReadOnlyList<LojaPendencia> lojas,
        IReadOnlyList<NotaPorCodCompra> notasComAlerta)
    {
        var porLoja = notasComAlerta
            .GroupBy(n => n.ApelidoLoja.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                g => g.Key,
                g => g.Select(n => n.Id).Distinct().Count(),
                StringComparer.OrdinalIgnoreCase);

        foreach (var loja in lojas)
            loja.QtdAlertasItem = porLoja.TryGetValue(loja.ApelidoLoja.Trim(), out var quantidade) ? quantidade : 0;
    }

    private void AtualizarComandosDoDia()
    {
        ((AsyncRelayCommand)ExportarTodasCommand).RaiseCanExecuteChanged();
        ((AsyncRelayCommand)RecalcularHerancaDiaCommand).RaiseCanExecuteChanged();
        ((AsyncRelayCommand)SincronizarVsmCommand).RaiseCanExecuteChanged();
    }

    private async Task ExportarTodasAsync()
    {
        if (_diasAtivos.Count == 0)
        {
            MessageBox.Show("Selecione um intervalo antes de exportar.", "Aviso",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        try
        {
            IsCarregando = true;
            MensagemStatus = "Preparando exportação total...";
            ((AsyncRelayCommand)ExportarTodasCommand).RaiseCanExecuteChanged();

            var notas = await _repository.ObterTodasNotasPorDataAsync(_diasAtivos);
            if (notas.Count == 0)
            {
                MessageBox.Show("Não há notas para exportar neste intervalo.", "Aviso",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var nomeArquivo = $"{SanitizarNomeArquivo(DataSelecionadaTexto)}_conferencia_todas_lojas.xlsx";
            var dialog = new SaveFileDialog
            {
                Title = "Exportar conferência de todas as lojas",
                Filter = "Planilha Excel (*.xlsx)|*.xlsx",
                FileName = nomeArquivo,
                DefaultExt = ".xlsx"
            };

            if (dialog.ShowDialog() != true)
                return;

            MensagemStatus = "Exportando todas as lojas...";
            var caminho = dialog.FileName;

            await Task.Run(() => ConferenciaExportador.ExportarTodas(caminho, DataSelecionadaTexto, notas));

            MensagemStatus = $"Exportação total concluída: {Path.GetFileName(caminho)}";
            MessageBox.Show(
                $"{notas.Count} nota(s) de {Lojas.Count} loja(s) exportada(s):\n{caminho}",
                "Exportação concluída",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MensagemStatus = "Erro na exportação total.";
            MessageBox.Show($"Erro ao exportar conferência:\n{ex.Message}", "Erro",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            IsCarregando = false;
            AtualizarComandosDoDia();
        }
    }

    private static string SanitizarNomeArquivo(string nome)
    {
        var sanitizado = Regex.Replace(nome.Trim(), @"[<>:""/\\|?*]", "_");
        return string.IsNullOrWhiteSpace(sanitizado) ? "dia" : sanitizado;
    }

    private void GerenciarLojas(object? parameter)
    {
        var janela = new GerenciarLojasWindow(_repository)
        {
            Owner = Application.Current.MainWindow
        };

        janela.ShowDialog();
        _ = CarregarLojasAsync();
    }

    private void GerenciarDistribuidoras(object? parameter)
    {
        var janela = new GerenciarDistribuidorasWindow(_repository)
        {
            Owner = Application.Current.MainWindow
        };

        janela.ShowDialog();
    }

    private async Task ImportarDistribuidorasAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Planilha de distribuidoras",
            Filter = "Planilha Excel (*.xls;*.xlsx;*.htm;*.html)|*.xls;*.xlsx;*.htm;*.html",
            CheckFileExists = true
        };

        if (dialog.ShowDialog() != true)
            return;

        try
        {
            var conteudo = await File.ReadAllTextAsync(dialog.FileName, System.Text.Encoding.Latin1);
            if (!conteudo.Contains("<td", StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show(
                    "Use a planilha no formato do Excel com as colunas CNPJ e Fornecedor, como o arquivo exportado.",
                    "Importar distribuidoras",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            var planilha = ImportacaoDistribuidoraNomes.Ler(conteudo);
            if (planilha.Count == 0)
            {
                MessageBox.Show(
                    "Nenhum CNPJ com nome foi encontrado na planilha.",
                    "Importar distribuidoras",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            var resultado = await _repository.ImportarNomesDistribuidorasAsync(planilha);
            MessageBox.Show(
                $"Nomes preenchidos: {resultado.Preenchidos}\n" +
                $"Já tinham nome e foram mantidos: {resultado.JaTinhamNome}\n" +
                $"Predileta mantida no lugar de Cimed: {resultado.PrediletaMantida}\n" +
                $"CNPJ da planilha sem cadastro: {resultado.ForaDoCadastro}",
                "Importar distribuidoras",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Erro ao importar distribuidoras:\n{ex.Message}",
                "Importar distribuidoras",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void GerenciarPrecos(object? parameter)
    {
        var janela = new GerenciarPrecosWindow(_repository)
        {
            Owner = Application.Current.MainWindow
        };

        janela.ShowDialog();
    }

    private void GerenciarMotivos(object? parameter)
    {
        var janela = new GerenciarMotivosWindow(_repository)
        {
            Owner = Application.Current.MainWindow
        };

        janela.ShowDialog();
    }

    private void GerenciarPessoas(object? parameter)
    {
        var janela = new GerenciarPessoasWindow(_repository)
        {
            Owner = Application.Current.MainWindow
        };

        janela.ShowDialog();
    }

    private void AbrirDevolucoes(object? parameter)
    {
        ConferenciaAtual = null;
        PendenciasAtual = null;
        DevolucoesAtual = new DevolucoesViewModel(_repository, reader: _syncVsm?.Reader)
        {
            AoFechar = () => VoltarHoje()
        };
        _pagina = PaginaAtiva.Devolucoes;
        NotificarPagina();
    }

    private void AbrirPendencias(object? parameter)
    {
        ConferenciaAtual = null;
        DevolucoesAtual = null;
        PendenciasAtual = new PendenciasCompraViewModel(_repository, _syncVsm?.Reader)
        {
            AoFechar = () => VoltarHoje()
        };
        _pagina = PaginaAtiva.Pendencias;
        NotificarPagina();
    }

    private void PesquisarNota(object? parameter)
    {
        try
        {
            NotaPesquisaResultado? abrirConferencia = null;
            NotaPesquisaResultado? abrirFila = null;
            PesquisarNotaWindow? janela = null;
            janela = new PesquisarNotaWindow(
                _repository,
                resultado =>
                {
                    abrirConferencia = resultado;
                    janela?.Close();
                },
                resultado =>
                {
                    abrirFila = resultado;
                    janela?.Close();
                })
            {
                Owner = Application.Current.MainWindow
            };

            janela.ShowDialog();

            if (abrirConferencia is not null)
                AbrirConferenciaDaPesquisa(abrirConferencia);
            else if (abrirFila is not null)
                AbrirFilaDaPesquisa(abrirFila);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Erro ao abrir a pesquisa de notas:\n{ex.Message}", "Pesquisar nota",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void AbrirConferenciaDaPesquisa(NotaPesquisaResultado resultado)
    {
        var dia = DataCompraParser.TentarConverter(resultado.DiaConferencia);
        if (dia is null)
        {
            MessageBox.Show(
                "Não foi possível identificar o dia desta conferência.",
                "Pesquisar nota",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        var chave = DataCompraParser.Formatar(dia.Value);
        _suspenderCarregamento = true;
        DefinirIntervalo(dia.Value, dia.Value);
        _suspenderCarregamento = false;
        _diasAtivos = [chave];
        SalvarIntervaloEscolhido();

        DevolucoesAtual = null;
        PendenciasAtual = null;
        ConferenciaAtual = new ConferenciaViewModel(
            _repository,
            resultado.ApelidoLoja,
            _diasAtivos,
            _syncVsm?.Reader,
            resultado.Id)
        {
            AoFechar = () => VoltarHoje()
        };
        _pagina = PaginaAtiva.Conferencia;
        NotificarPagina();
    }

    private void AbrirFilaDaPesquisa(NotaPesquisaResultado resultado)
    {
        ConferenciaAtual = null;
        PendenciasAtual = null;
        DevolucoesAtual = new DevolucoesViewModel(
            _repository,
            resultado.DevolucaoId,
            resultado.Id,
            _syncVsm?.Reader)
        {
            AoFechar = () => VoltarHoje()
        };
        _pagina = PaginaAtiva.Devolucoes;
        NotificarPagina();
    }

    private void AbrirConsultaCmed(object? parameter)
    {
        var janela = new ConsultaCmedWindow(_repository)
        {
            Owner = Application.Current.MainWindow
        };
        janela.ShowDialog();
    }

    private void AbrirAlertasItem(object? parameter)
    {
        var janela = new AlertasItemWindow(_repository)
        {
            Owner = Application.Current.MainWindow
        };
        janela.ShowDialog();
    }

    private void AbrirCompradores(object? parameter)
    {
        if (_syncVsm is null)
        {
            MessageBox.Show(
                "A conexão com o VSM não está configurada.\nNão é possível ver pedidos e sugestões.",
                "Compradores",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        var janela = new CompradoresWindow(_syncVsm.Reader, _repository)
        {
            Owner = Application.Current.MainWindow
        };

        janela.ShowDialog();
    }

    private void PesquisarProduto(object? parameter)
    {
        if (_syncVsm is null)
        {
            MessageBox.Show(
                "A conexão com o VSM não está configurada.\nNão é possível pesquisar produto por EAN.",
                "Pesquisar produto",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        var janela = new PesquisarProdutoWindow(_repository, _syncVsm.Reader)
        {
            Owner = Application.Current.MainWindow
        };

        janela.ShowDialog();
    }

    private async Task MigrarSqliteAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Selecione o database.db antigo (SQLite)",
            Filter = "SQLite (*.db)|*.db|Todos os arquivos (*.*)|*.*",
            CheckFileExists = true,
            FileName = "database.db"
        };

        if (dialog.ShowDialog() != true)
            return;

        var confirmar = MessageBox.Show(
            "Isso copia lojas e notas do SQLite para o PostgreSQL.\n" +
            "Notas já existentes (mesma chave) serão atualizadas com status/observação do SQLite.\n\nContinuar?",
            "Migrar SQLite → PostgreSQL",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirmar != MessageBoxResult.Yes)
            return;

        try
        {
            IsCarregando = true;
            MensagemStatus = "Migrando SQLite para PostgreSQL...";

            var resultado = await SqliteParaPostgresMigrator.MigrarAsync(
                dialog.FileName,
                _repository.ConnectionString);

            MensagemStatus =
                $"Migração concluída: {resultado.NotasInseridas} nota(s) nova(s), " +
                $"{resultado.NotasAtualizadas} atualizada(s), {resultado.LojasInseridas} loja(s).";

            MessageBox.Show(
                $"Migração concluída.\n\n" +
                $"Notas novas: {resultado.NotasInseridas}\n" +
                $"Notas atualizadas: {resultado.NotasAtualizadas}\n" +
                $"Lojas processadas: {resultado.LojasInseridas}",
                "Migração concluída",
                MessageBoxButton.OK,
                MessageBoxImage.Information);

            await CarregarLojasAsync();
        }
        catch (Exception ex)
        {
            MensagemStatus = "Erro na migração SQLite → PostgreSQL.";
            MessageBox.Show($"Erro ao migrar:\n{ex.Message}", "Erro",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            IsCarregando = false;
        }
    }

    private async Task BuscarAtualizacaoAsync()
    {
        await AppUpdateService.VerificarAsync(Application.Current.MainWindow, silencioso: false);
    }
}
