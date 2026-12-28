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
            return "Esta divergência já foi respondida.";

        if (novaPessoaId <= 0)
            return "Escolha quem vai receber a divergência.";

        if (pessoaAtualId == novaPessoaId)
            return "A divergência já está com essa pessoa.";

        return null;
    }
}
