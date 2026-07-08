using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mapper_v1.Core.Models;
using Mapper_v1.Core.Models.Devices;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;

namespace Mapper_v1.ViewModels;

/// <summary>
/// ViewModel for NTRIP Settings Dialog
/// </summary>
public partial class NtripSettingsDialogViewModel : ObservableObject
{
    private readonly Action closeDialogAction;

    [ObservableProperty]
    private NmeaDeviceConfig currentDevice;

    [ObservableProperty]
    private NtripDeviceConfig ntripConfig;

    [ObservableProperty]
    private string testConnectionStatus = "Not tested";

    [ObservableProperty]
    private bool isTestingConnection = false;

    [ObservableProperty]
    private ObservableCollection<string> availableMountpoints= [];// = ["click 'Get Mountpoints' to populate"];

    private string selectedMountpoint;
    public string SelectedMountpoint
    {
        get => selectedMountpoint;
        set
        {
            if (SetProperty(ref selectedMountpoint, value))
            {
                // Update the CurrentDevice's NtripConfig.Mountpoint when the property changes
                if (NtripConfig != null)
                {
                    NtripConfig.Mountpoint = value;
                }
                OnPropertyChanged(nameof(SelectedMountpoint));
            }
        }
    }


    public NtripSettingsDialogViewModel(NmeaDeviceConfig device, Action closeDialogAction)
    {
        CurrentDevice = device;
        NtripConfig = new()
        {
            ServerAddress = device.NtripConfig?.ServerAddress ?? string.Empty,
            ServerPort = device.NtripConfig?.ServerPort ?? 2101,
            Mountpoint = device.NtripConfig?.Mountpoint ?? string.Empty,
            Username = device.NtripConfig?.Username ?? string.Empty,
            Password = device.NtripConfig?.Password ?? string.Empty,
            IsEnabled = device.NtripConfig?.IsEnabled ?? false,
            GgaUpdateIntervalMs = device.NtripConfig?.GgaUpdateIntervalMs ?? 5000,
            ConnectionTimeoutMs = device.NtripConfig?.ConnectionTimeoutMs ?? 10000
        };
        SelectedMountpoint = NtripConfig.Mountpoint;
        this.closeDialogAction = closeDialogAction;
    }

    [RelayCommand]
    private async Task Save()
    {
        // Validate configuration
        if (NtripConfig == null)
        {
            MessageBox.Show("NTRIP configuration not found.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        if (string.IsNullOrWhiteSpace(NtripConfig.ServerAddress))
        {
            MessageBox.Show("Server Address is required when NTRIP is enabled.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (string.IsNullOrWhiteSpace(NtripConfig.Mountpoint))
        {
            MessageBox.Show("Mountpoint is required when NTRIP is enabled.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (NtripConfig.ServerPort <= 0 || NtripConfig.ServerPort > 65535)
        {
            MessageBox.Show("Server Port must be between 1 and 65535.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (NtripConfig.GgaUpdateIntervalMs < 0)
        {
            MessageBox.Show("GGA Update Interval must be greater than or equal to 0.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (NtripConfig.ConnectionTimeoutMs < 1000)
        {
            MessageBox.Show("Connection Timeout must be at least 1000ms.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        // Update the device's NTRIP config
        CurrentDevice.NtripConfig.IsEnabled = NtripConfig.IsEnabled; 
        CurrentDevice.NtripConfig.ServerAddress = NtripConfig.ServerAddress;
        CurrentDevice.NtripConfig.ServerPort = NtripConfig.ServerPort;
        CurrentDevice.NtripConfig.ConnectionTimeoutMs = NtripConfig.ConnectionTimeoutMs;
        CurrentDevice.NtripConfig.GgaUpdateIntervalMs = NtripConfig.GgaUpdateIntervalMs;
        CurrentDevice.NtripConfig.Mountpoint = NtripConfig.Mountpoint;
        CurrentDevice.NtripConfig.Password = NtripConfig.Password;
        CurrentDevice.NtripConfig.Username = NtripConfig.Username;
        OnPropertyChanged(nameof(CurrentDevice));
        //MessageBox.Show("Settings saved successfully.", "Success", MessageBoxButton.OK, MessageBoxImage.Information);
        closeDialogAction?.Invoke();
    }

    [RelayCommand]
    private async Task TestConnection()
    {
        if (NtripConfig == null)
        {
            MessageBox.Show("Device configuration not found.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        //if (NtripConfig.IsEnabled == false)
        //{
        //    MessageBox.Show("NTRIP is not enabled. Enable NTRIP first.", "Info", MessageBoxButton.OK, MessageBoxImage.Information);
        //    return;
        //}

        if (string.IsNullOrWhiteSpace(NtripConfig.ServerAddress))
        {
            MessageBox.Show("Server Address is required.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (string.IsNullOrWhiteSpace(NtripConfig.Mountpoint))
        {
            MessageBox.Show("Mountpoint is required.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        IsTestingConnection = true;
        TestConnectionStatus = "Testing connection...";

        try
        {
            await Task.Run(async () =>
            {
                try
                {
                    // Create NTRIP client with timeout
                    var ntripClient = new NtripClient(
                        NtripConfig.ServerAddress,
                        NtripConfig.ServerPort,
                        NtripConfig.Mountpoint,
                        NtripConfig.Username,
                        NtripConfig.Password,
                        5000, // Use shorter timeout for testing
                        NtripConfig.GgaUpdateIntervalMs);

                    var connectionTask = ntripClient.ConnectAsync();
                    var completedTask = await Task.WhenAny(
                        connectionTask,
                        Task.Delay(NtripConfig.ConnectionTimeoutMs));

                    if (completedTask == connectionTask)
                    {
                        TestConnectionStatus = $"✓ Connected successfully! (Server: {NtripConfig.ServerAddress})";
                        Debug.WriteLine($"NTRIP test connection successful");
                    }
                    else
                    {
                        TestConnectionStatus = "✗ Connection timeout. Check server address and network.";
                    }

                    ntripClient.Disconnect();
                }
                catch (Exception ex)
                {
                    TestConnectionStatus = $"✗ Connection failed: {ex.Message}";
                    Debug.WriteLine($"NTRIP test connection error: {ex}");
                }
            });
        }
        finally
        {
            IsTestingConnection = false;
        }
    }

    [RelayCommand]
    private async Task GetMountpoints()
    {
        if (NtripConfig == null)
        {
            MessageBox.Show("NTRIP configuration not found.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        if (string.IsNullOrWhiteSpace(NtripConfig.ServerAddress))
        {
            MessageBox.Show("Server Address is required to get mountpoints.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (NtripConfig.ServerPort <= 0 || NtripConfig.ServerPort > 65535)
        {
            MessageBox.Show("Server Port must be between 1 and 65535.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        try
        {
            var mountpoints = await NtripClient.GetMountpointsAsync(NtripConfig.ServerAddress,NtripConfig.ServerPort);
            if (mountpoints != null && mountpoints.Any())
            {
                AvailableMountpoints.Clear();
                foreach (var mp in mountpoints)
                {
                    AvailableMountpoints.Add(mp);
                }
                SelectedMountpoint = AvailableMountpoints.FirstOrDefault();
                TestConnectionStatus = $"Mountpoints retrieved: {AvailableMountpoints.Count} found.";
            }
            else
            {
                MessageBox.Show("No mountpoints found on the server.", "Mountpoints", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to retrieve mountpoints: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            Debug.WriteLine($"Error retrieving mountpoints: {ex}");
        }
    }
}
