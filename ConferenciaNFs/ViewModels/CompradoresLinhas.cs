using System.Globalization;
using ConferenciaNFs.Infrastructure;
using ConferenciaNFs.Models;

namespace ConferenciaNFs.ViewModels;

/// <summary>Cor do texto na tela dos compradores.</summary>
public enum TomTexto
{
    Neutro,
    Bom,
    Alerta,
    Ruim
}

/// <summary>Quadro de total no topo da lista de pedidos. Clicar nele filtra a lista.</summary>
public sealed class QuadroPedidos(FiltroPedidos filtro, string rotulo, bool destaque = false) : ViewModelBase
{
    private string _valor = "0";
    private string _rotulo = rotulo;
    private bool _ativo;

    public FiltroPedidos Filtro { get; } = filtro;
    public bool Destaque { get; } = destaque;
    public string Valor { get => _valor; set => SetProperty(ref _valor, value); }
    public string Rotulo { get => _rotulo; set => SetProperty(ref _rotulo, value); }
    public bool Ativo { get => _ativo; set => SetProperty(ref _ativo, value); }
}

public sealed class CasoPedidoLinha
{
    public required CasoPedido Caso { get; init; }
    public required string Loja { get; init; }
    public required string Produto { get; init; }
    public required string Fornecedor { get; init; }
    public required DepoisDoPedido Depois { get; init; }
    public SugestaoItemVsm? Sugestao { get; init; }

    private PedidoItemVsm Ultimo => Caso.Ultimo;

    public string Codigos => Ultimo.Ean.Trim().Length == 0
        ? Ultimo.CodProd.ToString()
        : $"{Ultimo.CodProd} · {Ultimo.Ean.Trim()}";

    public string Quantidade => EstoqueSugestao.TextoQuantidade(Ultimo.Quantidade);
    public string Retorno => PedidosCompradores.TextoRetorno(Ultimo);
    public TomTexto RetornoTom => CompradoresTexto.Tom(Ultimo);
    public int Vezes => Caso.Pedidos.Count;
    public string UltimoData => CompradoresTexto.Momento(Ultimo.Momento);
    public string UltimoNumero => Ultimo.IdPedido.ToString();
    public string Valor => CompradoresTexto.Dinheiro(Ultimo.Valor);

    public string Estoque => Sugestao is null
        ? EstoqueSugestao.Traco
        : EstoqueSugestao.TextoQuantidade(Sugestao.Estoque);

    public string EstoqueData => Sugestao is null
        ? EstoqueSugestao.SemRegistro
        : EstoqueSugestao.TextoData(Sugestao.Data, Ultimo.Momento);

    public bool EstoqueAntigo => Sugestao is not null && EstoqueSugestao.EhAntigo(Sugestao.Data, Ultimo.Momento);
    public string MinMax => Sugestao is null ? EstoqueSugestao.Traco : CompradoresTexto.MinMax(Sugestao);

    public string DepoisTexto
    {
        get
        {
            if (Depois.Atendido is { } atendido)
                return $"Atendido {CompradoresTexto.Dia(atendido.Data)}";
            if (Depois.Nota is { } nota)
                return $"Com nota {CompradoresTexto.Dia(nota.DataCompra)}";
            return PedidosCompradores.Tem(Ultimo, PedidosCompradores.Recusado) ? "Sem solução" : "Sem nota";
        }
    }

    public string DepoisDetalhe => Depois.Nota is { } nota
        ? $"Nota {nota.NumNota.Trim()} {CompradoresTexto.Situacao(nota)}"
        : Depois.Atendido is null ? string.Empty : "Ainda sem nota";

    public TomTexto DepoisTom => Depois.TemSolucao
        ? TomTexto.Bom
        : PedidosCompradores.Tem(Ultimo, PedidosCompradores.Recusado) ? TomTexto.Ruim : TomTexto.Neutro;
}

/// <summary>Um acontecimento na história do produto na loja.</summary>
public sealed record PassoHistoria(DateTime Momento, string Titulo, string Texto, TomTexto Tom, string Detalhe = "")
{
    public static PassoHistoria De(SugestaoItemVsm s) => new(
        s.Data,
        $"{CompradoresTexto.Momento(s.Data)} · Sugestão",
        s.Nome.Trim(),
        TomTexto.Neutro,
        $"Sugerido {EstoqueSugestao.TextoQuantidade(s.Sugerido)} · estoque {EstoqueSugestao.TextoQuantidade(s.Estoque)}"
            + $" · mín. {EstoqueSugestao.TextoQuantidade(s.Minimo)} · máx. {EstoqueSugestao.TextoQuantidade(s.Maximo)}");

    public static PassoHistoria De(PedidoItemVsm p)
    {
        var recusado = PedidosCompradores.Tem(p, PedidosCompradores.Recusado);
        var retorno = PedidosCompradores.TextoRetorno(p);
        var detalhe = $"Pedida {EstoqueSugestao.TextoQuantidade(p.Quantidade)}";
        if (p.DataRetorno is { } data && !PedidosCompradores.Tem(p, PedidosCompradores.SemRetorno))
            detalhe += $" · retorno {CompradoresTexto.Momento(data.Date + (p.HoraRetorno ?? TimeSpan.Zero))}";

        return new(
            p.Momento,
            $"{CompradoresTexto.Momento(p.Momento)} · Pedido {p.IdPedido}",
            recusado ? $"Recusado: {retorno}" : retorno,
            CompradoresTexto.Tom(p),
            detalhe);
    }

    public static PassoHistoria De(NotaProdutoVsm n) => new(
        // Só há a data: a nota fica depois dos pedidos do mesmo dia.
        n.DataCompra.Date.AddDays(1).AddTicks(-1),
        $"{CompradoresTexto.Dia(n.DataCompra)} · Nota {n.NumNota.Trim()}",
        $"Quantidade {EstoqueSugestao.TextoQuantidade(n.Quantidade)} · {CompradoresTexto.Situacao(n)} no VSM",
        TomTexto.Neutro);
}

public sealed class SugestaoLinha(SugestaoItemVsm item, string loja, string produto)
{
    public string Data => CompradoresTexto.Momento(item.Data);
    public string Sugestao => item.Nome.Trim();
    public string Loja => loja;
    public string Produto => produto;
    public string CodProd => item.CodProd.ToString();
    public string Estoque => EstoqueSugestao.TextoQuantidade(item.Estoque);
    public string MinMax => CompradoresTexto.MinMax(item);
    public string Sugerido => EstoqueSugestao.TextoQuantidade(item.Sugerido);
    public string Preco => CompradoresTexto.Dinheiro(item.Preco);
    public string Comprar => item.Comprar.Trim() switch { "S" => "Sim", "N" => "Não", var letra => letra };
    public string Origem => PedidosCompradores.TextoOrigem(item.Tipo);
    private bool Excluido => item.Status.Trim() == "I";
    public string Situacao => Excluido ? "Excluído" : "Ativo";
    public string SituacaoData => Excluido && item.DataExclusao is { } data ? CompradoresTexto.Momento(data) : string.Empty;
    public TomTexto SituacaoTom => Excluido ? TomTexto.Ruim : TomTexto.Bom;
}

public static class CompradoresTexto
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public static string Dia(DateTime data) => data.ToString("dd/MM", CultureInfo.InvariantCulture);
    public static string Momento(DateTime data) => data.ToString("dd/MM HH:mm", CultureInfo.InvariantCulture);
    public static string Dinheiro(decimal valor) => "R$ " + valor.ToString("N2", PtBr);
    public static string Numero(int valor) => valor.ToString("N0", PtBr);

    public static string MinMax(SugestaoItemVsm s)
        => $"{EstoqueSugestao.TextoQuantidade(s.Minimo)} / {EstoqueSugestao.TextoQuantidade(s.Maximo)}";

    public static string Situacao(NotaProdutoVsm nota)
        => StatusCompraVsm.Rotulo(nota.Status, nota.Reaberta).ToLower(PtBr);

    public static TomTexto Tom(PedidoItemVsm item)
    {
        if (PedidosCompradores.Tem(item, PedidosCompradores.Recusado))
            return TomTexto.Ruim;
        if (PedidosCompradores.Tem(item, PedidosCompradores.SemRetorno))
            return TomTexto.Alerta;
        return PedidosCompradores.Tem(item, PedidosCompradores.Atendido) ? TomTexto.Bom : TomTexto.Neutro;
    }
}
