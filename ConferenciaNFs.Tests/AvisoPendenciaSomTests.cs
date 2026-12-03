using ConferenciaNFs.Infrastructure;
using Xunit;

namespace ConferenciaNFs.Tests;

public class AvisoPendenciaSomTests
{
    [Theory]
    [InlineData(0, 100)]
    [InlineData(-5, 100)]
    [InlineData(10, 20)]
    [InlineData(20, 20)]
    [InlineData(55, 55)]
    [InlineData(140, 100)]
    public void NormalizarPercentual_NaoPermiteSilencio(int informado, int esperado)
    {
        Assert.Equal(esperado, AvisoPendenciaSom.NormalizarPercentual(informado));
    }

    [Fact]
    public void AplicarVolume_ReduzAmostraSemZerar()
    {
        var wav = CriarWav(8000);
        AvisoPendenciaSom.AplicarVolume(wav, 0.5);

        var amostra = BitConverter.ToInt16(wav, 44);
        Assert.Equal(4000, amostra);
    }

    [Fact]
    public void AplicarVolume_MinimoFicaEmVintePorCento()
    {
        var wav = CriarWav(10000);
        AvisoPendenciaSom.AplicarVolume(wav, 0);

        var amostra = BitConverter.ToInt16(wav, 44);
        Assert.Equal(2000, amostra);
    }

    private static byte[] CriarWav(short amostra)
    {
        var wav = new byte[46];
        wav[0] = (byte)'R';
        wav[1] = (byte)'I';
        wav[2] = (byte)'F';
        wav[3] = (byte)'F';
        wav[8] = (byte)'W';
        wav[9] = (byte)'A';
        wav[10] = (byte)'V';
        wav[11] = (byte)'E';
        wav[12] = (byte)'f';
        wav[13] = (byte)'m';
        wav[14] = (byte)'t';
        wav[15] = (byte)' ';
        BitConverter.TryWriteBytes(wav.AsSpan(16, 4), 16);
        BitConverter.TryWriteBytes(wav.AsSpan(20, 2), (short)1);
        BitConverter.TryWriteBytes(wav.AsSpan(22, 2), (short)1);
        BitConverter.TryWriteBytes(wav.AsSpan(34, 2), (short)16);
        wav[36] = (byte)'d';
        wav[37] = (byte)'a';
        wav[38] = (byte)'t';
        wav[39] = (byte)'a';
        BitConverter.TryWriteBytes(wav.AsSpan(40, 4), 2);
        BitConverter.TryWriteBytes(wav.AsSpan(44, 2), amostra);
        return wav;
    }
}
