using NAudio.Dsp;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using NAudio.CoreAudioApi;
using System.IO;

namespace Oirva;

record Hit(string Name, double Score, int Matches, int Frames = 0, int Required = 1, int Span = 0, int Duration = 1)
{
    public bool Confirmed(int minimum, int threshold) => Matches >= minimum && Score >= threshold && Frames >= Required && Span >= Math.Ceiling(Duration * .85);
}

sealed class Detector
{
    const int Size = 4096, Hop = 2048, Rate = 22050;
    static readonly float[] Hann = Enumerable.Range(0, Size).Select(i => (float)(.5 - .5 * Math.Cos(2 * Math.PI * i / (Size - 1)))).ToArray();
    readonly Dictionary<string, Dictionary<uint, List<int>>> library = new();
    readonly Dictionary<string, float[][]> templates = new();
    const int Bands = 512;
    readonly float[] observed = new float[Bands];
    readonly Complex[] fft = new Complex[Size];
    readonly List<float[]> spectrum = new();
    readonly List<(int Time, int Bin)> peaks = new();
    readonly List<(uint Hash, int Time)> query = new(512);
    readonly Dictionary<int, int> votes = new();

    public static string Verify(Profile profile)
    {
        var detector = new Detector();
        var reference = Profile.Media(profile.Files.First());
        detector.Add(reference);
        var signal = Decode(reference);
        var rng = new Random(2507);
        var frame = new float[66150];
        int[] results = new int[3];
        double[] noise = { 0, .03, .1 };
        var timer = System.Diagnostics.Stopwatch.StartNew();
        for (int mode = 0; mode < 3; mode++)
            for (int test = 0; test < 30; test++)
            {
                int start = rng.Next(signal.Length - 110250);
                var clip = new float[110250];
                for (int j = 0; j < clip.Length; j++)
                    clip[j] = signal[start + j] + (float)(noise[mode] * (2 * rng.NextDouble() - 1));
                for (int pos = 0; pos <= 44100; pos += 2205)
                {
                    Array.Copy(clip, pos, frame, 0, frame.Length);
                    var hit = detector.Match(frame);
                    if (hit.Confirmed(profile.Minimum, profile.Threshold))
                    {
                        results[mode]++;
                        break;
                    }
                }
            }
        int negative = 0, errors = 0;
        foreach (var file in Directory.GetFiles(Profile.Home, "*.mp3").Where(file => file != reference))
        {
            var other = Decode(file);
            for (int i = 0; i + frame.Length <= other.Length; i += 2205)
            {
                Array.Copy(other, i, frame, 0, frame.Length);
                var hit = detector.Match(frame);
                if (hit.Confirmed(profile.Minimum, profile.Threshold)) errors++;
                negative++;
            }
        }
        int rejected = 0, partialAlerts = 0;
        for (int test = 0; test < 100; test++)
        {
            Array.Clear(frame);
            int length = Rate + (test % 5) * 2205;
            Array.Copy(signal, rng.Next(signal.Length - length), frame, rng.Next(frame.Length - length), length);
            var hit = detector.Match(frame);
            if (hit.Confirmed(profile.Minimum, profile.Threshold)) partialAlerts++;
            else if (hit.Matches >= profile.Minimum && hit.Score >= profile.Threshold) rejected++;
        }
        if (partialAlerts > 0) throw new InvalidDataException("Recorte breve aceptado");
        int shuffledAlerts = 0;
        for (int test = 0; test < 100; test++)
        {
            int start = rng.Next(signal.Length - frame.Length);
            for (int segment = 0; segment < 6; segment++)
                Array.Copy(signal, start + (5 - segment) * 11025, frame, segment * 11025, 11025);
            if (detector.Match(frame).Confirmed(profile.Minimum, profile.Threshold)) shuffledAlerts++;
        }
        if (shuffledAlerts > 0) throw new InvalidDataException("Secuencia alterada aceptada");
        var input = new BufferedWaveProvider(WaveFormat.CreateIeeeFloatWaveFormat(48000, 2)) { ReadFully = false };
        var resampler = new WdlResamplingSampleProvider(input.ToSampleProvider().ToMono(), 22050);
        var block = new float[4800];
        var bytes = new byte[block.Length * sizeof(float)];
        var decoded = new float[4096];
        var samples = new List<float>(signal.Length);
        int liveHits = 0;
        for (int i = 0; i + 2400 < signal.Length * 48000L / 22050; i += 2400)
        {
            for (int k = 0; k < 2400; k++)
            {
                double t = (i + k) * 22050.0 / 48000;
                int j = (int)t;
                float v = signal[j] + (float)(t - j) * (signal[j + 1] - signal[j]);
                block[2 * k] = block[2 * k + 1] = v * .7f + (float)(rng.NextDouble() - .5) * .05f;
            }
            Buffer.BlockCopy(block, 0, bytes, 0, bytes.Length);
            input.AddSamples(bytes, 0, bytes.Length);
            int n = resampler.Read(decoded, 0, (int)(input.BufferedDuration.TotalSeconds * 22050) - 32);
            samples.AddRange(decoded.AsSpan(0, n));
        }
        for (int i = 0; i + frame.Length <= samples.Count; i += 2205)
        {
            samples.CopyTo(i, frame, 0, frame.Length);
            var hit = detector.Match(frame);
            if (hit.Confirmed(profile.Minimum, profile.Threshold)) liveHits++;
        }
        if (liveHits == 0 || errors > 0 || results.Any(count => count == 0)) throw new InvalidDataException();
        var ms = timer.ElapsedMilliseconds;
        timer.Restart();
        for (int i = 0; i < 1000; i++)
        {
            Array.Copy(signal, (i * 479) % (signal.Length - frame.Length), frame, 0, frame.Length);
            detector.Match(frame);
        }
        return $"Desordenados {shuffledAlerts}/100. Recortes: {partialAlerts} alertas, {rejected} rechazadas. Flujo 48 kHz estéreo {liveHits} ventanas positivas. Positivos {string.Join("/", results)} de 30 por nivel. Negativos {errors} de {negative}. Pruebas {ms} ms. Mil análisis {timer.ElapsedMilliseconds} ms. Destinatarios {profile.Admins.Union(profile.Verified).Union(profile.Extra).Count()}. Token presente {profile.Token.Length > 20}. Memoria administrada {GC.GetTotalMemory(true)}.";
    }

    public static float[] Decode(string path)
    {
        using var stream = new AudioFileReader(path);
        if (stream.TotalTime.TotalSeconds > 121 || stream.WaveFormat.Channels > 2)
            throw new InvalidDataException("Usa audio mono o estéreo de hasta 120 segundos.");
        ISampleProvider source = stream;
        if (stream.WaveFormat.Channels == 2) source = source.ToMono();
        if (source.WaveFormat.SampleRate != Rate) source = new WdlResamplingSampleProvider(source, Rate);
        int limit = Rate * 120 + 1;
        var data = new float[Math.Clamp((int)Math.Ceiling(stream.TotalTime.TotalSeconds + 1) * Rate, Rate, limit)];
        int n = 0, count;
        while (n < limit)
        {
            if (n == data.Length) Array.Resize(ref data, Math.Min(limit, n + Rate * 5));
            count = source.Read(data, n, Math.Min(8192, data.Length - n));
            if (count == 0) break;
            n += count;
        }
        if (n < Rate || n == limit) throw new InvalidDataException("Duración admitida de 1 a 120 segundos.");
        Array.Resize(ref data, n);
        return data;
    }

    IEnumerable<(uint Hash, int Time)> Print(float[] samples)
    {
        int frames = 1 + (samples.Length - Size) / Hop;
        peaks.Clear();
        for (int t = 0; t < frames; t++)
        {
            if (t == spectrum.Count) spectrum.Add(new float[Size / 2 + 1]);
            for (int i = 0; i < Size; i++) fft[i] = new Complex { X = samples[t * Hop + i] * Hann[i] };
            FastFourierTransform.FFT(true, 12, fft);
            for (int i = 0; i <= Size / 2; i++)
                spectrum[t][i] = (fft[i].X * fft[i].X + fft[i].Y * fft[i].Y) * Size * Size;
        }
        for (int t = 0; t < frames; t++)
            for (int f = 0; f <= Size / 2; f++)
            {
                float value = spectrum[t][f];
                if (value <= 100) continue;
                bool high = true;
                for (int j = Math.Max(0, t - 10); j <= Math.Min(frames - 1, t + 10) && high; j++)
                {
                    int radius = 10 - Math.Abs(j - t);
                    for (int k = Math.Max(0, f - radius); k <= Math.Min(Size / 2, f + radius); k++)
                        if (spectrum[j][k] > value) { high = false; break; }
                }
                if (high) peaks.Add((t, f));
            }
        for (int i = 0; i < peaks.Count; i++)
            for (int j = i + 1; j < Math.Min(i + 5, peaks.Count); j++)
            {
                int delta = peaks[j].Time - peaks[i].Time;
                if (delta <= 200) yield return ((uint)(peaks[i].Bin << 20 | peaks[j].Bin << 8 | delta), peaks[i].Time);
            }
    }

    public void Add(string path)
    {
        var map = new Dictionary<uint, List<int>>();
        var reference = Decode(path);
        float peak = reference.Max(v => Math.Abs(v));
        if (peak > 0) for (int i = 0; i < reference.Length; i++) reference[i] /= peak;
        foreach (var (key, t) in Print(reference))
        {
            if (!map.TryGetValue(key, out var offsets)) map[key] = offsets = new();
            offsets.Add(t);
        }
        if (map.Count < 12) throw new InvalidDataException("Esta señal tiene muy pocos rasgos distintivos.");
        string name = Path.GetFileNameWithoutExtension(path);
        library[name] = map;
        var template = new float[1 + (reference.Length - Size) / Hop][];
        for (int i = 0; i < template.Length; i++)
        {
            template[i] = new float[Bands];
            NormalizeBands(spectrum[i], template[i]);
        }
        templates[name] = template;
        spectrum.Clear();
    }

    static bool NormalizeBands(float[] power, float[] dest)
    {
        double total = 0;
        for (int i = 0; i < Bands; i++)
        {
            int bin = 12 + i * 3;
            float value = power[bin] + power[bin + 1] + power[bin + 2];
            dest[i] = MathF.Sqrt(value);
            total += value;
        }
        if (total < 100 || !double.IsFinite(total)) { Array.Clear(dest); return false; }
        float scale = (float)(1 / Math.Sqrt(total));
        for (int i = 0; i < Bands; i++) dest[i] *= scale;
        return true;
    }

    (int Count, int Span) VerifySequence(float[][] template, int shift, int frames)
    {
        int count = 0, first = -1, last = -1;
        for (int t = Math.Max(0, shift); t < Math.Min(frames, shift + template.Length); t++)
        {
            if (!NormalizeBands(spectrum[t], observed)) continue;
            var expected = template[t - shift];
            float similarity = 0;
            for (int i = 0; i < Bands; i++) similarity += expected[i] * observed[i];
            if (similarity < .86f) continue;
            if (first < 0) first = t;
            last = t;
            count++;
        }
        return (count, last - first + 1);
    }

    public Hit Match(float[] data, Action<Hit>? onCandidate = null)
    {
        Hit best = new("", 0, 0);
        query.Clear();
        query.AddRange(Print(data));
        var hashes = query;
        if (hashes.Count <= 20) return best;
        foreach (var (name, map) in library)
        {
            votes.Clear();
            int aligned = 0, shift = 0;
            foreach (var (key, t) in hashes)
                if (map.TryGetValue(key, out var offsets))
                    foreach (int offset in offsets)
                    {
                        int n = votes.GetValueOrDefault(t - offset) + 1;
                        votes[t - offset] = n;
                        if (n > aligned) { aligned = n; shift = t - offset; }
                    }
            double score = aligned * 100 / Math.Max(1, Math.Min(hashes.Count, map.Count) * .08);
            if (aligned >= 12) score *= 1.4;
            if (aligned >= 18) score *= 1.6;
            var template = templates[name];
            int frames = 1 + (data.Length - Size) / Hop;
            int required = (int)Math.Ceiling(.70 * Math.Min(frames, template.Length));
            var (verified, span) = aligned >= 8 ? VerifySequence(template, shift, frames) : (0, 0);
            var candidate = new Hit(name, Math.Min(score, 100), aligned, verified, required, span, Math.Min(frames, template.Length));
            if (aligned > best.Matches) best = candidate;
            if (aligned > 0) onCandidate?.Invoke(candidate);
        }
        return best;
    }
}

record Input(string Id, string Name)
{
    public override string ToString() => Name;
}

sealed class Listener
{
    static readonly Hit Silent = new("", 0, 0);
    public volatile string Status = "Preparando entrada";
    public volatile float Level;
    public volatile Hit Current = new("", 0, 0);
    public volatile int Sensitivity = 85, Minimum = 12, Interval = 100;
    public int Recoveries;
    public volatile float Gain = 1;
    public volatile bool Monitor, Clipped, PlaybackError;
    public const string Output = "system:";
    public static bool IsSystem(string id) => id.StartsWith(Output, StringComparison.Ordinal);
    public static float ApplyGain(float value, float gain) => Math.Clamp(value * gain, -1f, 1f);
    public static List<Input> Devices()
    {
        using var en = new MMDeviceEnumerator();
        var list = new List<Input> { new("", "Micrófono / entrada predeterminada"), new(Output, "Audio del sistema · salida predeterminada") };
        foreach (var item in en.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
            using (item) list.Add(new(item.ID, item.FriendlyName));
        foreach (var item in en.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
            using (item) list.Add(new(Output + item.ID, "Sistema · " + item.FriendlyName));
        return list;
    }

    public async Task Run(string id, string name, Detector detector, Action<Hit> notify, CancellationToken token)
    {
        bool failed = false;
        while (!token.IsCancellationRequested)
        {
            Playback? playback = null;
            try
            {
                using var en = new MMDeviceEnumerator();
                bool system = IsSystem(id);
                bool follow = id == "" || id == Output;
                var flow = system ? DataFlow.Render : DataFlow.Capture;
                string selected = id;
                if (!follow)
                {
                    var devices = Devices();
                    selected = devices.FirstOrDefault(x => x.Id == id)?.Id ??
                        devices.Single(x => x.Name == name && IsSystem(x.Id) == system).Id;
                }
                using var device = follow ? en.GetDefaultAudioEndpoint(flow, Role.Multimedia) :
                    en.GetDevice(system ? selected[Output.Length..] : selected);
                using WasapiCapture capture = system ? new WasapiLoopbackCapture(device) : new WasapiCapture(device);
                var format = capture.WaveFormat;
                var buffer = new BufferedWaveProvider(format) { ReadFully = false, BufferDuration = TimeSpan.FromSeconds(2) };
                ISampleProvider mono = buffer.ToSampleProvider();
                if (format.Channels > 1)
                {
                    var mux = new MultiplexingSampleProvider([mono], 2);
                    mono = mux.ToMono();
                }
                var source = new WdlResamplingSampleProvider(mono, 22050);
                int stopped = 0;
                long last = Environment.TickCount64;
                capture.DataAvailable += (_, e) =>
                {
                    try
                    {
                        if (e.BytesRecorded == 0) return;
                        buffer.AddSamples(e.Buffer, 0, e.BytesRecorded);
                        Interlocked.Exchange(ref last, Environment.TickCount64);
                    }
                    catch { Interlocked.Exchange(ref stopped, 1); }
                };
                capture.RecordingStopped += (_, _) => Interlocked.Exchange(ref stopped, 1);
                capture.StartRecording();
                float[] chunk = new float[4096], ring = new float[66150], frame = new float[66150];
                int pos = 0, filled = 0, since = 0;
                long check = 0;
                while (!token.IsCancellationRequested && Volatile.Read(ref stopped) == 0)
                {
                    await Task.Delay(25, token);
                    long now = Environment.TickCount64;
                    if (now - Interlocked.Read(ref last) > (system ? 350 : 4000))
                    {
                        if (!system) break;
                        if (filled > 0) { buffer.ClearBuffer(); filled = pos = since = 0; source = new WdlResamplingSampleProvider(mono, 22050); }
                        Level = 0;
                        Clipped = false;
                        Current = Silent;
                        Status = "Escuchando · sin reproducción";
                    }
                    if (!Monitor && playback != null) { playback.Dispose(); playback = null; }
                    if (now - check > 2000)
                    {
                        if (device.State != DeviceState.Active) break;
                        if (follow)
                        {
                            using var current = en.GetDefaultAudioEndpoint(flow, Role.Multimedia);
                            if (current.ID != device.ID) break;
                        }
                        check = now;
                    }
                    if (buffer.BufferedBytes < format.AverageBytesPerSecond / 20) continue;
                    int n = source.Read(chunk, 0, Math.Min(chunk.Length, (int)(buffer.BufferedDuration.TotalSeconds * 22050) - 32));
                    if (n <= 0) continue;
                    if (failed) { Recoveries++; failed = false; }
                    double sum = 0;
                    bool clipped = false;
                    float gain = Gain;
                    for (int i = 0; i < n; i++)
                    {
                        if (Math.Abs(chunk[i] * gain) >= 1) clipped = true;
                        chunk[i] = ApplyGain(chunk[i], gain);
                        sum += chunk[i] * chunk[i];
                        ring[pos] = chunk[i];
                        pos = (pos + 1) % ring.Length;
                    }
                    Clipped = clipped;
                    if (Monitor && !system)
                    {
                        try { playback ??= new Playback(); playback.Write(chunk, n); }
                        catch { PlaybackError = true; Monitor = false; }
                    }
                    Level = (float)Math.Sqrt(sum / n);
                    Status = Level < .002 ? "Escuchando · silencio" : "Escuchando";
                    filled = Math.Min(ring.Length, filled + n);
                    since += n;
                    if (filled < ring.Length || since < Interval * 22.05) continue;
                    since %= (int)Math.Round(Interval * 22.05);
                    if (Level < .002) { Current = Silent; continue; }
                    Array.Copy(ring, pos, frame, 0, ring.Length - pos);
                    Array.Copy(ring, 0, frame, ring.Length - pos, pos);
                    Current = detector.Match(frame, candidate =>
                    {
                        if (candidate.Confirmed(Minimum, Sensitivity)) notify(candidate);
                    });
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { break; }
            catch (Exception e) { Status = e is UnauthorizedAccessException ? "Reconectando · revisa el permiso de micrófono" : "Reconectando · esperando la entrada"; }
            finally { playback?.Dispose(); }
            if (token.IsCancellationRequested) break;
            failed = true;
            Level = 0;
            Current = new("", 0, 0);
            if (!Status.StartsWith("Reconectando")) Status = "Reconectando · esperando la entrada";
            await Task.Delay(2500, token);
        }
    }
}




