
using System;
using System.ComponentModel;
using System.Windows;
using Forms = System.Windows.Forms;
using System.IO;

namespace BlockSync.Services
{
    public sealed class TrayIconService : IDisposable
    {
        private readonly Window window;
        private readonly Forms.NotifyIcon trayIcon;
        private bool allowClose;
        private bool disposed;

        public TrayIconService(Window window)
        {
            this.window = window;

            var menu = new Forms.ContextMenuStrip();

            var openItem = new Forms.ToolStripMenuItem("Open BlockSync");
            openItem.Click += (_, _) => ShowWindow();

            var exitItem = new Forms.ToolStripMenuItem("Exit");
            exitItem.Click += (_, _) => Exit();

            menu.Items.Add(openItem);
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add(exitItem);

            trayIcon = new Forms.NotifyIcon
            {
                Icon = new System.Drawing.Icon(
    Path.Combine(
        AppDomain.CurrentDomain.BaseDirectory,
        "Assets",
        "BlockSync.ico")),
                Text = "BlockSync",
                ContextMenuStrip = menu,
                Visible = true
            };

            trayIcon.DoubleClick += (_, _) => ShowWindow();

            window.Closing += Window_Closing;
        }

        private void ShowWindow()
        {
            window.Show();
            window.WindowState = WindowState.Normal;
            window.Activate();
        }

        private void Window_Closing(object? sender, CancelEventArgs e)
        {
            if (!allowClose)
            {
                e.Cancel = true;
                window.Hide();
            }
        }

        private void Exit()
        {
            allowClose = true;
            window.Close();
        }

        public void Dispose()
        {
            if (disposed)
                return;

            disposed = true;
            trayIcon.Visible = false;
            trayIcon.Dispose();
        }
    }
}
