using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ConferenciaNFs.Infrastructure;

/// <summary>
/// Na versao de teste, poe uma faixa laranja no topo e "[TESTE]" no titulo de toda janela.
/// </summary>
public static class FaixaTeste
{
    private static readonly DependencyProperty AplicadaProperty = DependencyProperty.RegisterAttached(
        "Aplicada", typeof(bool), typeof(FaixaTeste), new PropertyMetadata(false));

    public static void Registrar()
    {
        EventManager.RegisterClassHandler(
            typeof(Window),
            FrameworkElement.LoadedEvent,
            new RoutedEventHandler((origem, _) => Aplicar((Window)origem)));
    }

    private static void Aplicar(Window janela)
    {
        if ((bool)janela.GetValue(AplicadaProperty) || janela.Content is not UIElement conteudo)
            return;

        janela.SetValue(AplicadaProperty, true);
        janela.Title = $"[TESTE] {janela.Title}";

        var faixa = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0xC2, 0x41, 0x0C)),
            Padding = new Thickness(8, 4, 8, 4),
            Child = new TextBlock
            {
                Text = $"TESTE - banco {ModoTeste.BancoPermitido}",
                Foreground = Brushes.White,
                FontWeight = FontWeights.Bold,
                FontSize = 12,
                TextTrimming = TextTrimming.CharacterEllipsis,
                HorizontalAlignment = HorizontalAlignment.Center
            }
        };

        janela.Content = null;
        var painel = new DockPanel();
        DockPanel.SetDock(faixa, Dock.Top);
        painel.Children.Add(faixa);
        painel.Children.Add(conteudo);
        janela.Content = painel;
    }
}
