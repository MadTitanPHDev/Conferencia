using System.Globalization;
using System.Text.RegularExpressions;

namespace ConferenciaNFs.Infrastructure;

public readonly record struct TermoComprador(string TermoChave, long PessoaId);

/// <summary>
/// A planilha sugere uma pessoa quando um termo dela aparece no fornecedor ou no produto.
/// Empate entre pessoas não escolhe ninguém: o operador troca na hora.
/// </summary>
public static class SugestaoComprador
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public static string ChaveBusca(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
            return string.Empty;

        var minusculo = texto.Trim().ToLower(PtBr);
        var letras = new string(minusculo.Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray());
        var partes = letras.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return string.Join(' ', partes);
    }

    public static bool TermoAparece(string textoChave, string termoChave)
    {
        if (textoChave.Length == 0 || termoChave.Length == 0)
            return false;

        if (termoChave.Length < 4)
        {
            return textoChave.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Any(token => token == termoChave);
        }

        return Regex.IsMatch(
            textoChave,
            $@"(^| ){Regex.Escape(termoChave)}( |$)",
            RegexOptions.CultureInvariant);
    }

    public static long? Sugerir(IEnumerable<string?> textos, IEnumerable<TermoComprador> termos)
    {
        var fontes = textos
            .Select(ChaveBusca)
            .Where(texto => texto.Length > 0)
            .Distinct()
            .ToList();
        if (fontes.Count == 0)
            return null;

        var pontos = new Dictionary<long, int>();
        foreach (var termo in termos)
        {
            if (termo.PessoaId <= 0 || termo.TermoChave.Length == 0)
                continue;
            if (!fontes.Any(fonte => TermoAparece(fonte, termo.TermoChave)))
                continue;

            pontos.TryGetValue(termo.PessoaId, out var atual);
            pontos[termo.PessoaId] = atual + 1;
        }

        if (pontos.Count == 0)
            return null;

        var maior = pontos.Values.Max();
        var melhores = pontos.Where(par => par.Value == maior).Select(par => par.Key).ToList();
        return melhores.Count == 1 ? melhores[0] : null;
    }
}
