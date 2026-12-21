
using System;
using System.Windows;

namespace BlockSync
{
    public partial class CompletionWindow : Window
    {
        private readonly Action launchAction;

        public CompletionWindow(Action launchAction)
        {
            InitializeComponent();
            this.launchAction = launchAction;
        }

        private void LaunchMinecraft_Click(
            object sender,
            RoutedEventArgs e)
        {
            launchAction();
            Hide();
        }
    }
}
