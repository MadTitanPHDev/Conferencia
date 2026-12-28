using System.Windows;
using ConferenciaNFs.Infrastructure;

namespace ConferenciaNFs;

public partial class App : Application
{
    public App()
    {
        JanelaResponsiva.Registrar();
    }

    private void Application_Startup(object sender, StartupEventArgs e)
    {
        if (ModoTeste.Ativo)
            FaixaTeste.Registrar();

        // O store cria/migra o arquivo em %AppData% antes de qualquer leitura.
        AppSettingsStore.Instance.Recarregar();
        ThemeService.Instance.Inicializar();
        InicioComWindows.Garantir();

        var mainWindow = new MainWindow();
        mainWindow.Show();

        // Nao bloqueia a abertura; so pergunta se houver release mais nova no GitHub.
        _ = AppUpdateService.VerificarAsync(mainWindow);
    }
}
