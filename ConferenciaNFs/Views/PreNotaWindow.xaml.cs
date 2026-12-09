using System.Windows;
using ConferenciaNFs.Data;
using ConferenciaNFs.Infrastructure;
using ConferenciaNFs.Models;
using ConferenciaNFs.ViewModels;

namespace ConferenciaNFs.Views;

public partial class PreNotaWindow : Window
{
    public PreNotaWindow(
        NotaFiscalRepository repository,
        VsmComprasReader? reader,
        NotaFiscal nota,
        PreNotaModo modo = PreNotaModo.Criacao,
        DevolucaoItem? devolucao = null,
        string? linkPrint = null)
    {
        InitializeComponent();
        var vm = new PreNotaViewModel(repository, reader, nota, modo, devolucao, linkPrint);
        vm.Fechar = () =>
        {
            DialogResult = true;
            Close();
        };
        DataContext = vm;
        WindowPinService.Instance.RegistrarJanela(this);
        Loaded += (_, _) => TxtFiltro.Focus();
    }

    public bool Confirmou => DataContext is PreNotaViewModel vm && vm.Confirmou;

    public IReadOnlyList<long> NotasRepintadas =>
        DataContext is PreNotaViewModel vm ? vm.NotasRepintadas : [];

    public IReadOnlyList<DevolucaoItemPreNota> ItensGravados =>
        DataContext is PreNotaViewModel vm ? vm.ItensGravados : [];

    private void LinkPrint_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (DataContext is PreNotaViewModel viewModel)
            viewModel.CopiarLink();
        e.Handled = true;
    }

    private void Cancelar_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
