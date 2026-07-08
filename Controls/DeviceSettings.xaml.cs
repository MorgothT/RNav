using CommunityToolkit.Mvvm.Input;
using Mapper_v1.Core.Models.Devices;
using Mapper_v1.Models;
using Mapper_v1.ViewModels;
using Mapper_v1.Views;
using System.Windows;
using System.Windows.Controls;

namespace Mapper_v1.Controls
{
    /// <summary>
    /// Interaction logic for DeviceSettings.xaml
    /// </summary>
    public partial class DeviceSettings : UserControl
    {
        public DeviceSettings()
        {
            InitializeComponent();
        }

        private void NtripSettingsButton_Click(object sender, RoutedEventArgs e)
        {
            // Get device config from datacontext
            var deviceConfig = this.DataContext as NmeaDeviceConfig;

            if (deviceConfig == null)
            {
                MessageBox.Show("Device configuration not found.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            
            // Create and show NTRIP settings dialog
            // Create the dialog window and its ViewModel
            var dialogViewModel = new ShellDialogViewModel();
            dialogViewModel.IsCloseButtonVisible = false; // Hide the close button if you want to force the user to use the Save/Cancel buttons

            var dialogWindow = new ShellDialogWindow(dialogViewModel);

            // Create the DataDisplayDialogPage and its ViewModel
            var ntripViewModel = new NtripSettingsDialogViewModel(deviceConfig, () => dialogWindow.Close());
            var ntripSettingsPage = new NtripSettingsDialogPage(ntripViewModel);
            // Center the dialog window on the application's main window
            if (Application.Current.MainWindow != null)
            {
                dialogWindow.Owner = Application.Current.MainWindow;
                dialogWindow.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }
            else
            {
                dialogWindow.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }
            // Navigate the dialog's frame to the page
            dialogWindow.GetDialogFrame().Navigate(ntripSettingsPage);
            
            dialogWindow.Title = "NTRIP Settings - " + (deviceConfig.DeviceName ?? "Device");
            dialogWindow.Width = 550;
            dialogWindow.Height = 520;
            // Show as dialog
            dialogWindow.ShowDialog();
            // After the dialog is closed, update the deviceConfig with the new NTRIP settings
            
            if (NtripToggle != null)
            {
                // 3. Force the IsOn property binding to pull the fresh data from memory
                var binding = NtripToggle.GetBindingExpression(MahApps.Metro.Controls.ToggleSwitch.IsOnProperty);
                binding?.UpdateTarget();
            }


        }
    }
}
