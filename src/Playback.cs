using NAudio.Wave;

namespace Oirva;

sealed class Playback : IDisposable
{
    readonly BufferedWaveProvider audio = new(new WaveFormat(22050, 16, 1)) { BufferDuration = TimeSpan.FromMilliseconds(400), DiscardOnBufferOverflow = true };
    readonly byte[] bytes = new byte[8192];
    readonly WaveOutEvent output = new() { DesiredLatency = 120 };
    public Playback()
    {
        try { output.Init(audio); output.Play(); }
        catch { output.Dispose(); throw; }
    }
    public void Write(float[] data, int count)
    {
        for (int i = 0; i < count; i++)
        {
            short value = (short)(Math.Clamp(data[i], -1f, 1f) * 32767);
            bytes[i * 2] = (byte)value;
            bytes[i * 2 + 1] = (byte)(value >> 8);
        }
        audio.AddSamples(bytes, 0, count * 2);
    }
    public void Dispose() => output.Dispose();
}
