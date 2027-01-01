using System.IO;
using System.Windows;

namespace PrintCraft3D;

public partial class App : Application
{
    /// <summary>Files given on the command line, as "Open with" in Windows does, are opened with the tools they belong to.</summary>
    protected override void OnStartup(StartupEventArgs e)
    {
        DataFolders.Prepare();
        base.OnStartup(e);
        new MainWindow(new(this, Path.Combine(CraftPreferences.DataFolder, "theme.json")), e.Args).Show();
    }
}
