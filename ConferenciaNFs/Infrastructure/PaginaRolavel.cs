using System.Windows;
using System.Windows.Controls;

namespace ConferenciaNFs.Infrastructure;

/// <summary>
/// Pagina com uma lista no meio. Enquanto ha altura, a lista ocupa o que sobra; quando a
/// janela fica baixa demais, a lista guarda o MinHeight da sua linha e a pagina inteira rola.
/// Um ScrollViewer comum daria altura infinita a lista e ela carregaria todas as linhas.
/// </summary>
public sealed class PaginaRolavel : ScrollViewer
{
    private Conteudo? _conteudo;

    public PaginaRolavel()
    {
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        Focusable = false;
    }

    protected override void OnInitialized(EventArgs e)
    {
        base.OnInitialized(e);
        if (Content is not Grid grade)
            return;

        Content = null;
        _conteudo = new Conteudo { Child = grade };
        Content = _conteudo;
    }

    protected override Size MeasureOverride(Size limite)
    {
        _conteudo?.DefinirAltura(limite.Height);
        return base.MeasureOverride(limite);
    }

    private sealed class Conteudo : Decorator
    {
        private double _altura = double.PositiveInfinity;

        public void DefinirAltura(double altura)
        {
            if (_altura.Equals(altura))
                return;

            _altura = altura;
            InvalidateMeasure();
        }

        protected override Size MeasureOverride(Size limite)
        {
            if (Child is not Grid grade || double.IsInfinity(_altura))
                return base.MeasureOverride(limite);

            grade.Measure(new Size(limite.Width, _altura));
            var altura = Math.Max(_altura, AlturaNecessaria(grade));
            if (altura > _altura)
                grade.Measure(new Size(limite.Width, altura));

            return new Size(grade.DesiredSize.Width, altura);
        }

        private static double AlturaNecessaria(Grid grade)
        {
            var total = grade.Margin.Top + grade.Margin.Bottom;
            for (var i = 0; i < grade.RowDefinitions.Count; i++)
            {
                var linha = grade.RowDefinitions[i];
                if (linha.Height.IsStar)
                {
                    total += linha.MinHeight;
                    continue;
                }

                var conteudo = linha.Height.IsAbsolute ? linha.Height.Value : 0;
                foreach (UIElement filho in grade.Children)
                {
                    if (linha.Height.IsAuto && Grid.GetRow(filho) == i && Grid.GetRowSpan(filho) == 1)
                        conteudo = Math.Max(conteudo, filho.DesiredSize.Height);
                }

                total += Math.Max(conteudo, linha.MinHeight);
            }

            return total;
        }
    }
}
