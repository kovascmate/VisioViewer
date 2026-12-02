using System.Windows;

namespace VisioViewer.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += (_, args) =>
        {
            MessageBox.Show(args.Exception.Message, "Váratlan hiba", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };

        // "VisioViewer.exe rajz.vsd" opens the file directly (e.g. via "Open with...").
        var window = new MainWindow(e.Args.FirstOrDefault());
        window.Show();
    }
}
