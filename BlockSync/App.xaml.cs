
using System.Windows;

namespace BlockSync
{
    public partial class App : System.Windows.Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            ShutdownMode = ShutdownMode.OnExplicitShutdown;

            MainWindow = new MainWindow();

            // Keep the main window hidden.
            // Its constructor starts the TCP bridge and detection timer.
            MainWindow.Hide();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            base.OnExit(e);
        }
    }
}
