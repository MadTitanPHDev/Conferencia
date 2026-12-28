using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace ConferenciaNFs.Infrastructure;

/// <summary>
/// Impede que as colunas sumam em janelas estreitas: cada uma guarda a sua largura e a
/// tabela ganha rolagem lateral. Texto que nao cabe termina em "..." e aparece inteiro
/// ao passar o mouse.
/// </summary>
public static class GradeResponsiva
{
    private const double MinimoPadraoWpf = 20;
    private const double MinimoColunaElastica = 150;
    private const double FolgaCabecalho = 24;

    public static readonly DependencyProperty AtivaProperty = DependencyProperty.RegisterAttached(
        "Ativa", typeof(bool), typeof(GradeResponsiva), new PropertyMetadata(false, AoMudar));

    private static readonly DependencyProperty DicaPropriaProperty = DependencyProperty.RegisterAttached(
        "DicaPropria", typeof(bool), typeof(GradeResponsiva), new PropertyMetadata(false));

    static GradeResponsiva()
    {
        EventManager.RegisterClassHandler(
            typeof(DataGridCell), UIElement.MouseEnterEvent, new MouseEventHandler(AoEntrarNaCelula));
    }

    public static bool GetAtiva(DependencyObject alvo) => (bool)alvo.GetValue(AtivaProperty);

    public static void SetAtiva(DependencyObject alvo, bool valor) => alvo.SetValue(AtivaProperty, valor);

    private static void AoMudar(DependencyObject alvo, DependencyPropertyChangedEventArgs e)
    {
        if (alvo is not DataGrid grade || e.NewValue is not true)
            return;

        // O estilo e aplicado antes de as colunas do XAML existirem.
        if (grade.IsInitialized)
            Preparar(grade);
        else
            grade.Initialized += (_, _) => Preparar(grade);
    }

    private static void Preparar(DataGrid grade)
    {
        foreach (var coluna in grade.Columns)
        {
            AjustarLargura(grade, coluna);
            if (coluna is DataGridTextColumn texto)
                texto.ElementStyle = ComReticencias(texto.ElementStyle);
        }
    }

    private static void AjustarLargura(DataGrid grade, DataGridColumn coluna)
    {
        var titulo = coluna.Header as string ?? (coluna.Header as TextBlock)?.Text;
        var cabecalho = !string.IsNullOrEmpty(titulo)
            ? LarguraTexto(titulo, grade.FontFamily, FontWeights.SemiBold, 12) + FolgaCabecalho
            : 0;

        if (coluna.Width.IsAbsolute)
        {
            var largura = Math.Max(coluna.Width.Value, cabecalho);
            if (largura > coluna.Width.Value)
                coluna.Width = new DataGridLength(largura);
            if (coluna.MinWidth <= MinimoPadraoWpf)
                coluna.MinWidth = Math.Min(largura, coluna.MaxWidth);
        }
        else if (coluna.MinWidth <= MinimoPadraoWpf)
        {
            coluna.MinWidth = coluna.Width.IsStar ? Math.Max(MinimoColunaElastica, cabecalho) : cabecalho;
        }

        if (coluna.MinWidth < cabecalho && cabecalho <= coluna.MaxWidth)
            coluna.MinWidth = cabecalho;
    }

    private static Style ComReticencias(Style? original)
    {
        for (var estilo = original; estilo is not null; estilo = estilo.BasedOn)
        {
            if (estilo.Setters.OfType<Setter>().Any(s =>
                    s.Property == TextBlock.TextTrimmingProperty || s.Property == TextBlock.TextWrappingProperty))
                return original!;
        }

        var novo = new Style(typeof(TextBlock), original);
        novo.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
        return novo;
    }

    private static void AoEntrarNaCelula(object origem, MouseEventArgs e)
    {
        if (origem is not DataGridCell { Content: TextBlock texto })
            return;

        var dicaPropria = (bool)texto.GetValue(DicaPropriaProperty);
        if (texto.ToolTip is not null && !dicaPropria)
            return;

        if (EstaCortado(texto))
        {
            texto.ToolTip = texto.Text;
            texto.SetValue(DicaPropriaProperty, true);
        }
        else if (dicaPropria)
        {
            texto.ClearValue(FrameworkElement.ToolTipProperty);
            texto.ClearValue(DicaPropriaProperty);
        }
    }

    private static bool EstaCortado(TextBlock texto)
        => texto.TextWrapping == TextWrapping.NoWrap
           && !string.IsNullOrEmpty(texto.Text)
           && LarguraTexto(texto.Text, texto.FontFamily, texto.FontWeight, texto.FontSize) > texto.ActualWidth + 0.5;

    private static double LarguraTexto(string texto, FontFamily fonte, FontWeight peso, double tamanho)
        => new FormattedText(
            texto,
            CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            new Typeface(fonte, FontStyles.Normal, peso, FontStretches.Normal),
            tamanho,
            Brushes.Black,
            1.0).WidthIncludingTrailingWhitespace;
}
