using System.Globalization;
using ConferenciaNFs.Models;

namespace ConferenciaNFs.Infrastructure;

/// <summary>
/// Leitura da divergência enviada. A lista só mostra pendência aberta.
/// O período da conferência não entra nessa decisão.
/// </summary>
public static class PendenciaConferenciaLeitura
{
    public static bool ApareceNaLista(string? statusPendencia) =>
        string.Equals(
            statusPendencia?.Trim(),
            StatusPendenciaCompraValues.Aberta,
            StringComparison.OrdinalIgnoreCase);

    public static bool ApareceComoConcluida(string? statusPendencia)
    {
        var status = statusPendencia?.Trim() ?? string.Empty;
        return string.Equals(status, StatusPendenciaCompraValues.Ficou, StringComparison.OrdinalIgnoreCase)
            || string.Equals(status, StatusPendenciaCompraValues.Devolvida, StringComparison.OrdinalIgnoreCase);
    }

    public static string JuntarObservacao(string? observacaoNota, string? observacaoPendencia)
    {
        var nota = (observacaoNota ?? string.Empty).Trim();
        var pendencia = (observacaoPendencia ?? string.Empty).Trim();
        if (pendencia.Length == 0)
            return nota;
        if (nota.Length == 0)
            return pendencia;
        if (nota.Contains(pendencia, StringComparison.OrdinalIgnoreCase))
            return nota;
        return $"{nota} | {pendencia}";
    }

    public static string TextoItens(IEnumerable<PendenciaCompraItem> itens)
    {
        var nomes = itens
            .OrderBy(i => i.Sequencia)
            .Select(i => string.IsNullOrWhiteSpace(i.NomeProd)
                ? $"Produto {i.CodProd}"
                : i.NomeProd.Trim())
            .Where(nome => nome.Length > 0);
        return string.Join(" · ", nomes);
    }

    public static string TextoItensDetalhe(IEnumerable<PendenciaCompraItem> itens) =>
        JuntarDetalhe(itens.Select(i => (i.Sequencia, i.CodProd, i.NomeProd, i.Quantidade, i.Motivo)));

    public static string TextoItensDetalhe(IEnumerable<DevolucaoItemPreNota> itens) =>
        JuntarDetalhe(itens.Select(i => (i.Sequencia, i.CodProd, i.NomeProd, i.Quantidade, i.Motivo)));

    /// <summary>
    /// Frase da nota selecionada na conferência. Amarelo sem envio fica vazio.
    /// Vermelho e laranja usam os itens da devolução.
    /// </summary>
    public static string TextoFaixa(
        string? status,
        string? destino,
        string? itensEnviados,
        bool temDevolucao,
        string? itensDevolucao)
    {
        var cor = status?.Trim() ?? string.Empty;
        if (cor.Equals(StatusConferenciaValues.Vermelho, StringComparison.OrdinalIgnoreCase)
            || cor.Equals(StatusConferenciaValues.Laranja, StringComparison.OrdinalIgnoreCase))
        {
            var devolvidos = (itensDevolucao ?? string.Empty).Trim();
            if (devolvidos.Length > 0)
                return $"Devolução: {devolvidos}";
            return temDevolucao ? "Devolução sem item gravado." : string.Empty;
        }

        if (!cor.Equals(StatusConferenciaValues.Amarelo, StringComparison.OrdinalIgnoreCase))
            return string.Empty;

        var pessoa = (destino ?? string.Empty).Trim();
        if (pessoa.Length == 0)
            return string.Empty;

        var enviados = (itensEnviados ?? string.Empty).Trim();
        var aguardando = RotuloAguardando(pessoa);
        return enviados.Length == 0 ? $"{aguardando}." : $"{aguardando}: {enviados}";
    }

    public static string RotuloAguardando(string? destino)
    {
        var pessoa = (destino ?? string.Empty).Trim();
        return pessoa.Length == 0 ? string.Empty : $"Aguardando {pessoa}";
    }

    /// <summary>
    /// Texto da coluna Observação. A observação da nota vem primeiro.
    /// O texto da pendência só aparece quando a nota não tem o seu.
    /// </summary>
    public static string ObservacaoParaExibir(string? observacaoNota, string? observacaoPendencia)
    {
        var nota = UmaLinha(observacaoNota);
        if (nota.Length > 0)
            return nota;
        return UmaLinha(observacaoPendencia);
    }

    private static string UmaLinha(string? texto)
    {
        var valor = (texto ?? string.Empty)
            .Replace("\r\n", " ", StringComparison.Ordinal)
            .Replace('\n', ' ')
            .Replace('\r', ' ')
            .Trim();
        while (valor.Contains("  ", StringComparison.Ordinal))
            valor = valor.Replace("  ", " ", StringComparison.Ordinal);
        return valor;
    }

    private static string JuntarDetalhe(
        IEnumerable<(int Sequencia, int CodProd, string NomeProd, decimal Quantidade, string Motivo)> itens)
    {
        var partes = itens
            .OrderBy(i => i.Sequencia)
            .Select(i =>
            {
                var nome = string.IsNullOrWhiteSpace(i.NomeProd)
                    ? $"Produto {i.CodProd}"
                    : i.NomeProd.Trim();
                var qtd = i.Quantidade.ToString("0.####", CultureInfo.GetCultureInfo("pt-BR"));
                var motivo = (i.Motivo ?? string.Empty).Trim();
                return motivo.Length == 0
                    ? $"{nome} · qtd {qtd}"
                    : $"{nome} · qtd {qtd} · {motivo}";
            })
            .Where(texto => texto.Length > 0);
        return string.Join("; ", partes);
    }

    public static void CopiarDestinoParaVisivel(NotaFiscal visivel, IEnumerable<NotaFiscal> grupo)
    {
        if (!string.IsNullOrWhiteSpace(visivel.DestinoPendencia))
            return;

        var fonte = grupo.FirstOrDefault(n =>
            n.Id != visivel.Id
            && !string.IsNullOrWhiteSpace(n.DestinoPendencia)
            && UnificacaoNotasConferencia.MesmaIdentidade(visivel, n)
            && string.Equals(
                n.StatusConferencia,
                visivel.StatusConferencia,
                StringComparison.OrdinalIgnoreCase));

        if (fonte is null)
            return;

        visivel.DestinoPendencia = fonte.DestinoPendencia;
        visivel.EnviadoPorPendencia = fonte.EnviadoPorPendencia;
        visivel.ItensPendencia = fonte.ItensPendencia;
        visivel.ObservacaoPendencia = fonte.ObservacaoPendencia;
    }

    public static void CopiarDevolucaoParaVisivel(NotaFiscal visivel, IEnumerable<NotaFiscal> grupo)
    {
        var cor = visivel.StatusConferencia?.Trim() ?? string.Empty;
        var mostraDevolucao = cor.Equals(StatusConferenciaValues.Vermelho, StringComparison.OrdinalIgnoreCase)
            || cor.Equals(StatusConferenciaValues.Laranja, StringComparison.OrdinalIgnoreCase);
        if (!mostraDevolucao || (visivel.TemDevolucao && !string.IsNullOrWhiteSpace(visivel.ItensDevolucao)))
            return;

        var notas = grupo as IList<NotaFiscal> ?? grupo.ToList();
        var fonte = notas.FirstOrDefault(n =>
                n.Id != visivel.Id
                && n.TemDevolucao
                && !string.IsNullOrWhiteSpace(n.ItensDevolucao)
                && UnificacaoNotasConferencia.MesmaIdentidade(visivel, n))
            ?? notas.FirstOrDefault(n =>
                n.Id != visivel.Id
                && n.TemDevolucao
                && UnificacaoNotasConferencia.MesmaIdentidade(visivel, n));

        if (fonte is null)
            return;

        visivel.TemDevolucao = true;
        visivel.ItensDevolucao = fonte.ItensDevolucao;
    }
}
