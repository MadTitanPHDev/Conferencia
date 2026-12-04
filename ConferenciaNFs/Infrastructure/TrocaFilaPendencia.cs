using ConferenciaNFs.Models;

namespace ConferenciaNFs.Infrastructure;

/// <summary>
/// Passa uma divergência aberta para outra pessoa. A nota, os itens, o motivo,
/// o remetente e o link do print não entram nesta decisão.
/// </summary>
public static class TrocaFilaPendencia
{
    public static string? Validar(string? statusPendencia, long pessoaAtualId, long novaPessoaId)
    {
        if (!PendenciaConferenciaLeitura.ApareceNaLista(statusPendencia))
            return "Esta divergencia ja foi respondida.";

        if (novaPessoaId <= 0)
            return "Escolha quem vai receber a divergencia.";

        if (pessoaAtualId == novaPessoaId)
            return "A divergencia ja esta com essa pessoa.";

        return null;
    }
}
