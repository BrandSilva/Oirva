using System.IO;
using NAudio.Wave;

namespace Oirva;

static class SelfCheck
{
    public static string Run(Profile p)
    {
        var contacts = new Profile();
        contacts.Verified.Add(123);
        contacts.Contacts["123"] = System.Text.Json.JsonSerializer.SerializeToElement("ID: <code>123</code> @demo (Ana López)");
        if (!contacts.UserList().Contains("Ana López  @demo  ·  ID 123")) throw new InvalidDataException("Contacto anterior");
        contacts.Remember(123, System.Text.Json.JsonSerializer.SerializeToElement(new { first_name = "Ana", last_name = "Ruiz" }));
        if (contacts.UserList().Contains("@demo") || !contacts.UserList().Contains("Ana Ruiz  ·  ID 123") || !contacts.Contact(456).Contains("ID 456"))
            throw new InvalidDataException("Actualización de contacto");
        int known = p.Admins.Union(p.Verified).Union(p.Extra).Count(id => !p.Contact(id).StartsWith("Sin nombre"));
        var detector = new Detector();
        if (p.Files.Count == 0)
        {
            var random = new Random(12);
            string file = Profile.Media("Demo.wav");
            using (var writer = new WaveFileWriter(file, new WaveFormat(22050, 16, 1)))
            {
                for (int j = 0; j < 300; j++)
                {
                    int f = random.Next(220, 3500);
                    for (int i = 0; i < 2205; i++)
                        writer.WriteSample((float)(.22 * Math.Sin(i * Math.PI / 2205) * (Math.Sin(2 * Math.PI * i * f / 22050) + Math.Sin(2 * Math.PI * i * f * 1.5 / 22050) + Math.Cos(2 * Math.PI * i * f * 2 / 22050))));
                }
            }
            p.Files.Add("Demo.wav");
        }
        detector.Add(Profile.Media(p.Files.First()));
        var path = Profile.Home;
        Profile.Home = Path.Combine(path, "test");
        try
        {
            var profile = new Profile { History = ["primer registro", "segundo registro"] };
            using (var store = new Journal(profile))
            {
                if (store.Read(0)[0].Text != "primer registro") throw new InvalidDataException();
                for (int i = 0; i < 300; i++) store.Add(i.ToString());
            }
            using (var store = new Journal(Profile.Read()))
            {
                if (store.Count() != 302 || store.Read(6).Count != 2) throw new InvalidDataException();
                long latest = store.Read(0)[0].Id;
                store.Revise(latest, "Error de audio");
                if (store.Read(0)[0].Text != "Error de audio") throw new InvalidDataException();
                store.Delete(latest);
                store.Revise(latest, "Fallo tardío");
                if (store.Count() != 301) throw new InvalidDataException();
                store.Delete();
            }
            using (var store = new Journal(Profile.Read()))
                if (store.Count() != 0) throw new InvalidDataException();
            if (Listener.ApplyGain(.75f, 2) != 1 || Listener.ApplyGain(.5f, .5f) != .25f) throw new InvalidDataException();
            using var timeout = new CancellationTokenSource(1700);
            var listener = new Listener();
            try { listener.Run(Listener.Output, "", detector, _ => { }, timeout.Token).GetAwaiter().GetResult(); }
            catch (OperationCanceledException) { }
            return $"Contactos OK ({known} nombres). Historial OK. Ganancia OK. WASAPI: " + listener.Status + ". " + RunAudio(p, path);
        }
        finally
        {
            Profile.Home = path;
            string test = Path.Combine(path, "test");
            foreach (var file in Directory.GetFiles(test)) File.Delete(file);
            Directory.Delete(test);
        }
    }
    static string RunAudio(Profile p, string path)
    {
        Profile.Home = path;
        return Detector.Verify(p);
    }
}
