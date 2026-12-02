using ConferenciaNFs.Data;
using ConferenciaNFs.ViewModels;

namespace ConferenciaNFs.Views;

public partial class AlertasItemWindow
{
    public AlertasItemWindow(NotaFiscalRepository repository)
    {
        InitializeComponent();
        DataContext = new AlertasItemViewModel(repository);
    }
}
