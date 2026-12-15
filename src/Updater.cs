using System.IO;
using System.Net.Http;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;

namespace Oirva;

static class Updater
{
    const string PublicKey = "MIGbMBAGByqGSM49AgEGBSuBBAAjA4GGAAQBsgwL54145Bs3yHZOgHIk5yFGS/pZ8GY2sAKotiWPPPoPSCc1uftTwVAibVwZY3cc3OwylxOfonADo7IkB83MUSUA6tQt2cjjjk6+6J+BTVIIdcVCsv8Ah2MmyFMlrxmi6naUC9HgrdfywpDJUZyzwYOQvvotlzlIYJYWr/JDq7oSBxg=";
    static readonly HttpClient client = new() { Timeout = TimeSpan.FromMinutes(10) };
    static readonly string target = Environment.ProcessPath!;
    static readonly string stage = target + ".download";
    static readonly string previous = target + ".previous";
    static readonly Version current = typeof(Updater).Assembly.GetName().Version!;
    static Updater() => client.DefaultRequestHeaders.UserAgent.ParseAdd("Oirva/" + current);
    public static async Task<Version?> Check()
    {
        using var timeout = new CancellationTokenSource(15000);
        using var json = JsonDocument.Parse(await client.GetStringAsync("https://api.github.com/repos/BrandSilva/Oirva/releases/latest", timeout.Token));
        var version = Version.Parse(json.RootElement.GetProperty("tag_name").GetString()!.TrimStart('v'));
        return version > current ? version : null;
    }
    public static void Verify(string path, byte[] signature, Version version)
    {
        using var key = ECDsa.Create();
        key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(PublicKey), out _);
        using var input = File.OpenRead(path);
        if (!key.VerifyData(input, signature, HashAlgorithmName.SHA256)) throw new InvalidDataException();
        var file = FileVersionInfo.GetVersionInfo(path);
        if (new Version(file.FileMajorPart, file.FileMinorPart, file.FileBuildPart) != version) throw new InvalidDataException();
    }
    public static async Task Stage(Version version)
    {
        if (version <= current) throw new InvalidDataException();
        var url = $"https://github.com/BrandSilva/Oirva/releases/download/v{version}/Oirva.exe";
        byte[] signature = await client.GetByteArrayAsync(url + ".sig");
        using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is not (> 0 and < 350000000)) throw new InvalidDataException();
        using (var output = File.Create(stage))
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(10));
            await response.Content.CopyToAsync(output, timeout.Token);
        }
        await Task.Run(() => Verify(stage, signature, version));
    }
    public static void Restart()
    {
        File.Move(target, previous, true);
        try
        {
            File.Move(stage, target);
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = false, Arguments = "--updated " + Environment.ProcessId });
        }
        catch
        {
            File.Move(previous, target, true);
            throw;
        }
    }
    public static void WaitForPrevious(string[] args)
    {
        if (args.Length != 2 || args[0] != "--updated" || !int.TryParse(args[1], out int id)) return;
        try
        {
            using var old = Process.GetProcessById(id);
            if (!old.WaitForExit(30000)) return;
        }
        catch (ArgumentException) { }
        try { File.Delete(previous); } catch (IOException) { }
    }
}
