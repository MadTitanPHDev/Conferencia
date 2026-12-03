using System.IO;
using System.Media;
using System.Windows;

namespace ConferenciaNFs.Infrastructure;

public static class AvisoPendenciaSom
{
    public const int VolumeMinimo = 20;

    private static readonly Uri Arquivo = new(
        "pack://application:,,,/Assets/mixkit-software-interface-back-2575.wav",
        UriKind.Absolute);

    private static SoundPlayer? _player;
    private static MemoryStream? _stream;

    public static int NormalizarPercentual(int valor)
    {
        if (valor <= 0)
            return 100;
        if (valor < VolumeMinimo)
            return VolumeMinimo;
        if (valor > 100)
            return 100;
        return valor;
    }

    public static void Tocar()
    {
        var recurso = Application.GetResourceStream(Arquivo);
        if (recurso is null)
            return;

        var memoria = new MemoryStream();
        recurso.Stream.CopyTo(memoria);
        var bytes = memoria.ToArray();
        AplicarVolume(bytes, NormalizarPercentual(AppSettingsStore.Instance.Data.VolumeNotificacao) / 100d);
        memoria = new MemoryStream(bytes);
        memoria.Position = 0;

        var player = new SoundPlayer(memoria);
        player.Load();
        player.Play();

        _player = player;
        _stream = memoria;
    }

    public static void AplicarVolume(byte[] wav, double fator)
    {
        if (wav.Length < 44 || fator >= 0.999)
            return;

        fator = Math.Clamp(fator, VolumeMinimo / 100d, 1d);
        if (!TryLocalizarDados(wav, out var inicio, out var tamanho, out var formato, out var bits))
            return;
        if (formato != 1 || bits != 16 || tamanho < 2)
            return;

        var fim = Math.Min(wav.Length, inicio + tamanho);
        for (var i = inicio; i + 1 < fim; i += 2)
        {
            var amostra = BitConverter.ToInt16(wav, i);
            var ajustada = (int)Math.Round(amostra * fator);
            ajustada = Math.Clamp(ajustada, short.MinValue, short.MaxValue);
            wav[i] = (byte)(ajustada & 0xFF);
            wav[i + 1] = (byte)((ajustada >> 8) & 0xFF);
        }
    }

    private static bool TryLocalizarDados(
        byte[] wav,
        out int inicio,
        out int tamanho,
        out short formato,
        out short bits)
    {
        inicio = 0;
        tamanho = 0;
        formato = 0;
        bits = 0;
        if (wav.Length < 12 || wav[0] != (byte)'R' || wav[1] != (byte)'I')
            return false;

        var cursor = 12;
        while (cursor + 8 <= wav.Length)
        {
            var id = System.Text.Encoding.ASCII.GetString(wav, cursor, 4);
            var bloco = BitConverter.ToInt32(wav, cursor + 4);
            if (bloco < 0)
                return false;
            var dados = cursor + 8;
            if (id == "fmt " && bloco >= 16 && dados + 16 <= wav.Length)
            {
                formato = BitConverter.ToInt16(wav, dados);
                bits = BitConverter.ToInt16(wav, dados + 14);
            }
            else if (id == "data")
            {
                inicio = dados;
                tamanho = bloco;
                return true;
            }

            cursor = dados + bloco + (bloco % 2);
        }

        return false;
    }
}
