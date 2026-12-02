using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using ConferenciaNFs.Data;
using ConferenciaNFs.Infrastructure;
using ConferenciaNFs.Models;

namespace ConferenciaNFs.ViewModels;

public sealed class AlertasItemViewModel : ViewModelBase
{
    private readonly NotaFiscalRepository _repository;
    private string _ean = string.Empty;
    private string _nome = string.Empty;
    private string _motivo = MotivoAlertaItem.Destacavel;
    private string _mensagem = "Informe o codigo de barras. A CMED preenche o nome quando o produto estiver na base.";
    private AlertaItemVigiado? _selecionado;

    public AlertasItemViewModel(NotaFiscalRepository repository)
    {
        _repository = repository;
        Vigiados = new ObservableCollection<AlertaItemVigiado>();
        Disparos = new ObservableCollection<AlertaItemDisparo>();
        BuscarCmedCommand = new AsyncRelayCommand(_ => BuscarCmedAsync());
        AdicionarCommand = new AsyncRelayCommand(_ => AdicionarAsync());
        RemoverCommand = new AsyncRelayCommand(_ => RemoverAsync(), _ => Selecionado is not null);
        AtualizarCommand = new AsyncRelayCommand(_ => CarregarAsync());
        _ = CarregarAsync();
    }

    public ObservableCollection<AlertaItemVigiado> Vigiados { get; }
    public ObservableCollection<AlertaItemDisparo> Disparos { get; }
    public IReadOnlyList<string> Motivos { get; } = MotivoAlertaItem.Todos;
    public ICommand BuscarCmedCommand { get; }
    public ICommand AdicionarCommand { get; }
    public ICommand RemoverCommand { get; }
    public ICommand AtualizarCommand { get; }

    public string Ean
    {
        get => _ean;
        set => SetProperty(ref _ean, value);
    }

    public string Nome
    {
        get => _nome;
        set => SetProperty(ref _nome, value);
    }

    public string Motivo
    {
        get => _motivo;
        set => SetProperty(ref _motivo, value);
    }

    public string Mensagem
    {
        get => _mensagem;
        set => SetProperty(ref _mensagem, value);
    }

    public AlertaItemVigiado? Selecionado
    {
        get => _selecionado;
        set
        {
            if (!SetProperty(ref _selecionado, value))
                return;
            ((AsyncRelayCommand)RemoverCommand).RaiseCanExecuteChanged();
        }
    }

    private async Task CarregarAsync()
    {
        var vigiados = await _repository.ListarAlertasItemAsync();
        var disparos = await _repository.ListarDisparosAlertaItemAsync();
        Vigiados.Clear();
        foreach (var item in vigiados)
            Vigiados.Add(item);
        Disparos.Clear();
        foreach (var disparo in disparos)
            Disparos.Add(disparo);
    }

    private async Task BuscarCmedAsync()
    {
        var ean = CmedTexto.NormalizarEan(Ean);
        if (ean is null)
        {
            Mensagem = "Informe um codigo de barras com pelo menos 8 digitos.";
            return;
        }

        Ean = ean;
        var achados = await _repository.ConsultarCmedAsync(ean, ConsultaCmedViewModel.AliquotaPadrao);
        var produto = achados.FirstOrDefault();
        if (produto is null)
        {
            Mensagem = "CMED nao tem esse EAN. O nome pode ser digitado na mao.";
            return;
        }

        Nome = produto.Nome;
        Mensagem = $"{produto.Nome} · {produto.Laboratorio} · PMC {produto.PmcTexto}";
    }

    private async Task AdicionarAsync()
    {
        var ean = CmedTexto.NormalizarEan(Ean);
        if (ean is null)
        {
            MessageBox.Show("Informe um codigo de barras valido.", "Alerta de itens",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (string.IsNullOrWhiteSpace(Motivo))
        {
            MessageBox.Show("Escolha o motivo do alerta.", "Alerta de itens",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        await _repository.SalvarAlertaItemAsync(ean, Nome.Trim(), Motivo.Trim());
        Ean = string.Empty;
        Nome = string.Empty;
        Mensagem = "Codigo vigiado. A proxima importacao do VSM avisa a nota em que ele chegar.";
        await CarregarAsync();
    }

    private async Task RemoverAsync()
    {
        if (Selecionado is null)
            return;

        await _repository.DesativarAlertaItemAsync(Selecionado.Id);
        await CarregarAsync();
    }
}
