using System.Windows;
using System.Text.RegularExpressions;
using System.Windows.Threading;

namespace Oirva;

public partial class MainWindow
{
    void PrevPage(object sender, RoutedEventArgs e) { page--; History(); }
    void NextPage(object sender, RoutedEventArgs e) { page++; History(); }
    void DeleteOne(object sender, RoutedEventArgs e)
    {
        if (AllEvents.SelectedItem is not Entry entry) { Note.Text = "Selecciona una detección."; return; }
        if (MessageBox.Show("¿Borrar esta detección?\n" + entry.Text, "Historial", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        journal.Delete(entry.Id);
        History();
    }
    void ClearAll(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show($"¿Eliminar las {journal.Count()} detecciones?", "Historial", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        journal.Delete();
        History();
    }
    void MonitorAudio(object sender, RoutedEventArgs e)
    {
        if (live == null || Listener.IsSystem(p.Device)) return;
        live.Monitor = !live.Monitor;
        Note.Text = live.Monitor ? "Monitoreo activo. Usa auriculares para evitar acoples." : "Monitoreo desactivado.";
    }
    readonly DispatcherTimer gainTimer = new() { Interval = TimeSpan.FromMilliseconds(450) };
    void SetGain(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!ready) return;
        p.GainDb = (int)Gain.Value;
        GainLabel.Text = $"Ganancia   {p.GainDb:+0;-0;0} dB";
        if (live != null) SettingsTo(live);
        gainTimer.Stop();
        gainTimer.Start();
    }
    void ResetGain(object sender, RoutedEventArgs e) => Gain.Value = 0;
    static bool ValidWa(string token, string phone, string to, string template, string language) =>
        token.Length > 15 && Regex.IsMatch(phone, @"^[0-9]{5,24}$") && Regex.IsMatch(to, @"^[0-9]{7,15}$") &&
        Regex.IsMatch(template, @"^[a-z0-9_]+$") && Regex.IsMatch(language, @"^[a-z]{2,3}(_[A-Z]{2})?$");
    void SyncChannels()
    {
        Local.IsChecked = p.LocalOnly;
        QuickT.IsChecked = Telegram.IsChecked = p.Telegram;
        QuickD.IsChecked = Discord.IsChecked = p.Discord;
        QuickW.IsChecked = WhatsApp.IsChecked = p.WhatsApp;
        QuickT.IsEnabled = QuickD.IsEnabled = QuickW.IsEnabled = !p.LocalOnly;
    }
    void Quick(object sender, RoutedEventArgs e)
    {
        if ((sender == QuickT && QuickT.IsChecked == true && p.Token.Length < 20) ||
           (sender == QuickD && QuickD.IsChecked == true && !p.Webhook.StartsWith("https://discord.com/api/webhooks/")) ||
           (sender == QuickW && QuickW.IsChecked == true && !ValidWa(p.WaToken, p.WaPhone, p.WaRecipient, p.WaTemplate, p.WaLanguage)))
        {
            SyncChannels();
            ShowPage(2);
            Note.Text = "Configura y guarda el canal antes de activarlo.";
            return;
        }
        p.LocalOnly = Local.IsChecked == true;
        p.Telegram = QuickT.IsChecked == true;
        p.Discord = QuickD.IsChecked == true;
        p.WhatsApp = QuickW.IsChecked == true;
        SyncChannels();
        Save();
        if (sender == QuickT && (live != null || bot != null)) StartBot();
        Note.Text = p.LocalOnly ? "Prueba local · alarma e historial activos, avisos externos pausados." : "Preferencias de envío guardadas.";
    }
    Version? available;
    readonly DispatcherTimer updateTimer = new() { Interval = TimeSpan.FromHours(6) };
    async Task CheckUpdate()
    {
        if (!UpdateButton.IsEnabled || Offline) return;
        UpdateButton.IsEnabled = false;
        try
        {
            available = await Updater.Check();
            UpdateButton.Content = available == null ? "Buscar versión" : "Actualizar";
            UpdateInfo.Text = available == null ? "Al día" : $"Disponible {available}";
        }
        catch { UpdateInfo.Text = "No se pudo consultar GitHub."; }
        finally { UpdateButton.IsEnabled = true; }
    }
    async void UpdateApp(object sender, RoutedEventArgs e)
    {
        if (available == null) { await CheckUpdate(); return; }
        UpdateButton.IsEnabled = false;
        UpdateInfo.Text = "Descargando…";
        try
        {
            await Updater.Stage(available);
            p.Save();
            Updater.Restart();
            exit = true;
            Close();
        }
        catch
        {
            UpdateInfo.Text = "Revisa la conexión, la firma y los permisos.";
            UpdateButton.IsEnabled = true;
        }
    }
}
