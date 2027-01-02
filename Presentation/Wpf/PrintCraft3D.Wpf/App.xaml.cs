using System.IO;
using System.Windows;
using PrintCraft3D.Updates;

namespace PrintCraft3D;

public partial class App : Application
{
    /// <summary>Files given on the command line, as "Open with" in Windows does, are opened with the tools they belong to.</summary>
    protected override void OnStartup(StartupEventArgs e)
    {
        DataFolders.Prepare();
        base.OnStartup(e);
        // The app that an update has replaced may still be closing.
        _ = Task.Delay(TimeSpan.FromSeconds(5)).ContinueWith(_ => UpdateInstaller.CleanUp(AppContext.BaseDirectory), TaskScheduler.Default);
        new MainWindow(new(this, Path.Combine(CraftPreferences.DataFolder, "theme.json")), e.Args).Show();
    }
}
