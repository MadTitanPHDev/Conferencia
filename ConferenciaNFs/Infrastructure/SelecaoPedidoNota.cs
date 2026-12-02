using ConferenciaNFs.Models;

namespace ConferenciaNFs.Infrastructure;

/// <summary>
/// Escolhe os pedidos que cobrem a nota: mais produtos em comum, quantidade pedida
/// igual à da nota e data mais próxima. O próximo pedido só entra se ainda faltar produto.
/// </summary>
public static class SelecaoPedidoNota
{
    public static IReadOnlyList<ComparacaoProdutoPedido> Cruzar(
        IReadOnlyList<ComparacaoProdutoPedido> itensNota,
        IReadOnlyList<PedidoCandidatoLinha> linhas,
        int codFornNota,
        DateTime? dataReferencia)
    {
        var restantes = itensNota
            .GroupBy(i => i.CodProd)
            .ToDictionary(g => g.Key, g => g.First());
        var pedidos = linhas
            .Where(l => l.NumPedido > 0 && l.CodProd > 0)
            .GroupBy(l => l.NumPedido)
            .Select(g => new PedidoAgrupado(g.Key, g.ToList()))
            .ToList();
        var atribuido = new Dictionary<int, (long Numero, List<PedidoCandidatoLinha> Linhas)>();

        while (restantes.Count > 0 && pedidos.Count > 0)
        {
            PedidoAgrupado? melhor = null;
            List<int>? cobertos = null;
            foreach (var pedido in pedidos)
            {
                var cobre = pedido.Codigos.Where(restantes.ContainsKey).ToList();
                if (cobre.Count == 0)
                    continue;
                if (melhor is null || Preferir(pedido, cobre, melhor, cobertos!, restantes, codFornNota, dataReferencia))
                {
                    melhor = pedido;
                    cobertos = cobre;
                }
            }

            if (melhor is null || cobertos is null || cobertos.Count == 0)
                break;

            foreach (var codigo in cobertos)
            {
                atribuido[codigo] = (melhor.NumPedido, melhor.LinhasDo(codigo));
                restantes.Remove(codigo);
            }

            pedidos.Remove(melhor);
        }

        return itensNota
            .GroupBy(i => i.CodProd)
            .Select(g => Montar(g.First(), atribuido))
            .ToList();
    }

    private static bool Preferir(
        PedidoAgrupado candidato,
        List<int> cobertos,
        PedidoAgrupado atual,
        List<int> cobertosAtual,
        Dictionary<int, ComparacaoProdutoPedido> restantes,
        int codFornNota,
        DateTime? dataReferencia)
    {
        var cobertura = cobertos.Count.CompareTo(cobertosAtual.Count);
        if (cobertura != 0)
            return cobertura > 0;

        var iguais = QuantidadesIguais(candidato, cobertos, restantes)
            .CompareTo(QuantidadesIguais(atual, cobertosAtual, restantes));
        if (iguais != 0)
            return iguais > 0;

        var fornecedor = (candidato.CodForn == codFornNota).CompareTo(atual.CodForn == codFornNota);
        if (fornecedor != 0)
            return fornecedor > 0;

        var distancia = Distancia(candidato.DataPedido, dataReferencia)
            .CompareTo(Distancia(atual.DataPedido, dataReferencia));
        if (distancia != 0)
            return distancia < 0;

        return candidato.NumPedido < atual.NumPedido;
    }

    private static int QuantidadesIguais(
        PedidoAgrupado pedido,
        List<int> cobertos,
        Dictionary<int, ComparacaoProdutoPedido> restantes)
    {
        var iguais = 0;
        foreach (var codigo in cobertos)
        {
            var pedida = pedido.LinhasDo(codigo).Sum(l => l.QuantPed);
            if (Math.Abs(pedida - restantes[codigo].QtdNota) < 0.001m)
                iguais++;
        }

        return iguais;
    }

    private static int Distancia(DateTime? dataPedido, DateTime? referencia)
    {
        if (dataPedido is null || referencia is null)
            return 9999;
        return Math.Abs((dataPedido.Value.Date - referencia.Value.Date).Days);
    }

    private static ComparacaoProdutoPedido Montar(
        ComparacaoProdutoPedido item,
        Dictionary<int, (long Numero, List<PedidoCandidatoLinha> Linhas)> atribuido)
    {
        if (!atribuido.TryGetValue(item.CodProd, out var escolha))
            return item;

        var linhas = escolha.Linhas;
        var atendidaInformada = linhas.Any(l => l.QuantAtend.HasValue);
        var qtdAtendida = linhas.Sum(l => l.QuantAtend ?? 0);
        var qtdPedida = linhas.Sum(l => l.QuantPed);
        var pesos = linhas
            .Select(l => atendidaInformada ? l.QuantAtend ?? 0 : l.QuantPed)
            .ToList();
        var pesoTotal = pesos.Sum();
        decimal preco;
        decimal desconto;
        if (pesoTotal == 0)
        {
            preco = linhas.Count == 0 ? 0 : linhas.Average(l => l.ValorUnit);
            desconto = linhas.Count == 0 ? 0 : linhas.Average(l => l.PercDescForn);
        }
        else
        {
            preco = linhas.Zip(pesos, (l, peso) => peso * l.ValorUnit).Sum() / pesoTotal;
            desconto = linhas.Zip(pesos, (l, peso) => peso * l.PercDescForn).Sum() / pesoTotal;
        }

        return new ComparacaoProdutoPedido
        {
            CodProd = item.CodProd,
            QtdNota = item.QtdNota,
            ValorItem = item.ValorItem,
            DescontoNota = item.DescontoNota,
            PrecoUnitarioNota = item.PrecoUnitarioNota,
            QtdAtendida = qtdAtendida,
            QtdPedida = qtdPedida,
            PrecoUnitarioPedido = preco,
            DescontoPedido = desconto,
            TemPedidoNumero = 1,
            AtendidaInformada = atendidaInformada,
            NumerosPedido = escolha.Numero.ToString()
        };
    }

    private sealed class PedidoAgrupado
    {
        private readonly Dictionary<int, List<PedidoCandidatoLinha>> _porProduto;

        public PedidoAgrupado(long numPedido, List<PedidoCandidatoLinha> linhas)
        {
            NumPedido = numPedido;
            CodForn = linhas[0].CodForn;
            DataPedido = linhas[0].DataPedido;
            _porProduto = linhas
                .GroupBy(l => l.CodProd)
                .ToDictionary(g => g.Key, g => g.ToList());
        }

        public long NumPedido { get; }
        public int CodForn { get; }
        public DateTime? DataPedido { get; }
        public IEnumerable<int> Codigos => _porProduto.Keys;
        public List<PedidoCandidatoLinha> LinhasDo(int codProd) => _porProduto[codProd];
    }
}
