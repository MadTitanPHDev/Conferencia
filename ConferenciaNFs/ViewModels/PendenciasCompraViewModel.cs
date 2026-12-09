using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using ConferenciaNFs.Data;
using ConferenciaNFs.Infrastructure;
using ConferenciaNFs.Models;
using ConferenciaNFs.Views;

namespace ConferenciaNFs.ViewModels;

public sealed class PendenciasCompraViewModel : ViewModelBase
{
    private readonly NotaFiscalRepository _repository;
    private readonly VsmComprasReader? _reader;
    private PendenciaCompraResumo? _selecionada;
    private string _mensagem = "Carregando divergencias enviadas...";
    private bool _isCarregando;
    private bool _mostrarConcluidas;
    private bool _devolvidasPeloComprador;
    private bool _verEquipe;

    public PendenciasCompraViewModel(NotaFiscalRepository repository, VsmComprasReader? reader = null)
    {
        _repository = repository;
        _reader = reader;
        Pendencias = new ObservableCollection<PendenciaCompraResumo>();
        AtualizarCommand = new AsyncRelayCommand(_ => CarregarAsync());
        AbrirItensCommand = new AsyncRelayCommand(_ => AbrirItensAsync(), _ => Selecionada is not null && !IsCarregando);
        CopiarNumeroCommand = new RelayCommand(_ => CopiarNumeroNotaSelecionada(), _ => Selecionada is not null);
        _ = CarregarAsync();
    }

    public ObservableCollection<PendenciaCompraResumo> Pendencias { get; }
    public ICommand AtualizarCommand { get; }
    public ICommand AbrirItensCommand { get; }
    public ICommand CopiarNumeroCommand { get; }
    public Action? AoFechar { get; set; }

    public PendenciaCompraResumo? Selecionada
    {
        get => _selecionada;
        set
        {
            if (!SetProperty(ref _selecionada, value))
                return;
            OnPropertyChanged(nameof(TextoItensSelecionada));
            AtualizarComandos();
        }
    }

    public bool MostrarConcluidas
    {
        get => _mostrarConcluidas;
        set
        {
            if (!SetProperty(ref _mostrarConcluidas, value))
                return;
            _ = CarregarAsync();
        }
    }

    public bool VerEquipe
    {
        get => _verEquipe;
        private set => SetProperty(ref _verEquipe, value);
    }

    public bool DevolvidasPeloComprador
    {
        get => _devolvidasPeloComprador;
        set
        {
            if (!SetProperty(ref _devolvidasPeloComprador, value))
                return;
            _ = CarregarAsync();
        }
    }

    public string Mensagem
    {
        get => _mensagem;
        private set => SetProperty(ref _mensagem, value);
    }

    public bool IsCarregando
    {
        get => _isCarregando;
        private set
        {
            if (!SetProperty(ref _isCarregando, value))
                return;
            AtualizarComandos();
        }
    }

    public string TextoItensSelecionada =>
        Selecionada is null || string.IsNullOrWhiteSpace(Selecionada.ItensTexto)
            ? string.Empty
            : Selecionada.ItensTexto;

    private async Task CarregarAsync()
    {
        try
        {
            IsCarregando = true;
            var pessoaId = AppSettingsStore.Instance.Data.PessoaIdNestePc;
            if (pessoaId <= 0)
            {
                Pendencias.Clear();
                Selecionada = null;
                Mensagem = "Escolha quem usa este PC no menu para ver as pendencias.";
                return;
            }

            var pessoas = await _repository.ListarPessoasAsync(somenteAtivos: false);
            var eu = pessoas.FirstOrDefault(p => p.Id == pessoaId);
            if (eu is null)
            {
                Pendencias.Clear();
                Selecionada = null;
                Mensagem = "Escolha quem usa este PC no menu para ver as pendencias.";
                return;
            }

            var verTodas = EquipeConferencia.EhMembro(eu.Nome);
            VerEquipe = verTodas;
            if (!verTodas && _devolvidasPeloComprador)
            {
                _devolvidasPeloComprador = false;
                OnPropertyChanged(nameof(DevolvidasPeloComprador));
            }

            var lista = (await _repository.ListarPendenciasAsync(
                MostrarConcluidas,
                verTodas ? null : eu.Id,
                verTodas && DevolvidasPeloComprador)).ToList();
            await AtualizarSituacaoVsmAsync(lista);
            var planilhaLida = await MarcarPlanilhaAsync(lista);
            var idAntes = Selecionada?.Id;
            Pendencias.Clear();
            foreach (var item in lista)
                Pendencias.Add(item);

            Selecionada = idAntes is long id
                ? Pendencias.FirstOrDefault(p => p.Id == id) ?? Pendencias.FirstOrDefault()
                : Pendencias.FirstOrDefault();

            if (verTodas && DevolvidasPeloComprador)
            {
                var cor = planilhaLida
                    ? " Verde já está na planilha. Amarelo ainda falta lançar."
                    : string.Empty;
                Mensagem = Pendencias.Count == 0
                    ? "Nenhuma nota devolvida pelo comprador."
                    : $"{Pendencias.Count} nota(s) devolvida(s) pelo comprador.{cor} Duplo clique abre a pre-nota de devolucao.";
                return;
            }

            var escopo = verTodas ? "de todos" : "enviadas para voce";
            Mensagem = MostrarConcluidas
                ? (Pendencias.Count == 0
                    ? "Nenhuma divergencia concluida. Respostas ficam gravadas e nao sao apagadas."
                    : $"{Pendencias.Count} divergencia(s) concluida(s) {escopo}.")
                : (Pendencias.Count == 0
                    ? (verTodas
                        ? "Nenhuma divergencia enviada em aberto."
                        : "Nenhuma pendencia enviada para voce.")
                    : $"{Pendencias.Count} divergencia(s) {escopo}.");
        }
        catch (Exception ex)
        {
            Mensagem = "Erro ao carregar divergencias.";
            MessageBox.Show($"Erro ao carregar divergencias:\n{ex.Message}", "Divergencias",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            IsCarregando = false;
            OnPropertyChanged(nameof(TextoItensSelecionada));
            AtualizarComandos();
        }
    }

    private async Task<bool> MarcarPlanilhaAsync(IReadOnlyList<PendenciaCompraResumo> lista)
    {
        if (!lista.Any(item => item.StatusPendencia == StatusPendenciaCompraValues.Devolvida))
            return false;

        IReadOnlyDictionary<int, HashSet<string>>? planilha;
        try
        {
            planilha = await PlanilhaDevolucaoGoogle.LerNumerosPorLojaAsync();
        }
        catch (Exception)
        {
            return false;
        }

        if (planilha is null)
            return false;

        foreach (var item in lista)
        {
            if (item.StatusPendencia != StatusPendenciaCompraValues.Devolvida)
                continue;

            item.PlanilhaDevolucao = CruzamentoPlanilhaDevolucao.Estado(
                item.NumNota,
                item.ApelidoLoja,
                item.DiaConferencia,
                item.RespondidaEm,
                planilha) ?? string.Empty;
        }

        return true;
    }

    public bool CopiarLink(PendenciaCompraResumo? item)
    {
        var link = item?.LinkPrint?.Trim() ?? string.Empty;
        if (LinkPrintPendencia.Validar(link) is not null)
        {
            Mensagem = "Esta pendencia nao tem link de print.";
            return false;
        }

        try
        {
            Clipboard.SetText(link);
            Mensagem = "Link do print copiado.";
            return true;
        }
        catch
        {
            Mensagem = "Nao foi possivel copiar o link do print.";
            return false;
        }
    }

    public bool CopiarNumeroNotaSelecionada()
    {
        if (Selecionada is null || string.IsNullOrWhiteSpace(Selecionada.NumNota))
            return false;

        try
        {
            Clipboard.SetText(Selecionada.NumNota.Trim());
            Mensagem = $"Numero da nota {Selecionada.NumNota.Trim()} copiado.";
            return true;
        }
        catch
        {
            return false;
        }
    }

    public Task AbrirItensDaSelecionadaAsync() => AbrirItensAsync();

    private async Task AbrirItensAsync()
    {
        if (Selecionada is null)
            return;

        try
        {
            var nota = await _repository.ObterNotaPorIdAsync(Selecionada.NotaFiscalId);
            if (nota is null)
            {
                MessageBox.Show("Nota nao encontrada no cadastro.", "Divergencias",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (VerEquipe
                && DevolvidasPeloComprador
                && string.Equals(Selecionada.StatusPendencia, StatusPendenciaCompraValues.Devolvida, StringComparison.OrdinalIgnoreCase))
            {
                await AbrirPreNotaDevolucaoAsync(nota);
                return;
            }

            var janela = new DivergenciaPreNotaWindow(_repository, _reader, nota, Selecionada.Id)
            {
                Owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive)
                    ?? Application.Current.MainWindow
            };

            if (janela.ShowDialog() == true && janela.Confirmou)
            {
                var aviso = janela.MensagemResultado;
                await CarregarAsync();
                if (!string.IsNullOrWhiteSpace(aviso))
                    Mensagem = aviso;
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Erro ao abrir a pre-nota:\n{ex.Message}", "Divergencias",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async Task AbrirPreNotaDevolucaoAsync(NotaFiscal nota)
    {
        var devolucao = await _repository.ObterDevolucaoDaNotaAsync(nota.Id);
        if (devolucao is null)
        {
            MessageBox.Show(
                "Esta nota ainda nao entrou na fila de devolucoes. Se outro comprador ainda nao respondeu, ela continua amarela.",
                "Devolucoes",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        var janela = new PreNotaWindow(
            _repository,
            _reader,
            nota,
            PreNotaModo.ConfirmacaoFila,
            devolucao,
            Selecionada?.LinkPrint)
        {
            Owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive)
                ?? Application.Current.MainWindow
        };
        if (janela.ShowDialog() == true && janela.Confirmou)
            await CarregarAsync();
    }

    private void AtualizarComandos()
    {
        ((AsyncRelayCommand)AbrirItensCommand).RaiseCanExecuteChanged();
        ((RelayCommand)CopiarNumeroCommand).RaiseCanExecuteChanged();
    }

    private async Task AtualizarSituacaoVsmAsync(IReadOnlyList<PendenciaCompraResumo> lista)
    {
        if (_reader is null || lista.Count == 0)
            return;

        try
        {
            var mapa = await _reader.ListarSituacaoPorCodCompraAsync(lista.Select(p => p.CodCompra).ToArray());
            foreach (var item in lista)
            {
                if (!mapa.TryGetValue(item.CodCompra, out var atual))
                    continue;

                item.StatusVsm = atual.Status;
                item.ReabertaVsm = atual.Reaberta;
            }

            await _repository.GravarSituacaoVsmAsync(mapa);
        }
        catch
        {
            // A grade fica com o status gravado na ultima sincronizacao.
        }
    }
}
