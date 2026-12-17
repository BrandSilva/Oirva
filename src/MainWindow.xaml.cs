using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.IO;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Oirva;

public partial class MainWindow : Window
{
    static readonly bool Offline = Environment.GetCommandLineArgs().Contains("--prueba");
    readonly Journal journal = null!;
    int page;
    bool ready;
    Profile p = new();
    Listener? live;
    CancellationTokenSource? capture, bot;
    readonly Delivery delivery = new();
    readonly MediaPlayer player = new() { Volume = 1 };
    bool playingAlarm;
    string? alarmEntry;
    long alarmId;
    readonly Forms.NotifyIcon tray = new();
    readonly Dictionary<string, long> sent = new();
    readonly DispatcherTimer timer = new();
    long began;
    bool selecting, exit;
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public MainWindow()
    {
        InitializeComponent();
        gainTimer.Tick += (_, _) => { gainTimer.Stop(); Save(); };
        updateTimer.Tick += async (_, _) => await CheckUpdate();
        if (!Offline) updateTimer.Start();
        if (Offline) Profile.Home = Path.Combine(Path.GetTempPath(), "OirvaTest", Guid.NewGuid().ToString("N"));
        bool firstOpen = !File.Exists(Profile.FileName);
        try { p = Profile.LoadConfigured(); journal = new Journal(p); }
        catch
        {
            MessageBox.Show("Windows no pudo abrir el perfil protegido. Revisa el usuario y la copia profile.dat.bak. Se conserva el archivo.");
            Application.Current.Shutdown();
            return;
        }
        tray.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
        tray.Text = "Oirva";
        tray.Visible = true;
        tray.DoubleClick += (_, _) => Restore();
        tray.ContextMenuStrip = new Forms.ContextMenuStrip();
        tray.ContextMenuStrip.Items.Add("Abrir Oirva", null, (_, _) => Restore());
        tray.ContextMenuStrip.Items.Add("Silenciar alarma", null, (_, _) => player.Stop());
        tray.ContextMenuStrip.Items.Add("Salir", null, (_, _) => { exit = true; Close(); });
        Closing += (_, e) => { if (!exit) { e.Cancel = true; Hide(); } };
        Closed += (_, _) => { if (gainTimer.IsEnabled) Save(); Stop(); bot?.Cancel(); tray.Dispose(); player.Close(); journal.Dispose(); };
        player.MediaFailed += (_, _) => PlaybackFailed();
        player.MediaEnded += (_, _) => playingAlarm = false;
        Populate();
        ImportPanel.Visibility = p.Files.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (firstOpen && !Offline && p.Files.Count > 0)
        {
            Startup.IsChecked = true;
            SetStartup(Startup, new RoutedEventArgs());
        }
        ShowPage(0);
        timer.Interval = TimeSpan.FromMilliseconds(150);
        timer.Tick += (_, _) => { if (IsVisible && WindowState != WindowState.Minimized) Tick(); };
        IsVisibleChanged += (_, _) => timer.IsEnabled = IsVisible && WindowState != WindowState.Minimized;
        StateChanged += (_, _) => timer.IsEnabled = IsVisible && WindowState != WindowState.Minimized;
        Tick();
        Loaded += async (_, _) =>
        {
            if (Offline)
            {
                await VerifyOffline();
                return;
            }
            if (p.Auto && !firstOpen) SetStartup(Startup, new RoutedEventArgs());
            _ = CheckUpdate();
            if (p.Files.Count > 0) Start();
        };
    }
    async Task VerifyOffline()
    {
        IsHitTestVisible = false;
        bool demo = p.Files.Count == 0;
        if (demo)
        {
            Welcome.Visibility = Visibility.Collapsed;
            ImportPanel.Visibility = Visibility.Collapsed;
            Files.ItemsSource = new[] { "Indicativo de radio.wav", "Señal de apertura.mp3" };
            AlertTitle.Text = "Sonido reconocido";
            Note.Text = "Vista de demostración · avisos externos desactivados";
            Local.IsChecked = true;
            for (int i = 0; i < 100; i++)
                Trace.Push(-58 + 46 * Math.Abs(Math.Sin(i * .12) * Math.Cos(i * .56)));
            Toggle.Content = "Detener escucha";
            Toggle.Tag = "\uE71A";
            for (int i = 0; i < 5; i++) journal.Add($"10:{20 + i * 7}:15   ·   Indicativo de radio   ·   98 %   ·   34 coincidencias   ·   Local");
            History();
        }
        var report = Path.Combine(Path.GetTempPath(), "OirvaCheck");
        Directory.CreateDirectory(report);
        try
        {
            for (int i = 0; i < 5; i++)
            {
                ShowPage(i);
                await Task.Delay(200);
                if (demo)
                {
                    timer.Stop();
                    Status.Text = "Escuchando";
                    DeviceLabel.Text = "Indicativo de radio.wav   ·   Señal de apertura.mp3";
                    Devices.SelectedIndex = 1;
                    Db.Text = "-18,4 dBFS";
                    Score.Text = "Tramos válidos   29/31";
                    Count.Text = "Coincidencias   34";
                    Uptime.Text = "00:42:15";
                    Summary.Text = "2 referencias   ·   Umbral 85 %   ·   Pausa 30 s   ·   Reconexiones 0";
                    Note.Text = "Vista de demostración · avisos externos desactivados";
                    UpdateLayout();
                }
                if (i == 2)
                {
                    Token.Clear();
                    Webhook.Clear();
                    Users.ItemsSource = null;
                }
                var image = new System.Windows.Media.Imaging.RenderTargetBitmap((int)ActualWidth, (int)ActualHeight, 96, 96, PixelFormats.Pbgra32);
                image.Render(this);
                var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
                using var output = File.Create(Path.Combine(report, $"page{i}.png"));
                encoder.Save(output);
            }
            ShowPage(0);
            if (demo) journal.Delete();
            string result = await Task.Run(() => SelfCheck.Run(p));
            File.WriteAllText(Path.Combine(report, "report.txt"), result + $" RAM del proceso {Environment.WorkingSet / 1048576} MiB.");
        }
        catch (Exception e)
        {
            File.WriteAllText(Path.Combine(report, "report.txt"), e.GetType().Name);
        }
        finally
        {
            journal.Dispose();
            foreach (var file in Directory.EnumerateFiles(Profile.Home)) File.Delete(file);
            Directory.Delete(Profile.Home);
            exit = true;
            Close();
        }
    }
    void Restore() { Show(); WindowState = WindowState.Normal; Activate(); }
    void ShowPage(int index)
    {
        for (int i = 0; i < Nav.Children.Count; i++)
        {
            var button = (Button)Nav.Children[i];
            button.HorizontalContentAlignment = HorizontalAlignment.Left;
            button.Background = i == index ? Brushes.White : Brushes.Transparent;
            button.Foreground = i == index ? Brushes.Black : Brushes.White;
            button.BorderBrush = Brushes.Transparent;
            Pages.Children[i].Visibility = i == index ? Visibility.Visible : Visibility.Collapsed;
            if (i == index) Heading.Text = (string)button.Content;
        }
        Scroll.ScrollToTop();
    }
    void Navigate(object sender, RoutedEventArgs e) => ShowPage(Nav.Children.IndexOf((Button)sender));
    void ToImport(object sender, RoutedEventArgs e) { ImportPanel.Visibility = Visibility.Visible; ShowPage(3); }
    void Save()
    {
        try { p.Save(); }
        catch { MessageBox.Show("Error al guardar el perfil. Comprueba el espacio y los permisos de la carpeta local."); }
    }
    void Populate()
    {
        ready = false;
        RefreshDevices();
        Gain.Value = p.GainDb;
        GainLabel.Text = $"Ganancia   {p.GainDb:+0;-0;0} dB";
        WaToken.Password = p.WaToken;
        WaPhone.Text = p.WaPhone;
        WaRecipient.Text = p.WaRecipient;
        WaTemplate.Text = p.WaTemplate;
        WaLanguage.Text = p.WaLanguage;
        SyncChannels();
        ready = true;
        Files.ItemsSource = p.Files;
        Files.Items.Refresh();
        Welcome.Visibility = p.Files.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        PlaySound.IsChecked = p.Sound;
        AlarmName.Text = p.Alarm == "" ? "Sonido de Windows" : p.Alarm;
        AlertTitle.Text = p.Title;
        Token.Password = p.Token;
        Webhook.Password = p.Webhook;
        Telegram.IsChecked = p.Telegram;
        Discord.IsChecked = p.Discord;
        Startup.IsChecked = p.Auto;
        Matches.Value = p.Minimum;
        Sensitivity.Value = p.Threshold;
        Cooldown.Text = p.Pause.ToString();
        Quality.SelectedIndex = p.Interval == 100 ? 0 : p.Interval == 200 ? 1 : 2;
        UpdateUsers();
        History();
    }
    void History()
    {
        int total = journal.Count();
        page = Math.Clamp(page, 0, Math.Max(0, (total - 1) / Journal.Size));
        AllEvents.ItemsSource = journal.Read(page);
        PageInfo.Text = $"{total} detecciones   ·   Página {page + 1} de {Math.Max(1, (total + 49) / 50)}";
        Prev.IsEnabled = page > 0;
        Next.IsEnabled = (page + 1) * Journal.Size < total;
        Events.ItemsSource = journal.Read(0, 5);
        Events.Items.Refresh();
        Empty.Visibility = total == 0 ? Visibility.Visible : Visibility.Collapsed;
    }
    void Tick()
    {
        Listen.IsEnabled = live != null && !Listener.IsSystem(p.Device);
        Listen.Content = Listener.IsSystem(p.Device) ? "Salida del sistema" : live?.Monitor == true ? "Dejar de escuchar" : "Escuchar entrada";
        if (live?.PlaybackError == true) { live.PlaybackError = false; Note.Text = "Comprueba los altavoces para escuchar la entrada."; }
        var hit = live?.Current;
        Status.Text = live?.Status ?? "Escucha detenida";
        DeviceLabel.Text = p.Files.Count == 0 ? "Sin sonidos configurados" : string.Join("   ·   ", p.Files.Take(3));
        double db = 20 * Math.Log10(Math.Max(.0001, live?.Level ?? 0));
        Db.Text = (live?.Clipped == true ? "Saturación   " : "") + $"{db:F1} dBFS";
        Score.Text = $"Tramos válidos   {hit?.Frames ?? 0}/{hit?.Duration ?? 31}";
        Count.Text = $"Coincidencias   {hit?.Matches ?? 0}";
        Uptime.Text = live == null ? "00:00:00" : TimeSpan.FromMilliseconds(Environment.TickCount64 - began).ToString(@"d\.hh\:mm\:ss");
        Summary.Text = $"{p.Files.Count} {(p.Files.Count == 1 ? "referencia" : "referencias")}   ·   Umbral {p.Threshold} %   ·   Pausa {p.Pause} s   ·   Reconexiones {live?.Recoveries ?? 0}";
        DeliveryInfo.Text = $"Telegram · {delivery.Bot}     Envíos · {delivery.State}     Fallos · {delivery.Failures}";
        SensitivityLabel.Text = $"Similitud mínima · {Sensitivity.Value:F0} %";
        MatchesLabel.Text = $"Coincidencias alineadas · {Matches.Value:F0}";
        if (live != null && Pages.Children[0].Visibility == Visibility.Visible) Trace.Push(db);
    }
    void Refresh(object sender, RoutedEventArgs e) => RefreshDevices();
    void RefreshDevices()
    {
        selecting = true;
        try
        {
            var choices = Listener.Devices();
            if (choices.All(x => x.Id != p.Device)) choices.Add(new(p.Device, p.DeviceName));
            Devices.ItemsSource = choices;
            Devices.SelectedItem = choices.First(x => x.Id == p.Device);
            Note.Text = choices.Any(x => x.Id != "" && !Listener.IsSystem(x.Id)) || Listener.IsSystem(p.Device) ? "" : "Sin micrófono activo. Puedes elegir Audio del sistema.";
        }
        catch { Note.Text = "Windows no pudo enumerar las entradas."; }
        finally { selecting = false; }
    }
    void PickDevice(object sender, SelectionChangedEventArgs e)
    {
        if (selecting || Devices.SelectedItem is not Input item) return;
        p.Device = item.Id;
        p.DeviceName = item.Name;
        Save();
        if (live != null) { Stop(); Start(); }
    }
    void ToggleRun(object sender, RoutedEventArgs e)
    {
        if (live == null) Start();
        else Stop();
    }
    void Stop()
    {
        capture?.Cancel();
        live = null;
        Toggle.Content = "Iniciar escucha";
        Toggle.Tag = "\uE768";
        player.Stop();
        Trace.Clear();
    }
    void SettingsTo(Listener l)
    {
        l.Gain = (float)Math.Pow(10, p.GainDb / 20.0);
        l.Minimum = p.Minimum;
        l.Sensitivity = p.Threshold;
        l.Interval = p.Interval;
    }
    async void Start()
    {
        if (live != null) return;
        if (p.Files.Count == 0) { Restore(); ShowPage(1); Note.Text = "Añade una referencia antes de iniciar."; return; }
        var current = live = new Listener();
        SettingsTo(current);
        capture = new();
        var token = capture.Token;
        var files = p.Files.ToArray();
        var id = p.Device;
        var name = p.DeviceName;
        Toggle.Content = "Detener escucha";
        Toggle.Tag = "\uE71A";
        began = Environment.TickCount64;
        if (!Offline && bot == null) StartBot();
        try
        {
            await Task.Run(async () =>
            {
                var detector = new Detector();
                foreach (string file in files) { token.ThrowIfCancellationRequested(); detector.Add(Profile.Media(file)); }
                await current.Run(id, name, detector, hit => Dispatcher.Invoke(() => { if (current == live) Alert(hit); }), token);
            }, token);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (live != current) return;
            Stop();
            Note.Text = "No se pudo cargar la referencia. " + ex.GetType().Name;
        }
    }
    void Alert(Hit hit)
    {
        long now = Environment.TickCount64;
        if (sent.TryGetValue(hit.Name, out long last) && now - last < p.Pause * 1000L) return;
        sent[hit.Name] = now;
        string text = $"{DateTime.Now:dd/MM/yyyy HH:mm:ss}   ·   {hit.Name}   ·   {hit.Score:F0} %   ·   {hit.Matches} coincidencias";
        text += $"   ·   {hit.Frames}/{hit.Duration} tramos";
        if (p.LocalOnly) text += "   ·   Local";
        if (!p.Sound && !p.LocalOnly) text += "   ·   Alarma local desactivada";
        long entryId = 0;
        try { entryId = journal.Add(text); History(); }
        catch { Note.Text = "No se pudo guardar la detección. Revisa el disco."; }
        if (p.Sound || p.LocalOnly) Alarm(entryId, text);
        if (!Offline) delivery.Alert(p, p.Title + "\n" + text);
        tray.ShowBalloonTip(4000, p.Title, text, Forms.ToolTipIcon.Info);
    }
    string? SelectFile(string filter = "Audio|*.mp3;*.wav")
    {
        var dialog = new OpenFileDialog { Filter = filter, InitialDirectory = AppContext.BaseDirectory };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }
    async void AddAudio(object sender, RoutedEventArgs e)
    {
        if (p.Files.Count >= 12) { Note.Text = "Límite de 12 referencias."; return; }
        if (SelectFile() is not string path) return;
        string file = Path.GetFileName(path);
        if (p.Files.Any(f => string.Equals(Path.GetFileNameWithoutExtension(f), Path.GetFileNameWithoutExtension(file), StringComparison.OrdinalIgnoreCase)))
        { Note.Text = "Ya existe una referencia con ese nombre."; return; }
        ((Button)sender).IsEnabled = false;
        try
        {
            await Task.Run(() => new Detector().Add(path));
            Directory.CreateDirectory(Profile.Home);
            if (File.Exists(Profile.Media(file))) file = Guid.NewGuid().ToString("N")[..5] + "-" + file;
            File.Copy(path, Profile.Media(file));
            p.Files.Add(file);
            Changed();
        }
        catch { Note.Text = "Elige un sonido distintivo de 1 a 120 segundos en MP3 o WAV."; }
        finally { ((Button)sender).IsEnabled = true; }
    }
    void Changed()
    {
        Save();
        Files.Items.Refresh();
        Welcome.Visibility = p.Files.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (live != null) { Stop(); if (p.Files.Count > 0) Start(); }
        Note.Text = "Biblioteca actualizada.";
    }
    void RemoveAudio(object sender, RoutedEventArgs e)
    {
        if (Files.SelectedItem is string name) { p.Files.Remove(name); Changed(); }
    }
    void Play(string name, bool alarm = false)
    {
        player.Close();
        playingAlarm = alarm;
        try
        {
            var file = Profile.Media(name);
            if (!File.Exists(file)) throw new FileNotFoundException();
            player.Open(new Uri(file));
            player.Play();
        }
        catch { PlaybackFailed(); }
    }
    void Alarm(long id = 0, string? text = null)
    {
        alarmId = id;
        alarmEntry = text;
        if (p.Alarm == "") System.Media.SystemSounds.Exclamation.Play();
        else Play(p.Alarm, true);
    }
    void PlaybackFailed()
    {
        if (!playingAlarm) { Note.Text = "No se pudo reproducir el audio seleccionado."; return; }
        playingAlarm = false;
        Note.Text = "Falló la alarma elegida. Se solicitó el sonido de Windows.";
        System.Media.SystemSounds.Exclamation.Play();
        if (alarmId == 0 || alarmEntry == null) return;
        try { journal.Revise(alarmId, alarmEntry + "   ·   Falló el audio local"); History(); }
        catch { Note.Text += " Error al registrar el fallo."; }
    }
    void Preview(object sender, RoutedEventArgs e) { if (Files.SelectedItem is string name) Play(name); }
    void OpenLibrary(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(Profile.Home);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Profile.Home) { UseShellExecute = true });
    }
    void PreviewAlarm(object sender, RoutedEventArgs e) => Alarm();
    void Mute(object sender, RoutedEventArgs e) => player.Stop();
    void SaveSound(object sender, RoutedEventArgs e) { p.Sound = PlaySound.IsChecked == true; Save(); }
    void ChooseAlarm(object sender, RoutedEventArgs e)
    {
        if (SelectFile() is not string path) return;
        try
        {
            Directory.CreateDirectory(Profile.Home);
            string file = "alarma-" + Guid.NewGuid().ToString("N")[..6] + "-" + Path.GetFileName(path);
            File.Copy(path, Profile.Media(file));
            p.Alarm = AlarmName.Text = file;
            Save();
        }
        catch { Note.Text = "Error al copiar la alarma."; }
    }
    async void TestClip(object sender, RoutedEventArgs e)
    {
        if (p.Files.Count == 0) { Result.Text = "Añade una referencia primero."; return; }
        if (SelectFile() is not string file) return;
        var list = p.Files.ToArray();
        ((Button)sender).IsEnabled = false;
        Result.Text = "Analizando sin enviar avisos…";
        try
        {
            var best = await Task.Run(() =>
            {
                var d = new Detector();
                foreach (var name in list) d.Add(Profile.Media(name));
                var data = Detector.Decode(file);
                var frame = new float[66150];
                Hit best = new("", 0, 0);
                for (int i = 0; i <= Math.Max(0, data.Length - frame.Length); i += 2205)
                {
                    Array.Copy(data, i, frame, 0, Math.Min(frame.Length, data.Length - i));
                    Hit? confirmed = null;
                    var h = d.Match(frame, candidate => { if (candidate.Confirmed(p.Minimum, p.Threshold)) confirmed = candidate; });
                    if (confirmed != null) return confirmed;
                    if (h.Matches > best.Matches) best = h;
                }
                return best;
            });
            Result.Text = best.Matches == 0 ? "Sin coincidencias." :
                $"{(best.Confirmed(p.Minimum, p.Threshold) ? "Detectado" : "Sin confirmar")} · {best.Name} · {best.Frames}/{best.Duration} tramos · {best.Matches} coincidencias";
        }
        catch { Result.Text = "Comprueba el archivo y su duración (1 a 120 segundos)."; }
        finally { ((Button)sender).IsEnabled = true; }
    }
    void Apply(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(Cooldown.Text, out int seconds) || seconds < 1 || seconds > 3600) { Note.Text = "Pausa válida de 1 a 3600 segundos."; return; }
        p.Pause = seconds;
        p.Threshold = (int)Sensitivity.Value;
        p.Minimum = (int)Matches.Value;
        p.Interval = new[] { 100, 200, 500 }[Quality.SelectedIndex];
        if (live != null) SettingsTo(live);
        Save();
        Note.Text = "Ajustes aplicados.";
    }
    void SetStartup(object sender, RoutedEventArgs e)
    {
        try
        {
            using var run = Registry.CurrentUser.CreateSubKey(RunKey);
            if (Startup.IsChecked == true) run.SetValue("Oirva", $"\"{Environment.ProcessPath}\" --startup");
            else run.DeleteValue("Oirva", false);
            p.Auto = Startup.IsChecked == true;
            Save();
        }
        catch { Startup.IsChecked = p.Auto; Note.Text = "Windows rechazó el cambio de inicio."; }
    }
    void Import(object sender, RoutedEventArgs e)
    {
        if (live != null) { Note.Text = "Detén la escucha antes de importar."; return; }
        if (SelectFile("Perfil cifrado|*.oirva") is not string file) return;
        if (File.Exists(Profile.FileName) && MessageBox.Show("¿Reemplazar el perfil actual por el importado?", "Oirva", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        try
        {
            var imported = Profile.Import(file, KeyBox.Password);
            imported.Auto = p.Auto;
            imported.Save();
            bot?.Cancel();
            bot = null;
            p = imported;
            Populate();
            ShowPage(0);
            Note.Text = "Perfil importado. Selecciona la entrada de esta PC e inicia la escucha.";
        }
        catch { Note.Text = "Revisa la clave, el archivo y los permisos de escritura."; }
        finally { KeyBox.Clear(); }
    }
    void StartBot()
    {
        if (Offline) return;
        bot?.Cancel();
        bot = null;
        delivery.Bot = "Desactivado";
        if (!p.Telegram || p.Token == "") return;
        bot = new();
        _ = delivery.Poll(p, Command, UpdateUsers, bot.Token);
    }
    void SaveChannels(object sender, RoutedEventArgs e)
    {
        if (Telegram.IsChecked == true && !System.Text.RegularExpressions.Regex.IsMatch(Token.Password, @"^\d+:[\w-]{20,}$"))
        { Note.Text = "Revisa el token de Telegram."; return; }
        if (Discord.IsChecked == true && !Webhook.Password.StartsWith("https://discord.com/api/webhooks/"))
        { Note.Text = "Revisa la dirección del webhook de Discord."; return; }
        if (WhatsApp.IsChecked == true && !ValidWa(WaToken.Password, WaPhone.Text, WaRecipient.Text, WaTemplate.Text, WaLanguage.Text))
        { Note.Text = "Completa los datos de WhatsApp y la plantilla."; return; }
        p.WaToken = WaToken.Password;
        p.WaPhone = WaPhone.Text.Trim();
        p.WaRecipient = WaRecipient.Text.Trim();
        p.WaTemplate = WaTemplate.Text.Trim();
        p.WaLanguage = WaLanguage.Text.Trim();
        p.WhatsApp = WhatsApp.IsChecked == true;
        if (Token.Password != p.Token) p.Offset = 0;
        p.Token = Token.Password;
        p.Webhook = Webhook.Password;
        p.Title = AlertTitle.Text;
        p.Telegram = Telegram.IsChecked == true;
        p.Discord = Discord.IsChecked == true;
        SyncChannels(); Save();
        if (bot != null || live != null) StartBot();
        Note.Text = "Canales guardados. El bot se conecta al iniciar la escucha.";
    }
    void UpdateUsers()
    {
        var audience = p.Admins.Union(p.Verified).Union(p.Extra).ToArray();
        Audience.Text = $"{audience.Length} destinatarios · {p.Pending.Count} pendientes · {audience.Intersect(p.Banned).Count()} con comandos bloqueados que reciben alertas";
        var selected = (Users.SelectedItem as UserRow)?.Id;
        var rows = p.Pending.Union(audience).Union(p.Banned).Union(p.Subscribers).Select(id =>
        {
            string role = p.Admins.Contains(id) ? "Administrador" : p.Verified.Contains(id) ? "Verificado" :
                p.Extra.Contains(id) ? "Adicional" : p.Pending.Contains(id) ? "Pendiente" : "Sin alertas";
            if (p.Banned.Contains(id)) role += " · Bloqueado";
            return new UserRow(id, $"{p.Contact(id)}  ·  {role}");
        }).ToList();
        Users.ItemsSource = rows;
        if (selected != null && UserId.Text == selected.ToString()) Users.SelectedItem = rows.Find(row => row.Id == selected);
    }
    void PickUser(object sender, SelectionChangedEventArgs e)
    {
        if (Users.SelectedItem is UserRow row) UserId.Text = row.Id.ToString();
    }
    void Remove(long id)
    {
        p.Verified.Remove(id);
        p.Subscribers.Remove(id);
        p.Pending.Remove(id);
        p.Extra.Remove(id);
    }
    void EditUser(object sender, RoutedEventArgs e)
    {
        if (!long.TryParse(UserId.Text, out long id) || id <= 0) return;
        var op = (string)((Button)sender).Content;
        if ((op == "Administrador" || p.Admins.Contains(id)) && MessageBox.Show($"{op} · ¿Confirmas el cambio para {id}?", "Permisos", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        Remove(id);
        p.Admins.Remove(id);
        p.Banned.Remove(id);
        if (op == "Administrador") p.Admins.Add(id);
        if (op == "Aprobar") p.Verified.Add(id);
        if (op == "Bloquear") p.Banned.Add(id);
        Save();
        UpdateUsers();
    }
    void Command(long id, string text)
    {
        if (p.Banned.Contains(id) || !text.StartsWith('/')) return;
        var args = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string cmd = args[0].ToLowerInvariant();
        void Reply(string message) => delivery.Reply(p.Token, id, message);
        if (cmd == "/start")
        {
            if (p.Admins.Contains(id) || p.Verified.Contains(id) || p.Extra.Contains(id)) Reply("Alertas activas.");
            else
            {
                if (p.Pending.Add(id)) foreach (long admin in p.Admins) delivery.Reply(p.Token, admin, $"Solicitud de {p.Contact(id)} · /verify {id}");
                Reply("Solicitud pendiente de aprobación.");
            }
        }
        else if (cmd == "/unsubscribe") { Remove(id); Reply(p.Admins.Contains(id) ? "Los administradores reciben alertas. Usa /leave para salir." : "Suscripción cancelada."); }
        else if (!p.Admins.Contains(id)) return;
        else if (cmd == "/leave") { p.Admins.Remove(id); Reply("Permisos retirados."); }
        else if (cmd == "/status") Reply((live?.Status ?? "Detenido") + " · " + p.DeviceName);
        else if (cmd == "/stop") { Stop(); Reply("Escucha detenida."); }
        else if (cmd == "/iniciar") { Start(); Reply(live == null ? "Falta una referencia." : "Iniciando escucha."); }
        else if (cmd == "/history") Reply(journal.Count() == 0 ? "Sin detecciones." : string.Join("\n", journal.Read(0, 10)));
        else if (cmd == "/clear") { journal.Delete(); History(); Reply("Historial borrado."); }
        else if (cmd == "/users") Reply(p.UserList());
        else if (cmd == "/blacklist") Reply(p.Group("Bloqueados", p.Banned));
        else if (cmd == "/interfaz") { RefreshDevices(); Reply(string.Join("\n", Devices.Items.Cast<Input>().Select((x, i) => $"{i} · {x.Name}"))); }
        else if (args.Length == 2 && long.TryParse(args[1], out long target) && cmd == "/setaudio" && target >= 0 && target < Devices.Items.Count) { Devices.SelectedIndex = (int)target; Reply(p.DeviceName); }
        else if (args.Length == 2 && long.TryParse(args[1], out target) && target > 0 && !p.Admins.Contains(target))
        {
            if (cmd == "/kick") { Remove(target); p.Banned.Add(target); }
            else if (cmd == "/removeban") p.Banned.Remove(target);
            else if (cmd == "/verify" && p.Pending.Remove(target) && !p.Banned.Contains(target)) { p.Verified.Add(target); delivery.Reply(p.Token, target, "Solicitud aprobada."); }
            else { Reply("Revisa la solicitud y el ID."); return; }
            Reply("Acceso actualizado.");
        }
        else Reply("/status /iniciar /stop /history /clear /users /verify ID /kick ID /blacklist /removeban ID /interfaz /setaudio N /leave");
        UpdateUsers();
    }
}



