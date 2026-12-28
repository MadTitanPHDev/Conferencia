using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Markup;

namespace ConferenciaNFs.Infrastructure;

/// <summary>
/// Regras que valem para todas as janelas: numeros no formato brasileiro e nenhuma
/// janela maior que a tela em que abriu.
/// </summary>
public static class JanelaResponsiva
{
    private static bool _registrada;

    public static void Registrar()
    {
        if (_registrada)
            return;

        _registrada = true;

        // Sem isto o WPF formata os valores em ingles ("R$ 1,027.83").
        var idioma = XmlLanguage.GetLanguage("pt-BR");
        FrameworkElement.LanguageProperty.OverrideMetadata(
            typeof(FrameworkElement), new FrameworkPropertyMetadata(idioma));
        FrameworkElement.LanguageProperty.OverrideMetadata(
            typeof(TextElement), new FrameworkPropertyMetadata(idioma));

        EventManager.RegisterClassHandler(
            typeof(Window),
            FrameworkElement.LoadedEvent,
            new RoutedEventHandler((origem, _) => AjustarATela((Window)origem)));
    }

    /// <summary>Encolhe e reposiciona o retangulo para caber na area livre da tela.</summary>
    public static Rect Encaixar(Rect janela, Rect area)
    {
        var largura = Math.Min(janela.Width, area.Width);
        var altura = Math.Min(janela.Height, area.Height);
        var x = Math.Max(area.Left, Math.Min(janela.Left, area.Right - largura));
        var y = Math.Max(area.Top, Math.Min(janela.Top, area.Bottom - altura));
        return new Rect(x, y, largura, altura);
    }

    private static void AjustarATela(Window janela)
    {
        if (janela.WindowState != WindowState.Normal
            || janela.WindowStyle == WindowStyle.None
            || AreaDaTela(janela) is not { } area)
            return;

        janela.MinWidth = Math.Min(janela.MinWidth, area.Width);
        janela.MinHeight = Math.Min(janela.MinHeight, area.Height);

        var atual = new Rect(janela.Left, janela.Top, janela.ActualWidth, janela.ActualHeight);
        var ajustada = Encaixar(atual, area);
        if (ajustada == atual)
            return;

        if (ajustada.Width < atual.Width)
            janela.Width = ajustada.Width;
        if (ajustada.Height < atual.Height)
        {
            janela.SizeToContent = SizeToContent.Manual;
            janela.Height = ajustada.Height;
        }

        janela.Left = ajustada.Left;
        janela.Top = ajustada.Top;
    }

    private static Rect? AreaDaTela(Window janela)
    {
        var monitor = MonitorFromWindow(new WindowInteropHelper(janela).Handle, 0);
        var info = new MonitorInfo { Tamanho = Marshal.SizeOf<MonitorInfo>() };
        if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info))
            return null;

        var origem = PresentationSource.FromVisual(janela)?.CompositionTarget;
        if (origem is null)
            return null;

        var paraWpf = origem.TransformFromDevice;
        return new Rect(
            paraWpf.Transform(new Point(info.Trabalho.Esquerda, info.Trabalho.Topo)),
            paraWpf.Transform(new Point(info.Trabalho.Direita, info.Trabalho.Base)));
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr janela, uint opcoes);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [StructLayout(LayoutKind.Sequential)]
    private struct Retangulo
    {
        public int Esquerda, Topo, Direita, Base;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Tamanho;
        public Retangulo Tela;
        public Retangulo Trabalho;
        public uint Opcoes;
    }
}
