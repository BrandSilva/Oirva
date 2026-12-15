using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Channels;

namespace Oirva;

sealed partial class Profile
{
    public string Device { get; set; } = "";
    public string DeviceName { get; set; } = "Predeterminada de Windows";
    public string Token { get; set; } = "";
    public string Webhook { get; set; } = "";
    public string Title { get; set; } = "Sonido detectado";
    public bool Telegram { get; set; }
    public bool Discord { get; set; }
    public int GainDb { get; set; }
    public bool LocalOnly { get; set; }
    public bool WhatsApp { get; set; }
    public string WaToken { get; set; } = "";
    public string WaPhone { get; set; } = "";
    public string WaRecipient { get; set; } = "";
    public string WaTemplate { get; set; } = "";
    public string WaLanguage { get; set; } = "es";
    public bool Sound { get; set; } = true;
    public bool Auto { get; set; }
    public int Threshold { get; set; } = 85;
    public int Minimum { get; set; } = 12;
    public int Pause { get; set; } = 30;
    public int Interval { get; set; } = 100;
    public long Offset { get; set; }
    public HashSet<long> Admins { get; set; } = [];
    public HashSet<long> Verified { get; set; } = [];
    public HashSet<long> Pending { get; set; } = [];
    public HashSet<long> Extra { get; set; } = [];
    public HashSet<long> Banned { get; set; } = [];
    public HashSet<long> Subscribers { get; set; } = [];
    public Dictionary<string, JsonElement> Contacts { get; set; } = [];
    public List<string> Files { get; set; } = [];
    public string Alarm { get; set; } = "";
    public List<string> History { get; set; } = [];
    public static string Home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Oirva");
    public static string FileName => Path.Combine(Home, "profile.dat");
    public static string Media(string name) => Path.Combine(Home, Path.GetFileName(name));
    public static Profile Read() => File.Exists(FileName) ? JsonSerializer.Deserialize<Profile>(
        ProtectedData.Unprotect(File.ReadAllBytes(FileName), null, DataProtectionScope.CurrentUser))! : new();
    public void Save()
    {
        Directory.CreateDirectory(Home);
        var encrypted = ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(this), null, DataProtectionScope.CurrentUser);
        File.WriteAllBytes(FileName + ".tmp", encrypted);
        if (File.Exists(FileName)) File.Replace(FileName + ".tmp", FileName, FileName + ".bak");
        else File.Move(FileName + ".tmp", FileName);
    }
    public static Profile Import(string path, string password)
    {
        return Unpack(File.ReadAllBytes(path), Convert.FromHexString(password.Trim()));
    }
    public static Profile LoadConfigured()
    {
        if (File.Exists(FileName)) return Read();
        using var stream = typeof(Profile).Assembly.GetManifestResourceStream("Oirva.Setup");
        if (stream == null) return new Profile();
        var key = new byte[32];
        stream.ReadExactly(key);
        var data = new byte[stream.Length - 32];
        stream.ReadExactly(data);
        var profile = Unpack(data, key);
        CryptographicOperations.ZeroMemory(key);
        profile.Save();
        return profile;
    }
    static Profile Unpack(byte[] data, byte[] key)
    {
        using var aes = new AesGcm(key, 16);
        var plain = new byte[data.Length - 28];
        aes.Decrypt(data.AsSpan(0, 12), data.AsSpan(12, plain.Length), data.AsSpan(data.Length - 16), plain);
        using var doc = JsonDocument.Parse(plain);
        var p = doc.RootElement.GetProperty("Profile").Deserialize<Profile>()!;
        Directory.CreateDirectory(Home);
        foreach (var item in doc.RootElement.GetProperty("Media").EnumerateObject())
            File.WriteAllBytes(Media(item.Name), item.Value.GetBytesFromBase64());
        return p;
    }
}

sealed class Delivery
{
    static readonly HttpClient client = new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(32) };
    record Outgoing(string Url, object Body, string? Bearer);
    readonly Channel<Outgoing> queue = Channel.CreateBounded<Outgoing>(512);
    public volatile string State = "En espera";
    public volatile string Bot = "Desactivado";
    public int Failures;
    public Delivery()
    {
        for (int i = 0; i < 4; i++) _ = Task.Run(Send);
    }
    async Task Send()
    {
        await foreach (var item in queue.Reader.ReadAllAsync())
        {
            for (int attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    using var request = new HttpRequestMessage(HttpMethod.Post, item.Url) { Content = JsonContent.Create(item.Body) };
                    if (item.Bearer != null) request.Headers.Authorization = new("Bearer", item.Bearer);
                    using var result = await client.SendAsync(request);
                    if (result.IsSuccessStatusCode) { State = "Enviado · " + DateTime.Now.ToString("HH:mm:ss"); break; }
                    if ((int)result.StatusCode == 429)
                    {
                        await Task.Delay(result.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(5));
                        if (attempt < 2) continue;
                    }
                    if ((int)result.StatusCode >= 500 && attempt < 2) { await Task.Delay(2000); continue; }
                    State = "Error HTTP " + (int)result.StatusCode;
                }
                catch { State = "Error de red"; }
                Interlocked.Increment(ref Failures);
                break;
            }
        }
    }
    void Add(string url, object body, string? bearer = null)
    {
        if (!queue.Writer.TryWrite(new(url, body, bearer))) Interlocked.Increment(ref Failures);
    }
    public void Reply(string token, long id, string text)
    {
        foreach (var part in text.Chunk(3900))
            Add($"https://api.telegram.org/bot{token}/sendMessage", new { chat_id = id, text = new string(part) });
    }
    public void Alert(Profile p, string message)
    {
        if (p.LocalOnly) return;
        if (p.WhatsApp)
        {
            var parameter = new { type = "text", text = string.Join(" ", message.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) };
            var component = new { type = "body", parameters = new[] { parameter } };
            var template = new { name = p.WaTemplate, language = new { code = p.WaLanguage }, components = new[] { component } };
            Add($"https://graph.facebook.com/v25.0/{p.WaPhone}/messages", new { messaging_product = "whatsapp", to = p.WaRecipient, type = "template", template }, p.WaToken);
        }
        if (p.Telegram)
            foreach (long id in p.Admins.Union(p.Verified).Union(p.Extra)) Reply(p.Token, id, message);
        if (p.Discord && p.Webhook.StartsWith("https://discord.com/api/webhooks/")) Add(p.Webhook, new { content = message, allowed_mentions = new { parse = Array.Empty<string>() } });
    }
    public async Task Poll(Profile p, Action<long, string> command, Action refresh, CancellationToken cancel)
    {
        while (!cancel.IsCancellationRequested)
        {
            try
            {
                if (Bot != "Activo") Bot = "Conectando";
                using var response = await client.GetAsync($"https://api.telegram.org/bot{p.Token}/getUpdates?timeout=20&offset={p.Offset}", cancel);
                cancel.ThrowIfCancellationRequested();
                if (!response.IsSuccessStatusCode)
                {
                    Bot = "HTTP " + (int)response.StatusCode;
                    await Task.Delay(15000, cancel);
                    continue;
                }
                using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancel));
                cancel.ThrowIfCancellationRequested();
                Bot = "Activo";
                foreach (var update in doc.RootElement.GetProperty("result").EnumerateArray())
                {
                    if (update.TryGetProperty("message", out var m) && m.TryGetProperty("from", out var from)
                        && m.GetProperty("chat").GetProperty("type").GetString() == "private"
                        && from.GetProperty("id").GetInt64() == m.GetProperty("chat").GetProperty("id").GetInt64())
                    {
                        long id = from.GetProperty("id").GetInt64();
                        string text = m.TryGetProperty("text", out var body) ? body.GetString()?.Trim() ?? "" : "";
                        bool recent = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - m.GetProperty("date").GetInt64() < 300;
                        if (p.Admins.Contains(id) || p.Pending.Contains(id) || p.Verified.Contains(id) ||
                            p.Extra.Contains(id) || p.Subscribers.Contains(id) || (recent && text.Split(' ')[0].Equals("/start", StringComparison.OrdinalIgnoreCase)))
                        {
                            var previous = p.Contact(id);
                            p.Remember(id, from);
                            if (previous != p.Contact(id)) refresh();
                        }
                        if (recent && text.StartsWith('/')) command(id, text);
                    }
                    p.Offset = update.GetProperty("update_id").GetInt64() + 1;
                    p.Save();
                }
                await Task.Delay(300, cancel);
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested) { return; }
            catch { Bot = "Reintentando"; await Task.Delay(7000, cancel); }
        }
    }
}



