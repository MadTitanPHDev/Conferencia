using ConferenciaNFs.Infrastructure;
using ConferenciaNFs.Models;

namespace ConferenciaNFs.ViewModels;

public sealed class ItemNotaPrecoLinha : ViewModelBase
{
    private string? _comparacaoResultado;
    private string _textoVsTabela = string.Empty;
    private bool _selecionado;
    private string _motivo = string.Empty;
    private string _compradorNome = string.Empty;

    public ItemNotaPrecoLinha(ItemCompraVsm item)
    {
        Item = item;
    }

    public ItemCompraVsm Item { get; }

    public int CodProd => Item.CodProd;
    public string? BarrasEan => Item.BarrasEan;
    public string? BarrasEanTrib => Item.BarrasEanTrib;
    public string? NomeProd => Item.NomeProd;
    public decimal QuantItemCompra => Item.QuantItemCompra;
    public decimal CustoUnit => Item.CustoNota;
    public string? NumLote => Item.NumLote;
    public DateTime? DataValidade => Item.DataValidade;
    public decimal QuantConferida => Item.QuantConferida;
    public decimal QuantDevol => Item.QuantDevol;

    // Vazio enquanto o estoque nao foi lido, ou se a leitura falhou.
    public string EstoqueTexto { get; private set; } = string.Empty;
    public string EstoqueDataTexto { get; private set; } = string.Empty;
    public string EstoqueMinTexto { get; private set; } = string.Empty;
    public string EstoqueMaxTexto { get; private set; } = string.Empty;
    public decimal? EstoqueValor { get; private set; }
    public decimal? EstoqueMin { get; private set; }
    public decimal? EstoqueMax { get; private set; }
    public DateTime? EstoqueData { get; private set; }
    public bool EstoqueNegativo => EstoqueValor < 0;
    public bool EstoqueAntigo { get; private set; }
    public bool EstoqueSemRegistro { get; private set; }

    /// <summary>Saldo da ultima sugestao de compra antes da entrada; null = sem registro.</summary>
    public void AplicarEstoque(EstoqueSugestaoVsm? saldo, DateTime entrada)
    {
        EstoqueSemRegistro = saldo is null;
        EstoqueValor = saldo?.Estoque;
        EstoqueMin = saldo?.Minimo;
        EstoqueMax = saldo?.Maximo;
        EstoqueData = saldo?.DataSugestao;
        EstoqueAntigo = saldo is not null && EstoqueSugestao.EhAntigo(saldo.DataSugestao, entrada);
        EstoqueTexto = saldo is null ? EstoqueSugestao.Traco : EstoqueSugestao.TextoQuantidade(saldo.Estoque);
        EstoqueMinTexto = saldo is null ? EstoqueSugestao.Traco : EstoqueSugestao.TextoQuantidade(saldo.Minimo);
        EstoqueMaxTexto = saldo is null ? EstoqueSugestao.Traco : EstoqueSugestao.TextoQuantidade(saldo.Maximo);
        EstoqueDataTexto = saldo is null
            ? EstoqueSugestao.SemRegistro
            : EstoqueSugestao.TextoData(saldo.DataSugestao, entrada);

        // Nome vazio avisa a tela que todas as propriedades mudaram.
        OnPropertyChanged(string.Empty);
    }

    // Outras notas em aberto da loja com o mesmo produto. Vazio = nenhuma, ou ainda nao lido.
    public bool TemOutrasNotas => OutrasNotas.Count > 0;
    public decimal? OutrasQuantidade { get; private set; }
    public string OutrasTexto { get; private set; } = string.Empty;
    public string OutrasNumeros { get; private set; } = string.Empty;
    public string OutrasTotalTexto { get; private set; } = string.Empty;
    public IReadOnlyList<OutraNotaDetalhe> OutrasNotas { get; private set; } = [];

    /// <param name="estaNota">Linha desta nota no quadro de detalhes.</param>
    /// <param name="quantidadeDestaNota">Zero quando esta nota ja foi finalizada.</param>
    public void AplicarOutrasNotas(
        IReadOnlyList<NotaAbertaProdutoVsm> outras,
        OutraNotaDetalhe estaNota,
        decimal quantidadeDestaNota,
        DateTime hoje)
    {
        if (outras.Count == 0)
            return;

        OutrasQuantidade = outras.Sum(o => o.Quantidade);
        OutrasTexto = OutrasNotasAbertas.TextoTotal(outras);
        OutrasNumeros = OutrasNotasAbertas.TextoNumeros(outras);
        OutrasTotalTexto = EstoqueSugestao.TextoQuantidade(OutrasQuantidade.Value + quantidadeDestaNota);
        OutrasNotas =
        [
            estaNota,
            .. outras.Select(o => new OutraNotaDetalhe(
                o.NumNota,
                o.NomeForn.Length > 0 ? TextoExibicao.Limpar(o.NomeForn) : o.CnpjForn,
                OutrasNotasAbertas.TextoData(o.DataCompra, hoje),
                EstoqueSugestao.TextoQuantidade(o.Quantidade),
                OutrasNotasAbertas.EhAntiga(o.DataCompra, hoje)))
        ];

        OnPropertyChanged(string.Empty);
    }

    public string EanParaCruzar
    {
        get
        {
            var ean = EanNormalizer.Normalizar(BarrasEan);
            if (EanNormalizer.EhValido(ean))
                return ean;
            return EanNormalizer.Normalizar(BarrasEanTrib);
        }
    }

    public string? ComparacaoResultado
    {
        get => _comparacaoResultado;
        private set
        {
            if (!SetProperty(ref _comparacaoResultado, value))
                return;
            OnPropertyChanged(nameof(ComparacaoRotulo));
        }
    }

    public string ComparacaoRotulo => ComparacaoPrecoValores.ObterRotulo(ComparacaoResultado);

    public string TextoVsTabela
    {
        get => _textoVsTabela;
        private set => SetProperty(ref _textoVsTabela, value);
    }

    public bool Selecionado
    {
        get => _selecionado;
        set => SetProperty(ref _selecionado, value);
    }

    public long CompradorId { get; private set; }

    public string CompradorNome
    {
        get => _compradorNome;
        private set => SetProperty(ref _compradorNome, value);
    }

    public string Motivo
    {
        get => _motivo;
        set => SetProperty(ref _motivo, value ?? string.Empty);
    }

    public void DefinirComprador(long pessoaId, string nome, string motivo)
    {
        CompradorId = pessoaId;
        CompradorNome = nome ?? string.Empty;
        Motivo = motivo ?? string.Empty;
        OnPropertyChanged(nameof(CompradorId));
    }

    public PendenciaCompraItem ParaPendencia() => new()
    {
        Sequencia = Item.Sequencia,
        CodProd = CodProd,
        NomeProd = NomeProd ?? $"Produto {CodProd}",
        BarrasEan = BarrasEan ?? string.Empty,
        Quantidade = QuantItemCompra,
        CustoNota = CustoUnit,
        Motivo = Motivo.Trim()
    };

    public void LimparComparacao()
    {
        ComparacaoResultado = null;
        TextoVsTabela = string.Empty;
    }

    public void AplicarSemEan()
    {
        ComparacaoResultado = ComparacaoPrecoValores.Ambar;
        TextoVsTabela = "Sem EAN";
    }

    public void AplicarForaDaPlanilha()
    {
        ComparacaoResultado = ComparacaoPrecoValores.Cinza;
        TextoVsTabela = "Fora da planilha";
    }

    public void AplicarTabela(
        PrecoTabelaItem tabela,
        decimal custoComparado,
        bool notaComSt,
        string avisoCusto,
        bool peloEanTributario)
    {
        var descrita = ComparacaoPrecoTabela.Descrever(
            custoComparado,
            tabela,
            notaComSt,
            avisoCusto,
            peloEanTributario);
        ComparacaoResultado = descrita.Resultado;
        TextoVsTabela = descrita.Texto;
    }
}
