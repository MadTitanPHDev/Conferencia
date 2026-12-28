using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using ConferenciaNFs.Data;
using ConferenciaNFs.Infrastructure;
using ConferenciaNFs.ViewModels;

namespace ConferenciaNFs.Views;

public partial class CompradoresWindow : Window
{
    private readonly CompradoresViewModel _viewModel;

    public CompradoresWindow(VsmComprasReader reader, NotaFiscalRepository repository)
    {
        InitializeComponent();
        DataContext = _viewModel = new CompradoresViewModel(reader, repository);
        WindowPinService.Instance.RegistrarJanela(this);
        _viewModel.PropertyChanged += ViewModel_PropertyChanged;
        PreviewKeyDown += CompradoresWindow_PreviewKeyDown;
        Loaded += async (_, _) => await _viewModel.IniciarAsync();
    }

    private void Fechar_Click(object sender, RoutedEventArgs e) => Close();

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(CompradoresViewModel.Filtro))
            return;

        var recusas = _viewModel.Filtro is FiltroPedidos.Recusados or FiltroPedidos.SemSolucao;
        ColRetorno.Header = recusas ? "Motivo da recusa" : "Retorno";
        ColVezes.Header = recusas ? "Recusas" : "Pedidos";
        ColUltimo.Header = recusas ? "Última recusa" : "Último pedido";
        ColDepois.Header = recusas ? "Depois da recusa" : "Depois do pedido";
    }

    private void CompradoresWindow_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape)
            return;

        Close();
        e.Handled = true;
    }
}
