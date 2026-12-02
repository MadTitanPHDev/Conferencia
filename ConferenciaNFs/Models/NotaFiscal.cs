using System.ComponentModel;
using System.Runtime.CompilerServices;
using ConferenciaNFs.Infrastructure;

namespace ConferenciaNFs.Models;

public class NotaFiscal : INotifyPropertyChanged
{
    private string _statusConferencia = StatusConferenciaValues.Pendente;
    private string _observacao = string.Empty;
    private string _observacaoPendencia = string.Empty;
    private string _destinoPendencia = string.Empty;
    private string _enviadoPorPendencia = string.Empty;
    private string _itensPendencia = string.Empty;
    private bool _temDevolucao;
    private string _itensDevolucao = string.Empty;
    private bool _temAlertaItem;

    public long Id { get; set; }
    public string ApelidoLoja { get; set; } = string.Empty;
    public string NumNota { get; set; } = string.Empty;
    public string NomeForn { get; set; } = string.Empty;
    public string CnpjForn { get; set; } = string.Empty;
    public decimal ValorNota { get; set; }
    public string DataCompra { get; set; } = string.Empty;
    public string DataEmissao { get; set; } = string.Empty;
    public string DiaConferencia { get; set; } = string.Empty;
    public string ChaveUnica { get; set; } = string.Empty;
    public int? CodCompra { get; set; }
    public string NfeChaveAcesso { get; set; } = string.Empty;
    public string OrigemStatus { get; set; } = OrigemStatusValues.Sistema;
    public string StatusVsm { get; set; } = string.Empty;
    public string ReabertaVsm { get; set; } = string.Empty;
    public string SituacaoVsmRotulo => StatusCompraVsm.Rotulo(StatusVsm, ReabertaVsm);
    public long? StatusHerdadoDeNotaFiscalId { get; set; }
    public DateTime? StatusAtualizadoEm { get; set; }
    public string StatusAtualizadoPor { get; set; } = string.Empty;

    public string StatusConferencia
    {
        get => _statusConferencia;
        set
        {
            if (_statusConferencia == value)
                return;

            _statusConferencia = value;
            OnPropertyChanged();
        }
    }

    public string Observacao
    {
        get => _observacao;
        set
        {
            if (_observacao == value)
                return;

            _observacao = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ObservacaoExibida));
        }
    }

    /// <summary>
    /// Texto da pendência aberta, só para a lista. Não é a observação gravada na nota.
    /// </summary>
    public string ObservacaoPendencia
    {
        get => _observacaoPendencia;
        set
        {
            if (_observacaoPendencia == value)
                return;

            _observacaoPendencia = value ?? string.Empty;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ObservacaoExibida));
        }
    }

    public string ObservacaoExibida =>
        PendenciaConferenciaLeitura.ObservacaoParaExibir(_observacao, _observacaoPendencia);

    /// <summary>
    /// Pessoa da pendência aberta. Vazio quando o amarelo é só da conferência.
    /// </summary>
    public string DestinoPendencia
    {
        get => _destinoPendencia;
        set
        {
            if (_destinoPendencia == value)
                return;

            _destinoPendencia = value ?? string.Empty;
            OnPropertyChanged();
            OnPropertyChanged(nameof(TextoPara));
        }
    }

    public string TextoPara => PendenciaConferenciaLeitura.RotuloAguardando(_destinoPendencia);

    public string EnviadoPorPendencia
    {
        get => _enviadoPorPendencia;
        set
        {
            if (_enviadoPorPendencia == value)
                return;

            _enviadoPorPendencia = value ?? string.Empty;
            OnPropertyChanged();
        }
    }

    public string ItensPendencia
    {
        get => _itensPendencia;
        set
        {
            if (_itensPendencia == value)
                return;

            _itensPendencia = value ?? string.Empty;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// A nota, ou outra cópia da mesma identidade, tem devolução gravada.
    /// </summary>
    public bool TemDevolucao
    {
        get => _temDevolucao;
        set
        {
            if (_temDevolucao == value)
                return;

            _temDevolucao = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// Itens da devolução, já no formato da faixa. Vazio quando a devolução não tem produto.
    /// </summary>
    public string ItensDevolucao
    {
        get => _itensDevolucao;
        set
        {
            if (_itensDevolucao == value)
                return;

            _itensDevolucao = value ?? string.Empty;
            OnPropertyChanged();
        }
    }

    public bool TemAlertaItem
    {
        get => _temAlertaItem;
        set
        {
            if (_temAlertaItem == value)
                return;

            _temAlertaItem = value;
            OnPropertyChanged();
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public static string GerarChaveUnica(
        string apelidoLoja,
        string numNota,
        string cnpjForn,
        string diaConferencia,
        string dataCompra)
        => $"{apelidoLoja.Trim()}_{numNota.Trim()}_{cnpjForn.Trim()}_{diaConferencia.Trim()}_{dataCompra.Trim()}";

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

public static class OrigemStatusValues
{
    public const string Sistema = "Sistema";
    public const string Manual = "Manual";
    public const string Herdado = "Herdado";

    public static bool PodeSerAlteradoAutomaticamente(string? origem) =>
        !string.Equals(origem?.Trim(), Manual, StringComparison.OrdinalIgnoreCase);
}

public static class StatusConferenciaValues
{
    public const string Pendente = "Pendente";
    public const string Verde = "Verde";
    public const string Amarelo = "Amarelo";
    public const string Vermelho = "Vermelho";
    public const string Laranja = "Laranja";
    public const string Azul = "Azul";

    public static readonly IReadOnlyList<string> Todos =
    [
        Pendente,
        Verde,
        Amarelo,
        Vermelho,
        Laranja,
        Azul
    ];

    public static string ObterDescricao(string status) => status switch
    {
        Pendente => "Não conferido",
        Verde => "Nota correta",
        Amarelo => "Falar com compras",
        Vermelho => "Devolver",
        Laranja => "Já vista",
        Azul => "Absorver na loja",
        _ => status
    };
}
