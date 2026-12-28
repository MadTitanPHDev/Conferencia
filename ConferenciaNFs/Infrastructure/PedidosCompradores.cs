using ConferenciaNFs.Models;

namespace ConferenciaNFs.Infrastructure;

public enum FiltroPedidos
{
    Todos,
    Atendidos,
    SemRetorno,
    Recusados,
    SemSolucao
}

/// <summary>Um produto em uma loja, com os pedidos que entraram no filtro, do mais antigo ao mais novo.</summary>
public sealed record CasoPedido(IReadOnlyList<PedidoItemVsm> Pedidos)
{
    public PedidoItemVsm Ultimo => Pedidos[^1];
    public (int Loja, int Produto) Chave => Ultimo.Chave;
}

/// <summary>O que veio depois do último pedido do caso. Os dois vazios: nada chegou.</summary>
public sealed record DepoisDoPedido(PedidoItemVsm? Atendido, NotaProdutoVsm? Nota)
{
    public bool TemSolucao => Atendido is not null || Nota is not null;
}

/// <summary>Regras da tela dos compradores.</summary>
public static class PedidosCompradores
{
    /// <summary>pedidoitens.STATUSPROD.</summary>
    public const string Atendido = "F";
    public const string SemRetorno = "A";
    public const string Recusado = "X";

    /// <summary>Período máximo de uma busca, para não pesar no VSM.</summary>
    public const int DiasMaximo = 15;

    /// <summary>Até quantos dias depois do período se procura pedido atendido ou nota.</summary>
    public const int DiasDepois = 30;

    /// <summary>Distância máxima entre a sugestão e o pedido que ela pode ter gerado.</summary>
    public const int DiasSugestao = 7;

    /// <summary>Numero da equipe de cada CODLOJA. Loja sem ordem cadastrada fica de fora.</summary>
    public static IReadOnlyDictionary<int, int> NumerosDasLojas(
        IEnumerable<LojaVsmMap> lojas,
        IEnumerable<LojaOrdem> ordens)
    {
        var porApelido = ordens.ToDictionary(o => LojaAliasNormalizer.Normalizar(o.ApelidoLoja), o => o.NumeroOrdem);
        return lojas
            .Where(l => porApelido.ContainsKey(LojaAliasNormalizer.Normalizar(l.ApelidoLoja)))
            .ToDictionary(l => l.CodLoja, l => porApelido[LojaAliasNormalizer.Normalizar(l.ApelidoLoja)]);
    }

    public static bool Tem(PedidoItemVsm item, string status)
        => string.Equals(item.Status.Trim(), status, StringComparison.OrdinalIgnoreCase);

    public static bool EhNumero(string texto) => texto.Length > 0 && texto.All(char.IsAsciiDigit);

    /// <summary>EAN tem 8 dígitos ou mais; o código do VSM tem menos.</summary>
    public static bool EhCodigoProduto(string texto) => texto.Length < 8 && EhNumero(texto);

    /// <summary>
    /// Agrupa por loja e produto. SemSolucao agrupa como Recusados; quem chama separa depois.
    /// As lojas seguem o numero da equipe (LojaOrdem), que nas lojas 2 a 5 difere do CODLOJA.
    /// </summary>
    public static IReadOnlyList<CasoPedido> Agrupar(
        IEnumerable<PedidoItemVsm> itens,
        FiltroPedidos filtro,
        Func<int, int> numeroDaLoja)
    {
        var status = filtro switch
        {
            FiltroPedidos.Atendidos => Atendido,
            FiltroPedidos.SemRetorno => SemRetorno,
            FiltroPedidos.Recusados or FiltroPedidos.SemSolucao => Recusado,
            _ => null
        };

        return itens
            .Where(i => status is null || Tem(i, status))
            .GroupBy(i => i.Chave)
            .Select(g => new CasoPedido(g.OrderBy(i => i.IdPedido).ToList()))
            .OrderBy(c => numeroDaLoja(c.Chave.Loja))
            .ThenBy(c => c.Chave.Loja)
            .ThenByDescending(c => c.Ultimo.IdPedido)
            .ThenBy(c => c.Chave.Produto)
            .ToList();
    }

    /// <summary>
    /// Pedido atendido mais novo que o último do caso, e a primeira nota emitida do dia dele em diante.
    /// </summary>
    public static DepoisDoPedido Depois(
        CasoPedido caso,
        ILookup<(int Loja, int Produto), PedidoItemVsm> atendidos,
        ILookup<(int Loja, int Produto), NotaProdutoVsm> notas)
        => new(
            atendidos[caso.Chave]
                .Where(a => a.IdPedido > caso.Ultimo.IdPedido)
                .MinBy(a => a.IdPedido),
            notas[caso.Chave]
                .Where(n => n.DataEmissao.Date >= caso.Ultimo.Data.Date)
                .MinBy(n => (n.DataEmissao, n.CodCompra)));

    /// <summary>
    /// Procura por código, EAN ou número do pedido quando o texto é número; senão, pelo nome.
    /// Mantém todos os pedidos do produto na loja, para a contagem não mudar com a busca.
    /// </summary>
    public static IReadOnlyList<PedidoItemVsm> Procurar(
        IReadOnlyList<PedidoItemVsm> itens,
        string texto,
        IReadOnlyDictionary<int, string> nomes)
    {
        texto = texto.Trim();
        if (texto.Length == 0)
            return itens;

        Func<PedidoItemVsm, bool> casa;
        if (EhNumero(texto))
        {
            casa = i => i.CodProd.ToString() == texto
                || i.IdPedido.ToString() == texto
                || i.Ean.Trim().TrimStart('0') == texto.TrimStart('0');
        }
        else
        {
            var palavras = texto.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            casa = i => nomes.TryGetValue(i.CodProd, out var nome)
                && palavras.All(p => nome.Contains(p, StringComparison.OrdinalIgnoreCase));
        }

        var chaves = itens.Where(casa).Select(i => i.Chave).ToHashSet();
        return itens.Where(i => chaves.Contains(i.Chave)).ToList();
    }

    /// <summary>Para cada pedido, a última sugestão da loja com o produto nos dias anteriores.</summary>
    public static IReadOnlyList<SugestaoItemVsm> SugestoesDosPedidos(
        IEnumerable<PedidoItemVsm> pedidos,
        IReadOnlyList<SugestaoItemVsm> sugestoes)
        => pedidos
            .Select(p => sugestoes
                .Where(s => s.Data <= p.Momento && s.Data >= p.Momento.AddDays(-DiasSugestao))
                .MaxBy(s => (s.Data, s.IdItem)))
            .OfType<SugestaoItemVsm>()
            .DistinctBy(s => s.IdItem)
            .ToList();

    public static string TextoRetorno(PedidoItemVsm item)
    {
        if (Tem(item, Recusado))
            return item.Mensagem.Trim() is { Length: > 0 } motivo ? motivo : "Recusado sem motivo";
        if (Tem(item, SemRetorno))
            return "Sem retorno";
        if (Tem(item, Atendido))
            return $"Atendido {EstoqueSugestao.TextoQuantidade(item.Atendida ?? 0)} de {EstoqueSugestao.TextoQuantidade(item.Quantidade)}";
        return item.Status.Trim() is { Length: > 0 } letra ? letra : EstoqueSugestao.Traco;
    }

    /// <summary>sugestaoitens.TIPO. As demais letras aparecem como estão.</summary>
    public static string TextoOrigem(string tipo) => tipo.Trim().ToUpperInvariant() switch
    {
        "S" => "Automático",
        "M" => "Manual",
        "" => EstoqueSugestao.Traco,
        var letra => letra
    };
}
