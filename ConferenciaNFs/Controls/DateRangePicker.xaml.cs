using System.Windows;
using System.Windows.Controls;
using ConferenciaNFs.Infrastructure;

namespace ConferenciaNFs.Controls;

public partial class DateRangePicker : UserControl
{
    public static readonly DependencyProperty StartDateProperty = DependencyProperty.Register(
        nameof(StartDate),
        typeof(DateTime?),
        typeof(DateRangePicker),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnDateChanged));

    public static readonly DependencyProperty EndDateProperty = DependencyProperty.Register(
        nameof(EndDate),
        typeof(DateTime?),
        typeof(DateRangePicker),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnDateChanged));

    public static readonly DependencyProperty TextoExibicaoProperty = DependencyProperty.Register(
        nameof(TextoExibicao),
        typeof(string),
        typeof(DateRangePicker),
        new PropertyMetadata("Selecionar período"));

    private bool _sincronizando;

    public DateRangePicker()
    {
        InitializeComponent();
    }

    public DateTime? StartDate
    {
        get => (DateTime?)GetValue(StartDateProperty);
        set => SetValue(StartDateProperty, value);
    }

    public DateTime? EndDate
    {
        get => (DateTime?)GetValue(EndDateProperty);
        set => SetValue(EndDateProperty, value);
    }

    public string TextoExibicao
    {
        get => (string)GetValue(TextoExibicaoProperty);
        set => SetValue(TextoExibicaoProperty, value);
    }

    private static void OnDateChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is DateRangePicker picker)
            picker.AtualizarTextoECalendario();
    }

    private void Abrir_Click(object sender, RoutedEventArgs e)
    {
        PopupCalendario.IsOpen = Abrir.IsChecked == true;
        if (PopupCalendario.IsOpen)
            AplicarDatasNoCalendario();
    }

    private void PopupCalendario_Closed(object? sender, EventArgs e)
    {
        Abrir.IsChecked = false;
        AplicarSelecaoNoModelo();
    }

    private void Calendario_SelectedDatesChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_sincronizando)
            return;

        var datas = Calendario.SelectedDates;
        if (datas.Count == 0)
            return;

        var inicio = datas.Min().Date;
        var fim = datas.Max().Date;
        CalendarRange.SetStart(Calendario, inicio);
        CalendarRange.SetEnd(Calendario, fim);

        if (datas.Count == 1)
            return;

        AplicarSelecaoNoModelo();
    }

    private void AplicarSelecaoNoModelo()
    {
        var datas = Calendario.SelectedDates;
        if (datas.Count == 0)
            return;

        var inicio = datas.Min().Date;
        var fim = datas.Max().Date;
        _sincronizando = true;
        try
        {
            StartDate = inicio;
            EndDate = fim;
        }
        finally
        {
            _sincronizando = false;
        }

        AtualizarTextoECalendario();
    }

    private void AtualizarTextoECalendario()
    {
        var inicio = StartDate?.Date;
        var fim = EndDate?.Date ?? inicio;
        if (inicio is null)
        {
            TextoExibicao = "Selecionar período";
            return;
        }

        TextoExibicao = fim is null || fim == inicio
            ? DataCompraParser.Formatar(inicio.Value)
            : $"{DataCompraParser.Formatar(inicio.Value)} - {DataCompraParser.Formatar(fim.Value)}";

        if (PopupCalendario.IsOpen)
            AplicarDatasNoCalendario();
    }

    private void AplicarDatasNoCalendario()
    {
        if (_sincronizando)
            return;

        _sincronizando = true;
        try
        {
            var inicio = StartDate?.Date;
            var fim = EndDate?.Date ?? inicio;
            CalendarRange.SetStart(Calendario, inicio);
            CalendarRange.SetEnd(Calendario, fim);

            Calendario.SelectedDates.Clear();
            if (inicio is null)
                return;

            Calendario.DisplayDate = inicio.Value;
            if (fim is null || fim == inicio)
                Calendario.SelectedDates.Add(inicio.Value);
            else
                Calendario.SelectedDates.AddRange(inicio.Value, fim.Value);
        }
        finally
        {
            _sincronizando = false;
        }
    }
}
