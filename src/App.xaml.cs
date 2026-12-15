global using System;
global using System.Linq;
global using System.Collections.Generic;
global using System.Threading;
global using System.Threading.Tasks;
using System.Windows;

namespace Oirva;

public partial class App : Application
{
    static readonly string Mode = Environment.GetCommandLineArgs().Contains("--prueba") ? "Test" : "";
    readonly EventWaitHandle wake = new(false, EventResetMode.AutoReset, "Local\\OirvaShow" + Mode);
    Mutex? instance;
    RegisteredWaitHandle? waiter;
    protected override void OnStartup(StartupEventArgs e)
    {
        Updater.WaitForPrevious(e.Args);
        instance = new Mutex(true, "Local\\OirvaMonitor" + Mode, out var first);
        if (!first)
        {
            wake.Set();
            Shutdown();
            return;
        }
        waiter = ThreadPool.RegisterWaitForSingleObject(wake, (_, _) => Dispatcher.BeginInvoke(() =>
        {
            if (MainWindow is MainWindow window)
            {
                window.Show();
                window.WindowState = WindowState.Normal;
                window.Activate();
            }
        }), null, Timeout.Infinite, false);
        System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        base.OnStartup(e);
    }
    protected override void OnExit(ExitEventArgs e)
    {
        waiter?.Unregister(null);
        wake.Dispose();
        instance?.Dispose();
        base.OnExit(e);
    }
}
