using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mapper_v1.Contracts.Services;
using Mapper_v1.Contracts.ViewModels;
using Mapper_v1.Core;
using Mapper_v1.Core.Contracts;
using Mapper_v1.Core.Models;
using Mapper_v1.Core.Models.Devices;
using Mapper_v1.Models;
using Mapper_v1.Views;
using System.Collections.ObjectModel;

namespace Mapper_v1.ViewModels;

public partial class MobilesViewModel : ObservableObject, INavigationAware
{
    [ObservableProperty]
    private ObservableCollection<Mobile> mobiles;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RemoveMobileCommand), nameof(AddDeviceCommand), nameof(RemoveDeviceCommand))]
    private Mobile selectedMobile;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RemoveMobileCommand),nameof(AddDeviceCommand),nameof(RemoveDeviceCommand))]
    [NotifyCanExecuteChangedFor(nameof(TestDeviceCommand))]
    private object selectedDevice;

    //[ObservableProperty]
    //[NotifyCanExecuteChangedFor(nameof(RemoveMobileCommand), nameof(AddDeviceCommand), nameof(RemoveDeviceCommand))]
    //private DeviceType selectedDeviceType;

    //private MobileSettings mobileSettings = new();
    private MobileSettings mobileSettings => _configService.MobileConfig;
    private readonly IConfigService _configService;
    public MobilesViewModel(IConfigService configService)
    {
        _configService = configService;
        //Load From Settings
        LoadFromSettings();
        if (Mobiles is null)
        {
            Mobiles = [];
        }
        if (Mobiles.Count == 0)
        {
            Mobiles.Add(new Mobile());
        }
        
        //for debug & design
        
        //Mobiles.Add(DummyMobile());
        //SelectedDevice = Mobiles.FirstOrDefault().Devices.FirstOrDefault();
    }
    
    private Mobile DummyMobile()
    {
        Mobile dummy = new();
        dummy.DeviceConfigs.Add(new NmeaDeviceConfig());
        dummy.Name = "the One";
        return dummy;
    }

    #region Methods
    private void ImportFromFile()
    {

    }
    private void ExportToFile()
    {

    }
    private void LoadFromSettings()
    {
        Mobiles = mobileSettings.Mobiles;
    }
    private void SaveToSettings()
    {
        //mobileSettings.SaveSettings(Mobiles);
        _configService.SaveMobileSettingsAsync();
    }
    #endregion

    #region Commands

    [RelayCommand]
    private void AddMobile()
    {
        Mobile mobile = new Mobile();
        Mobiles.Add(mobile);
        SelectedMobile = mobile;
    }

    [RelayCommand(CanExecute = nameof(CanRemoveMobile))]
    private void RemoveMobile()
    {
        int idx = Mobiles.IndexOf(SelectedMobile);
        Mobiles.Remove(SelectedMobile);
        if (Mobiles.Where(m => m.IsPrimery).Any() == false)
        {
            Mobiles.First().IsPrimery = true;
        }
        SelectedMobile = idx > 0 ? Mobiles[idx - 1] : Mobiles[0];
    }
    private bool CanRemoveMobile()
    {
        if (SelectedMobile is null) return false;
        if (Mobiles.Count <= 1) return false;
        return true;
    }

    [RelayCommand(CanExecute = nameof(CanAddDevice))]
    private void AddDevice(object type)
    {
        // INFO: add different devices implementation here, for now only NMEA device is supported
        switch (type)
        {
            //case DeviceType.None:
                //return;
            case DeviceType.NmeaDevice:
                SelectedDevice = new NmeaDeviceConfig();
                break;
            default:
                return;
        }
        //SelectedDevice = new NmeaDeviceConfig();    
        SelectedMobile.DeviceConfigs.Add((IDeviceConfig)SelectedDevice);
    }
    private bool CanAddDevice()
    {
        if (SelectedMobile is null) return false;
        return true;
    }

    [RelayCommand(CanExecute = nameof(CanRemoveDevice))]
    private void RemoveDevice()
    {
        int idx = SelectedMobile.DeviceConfigs.IndexOf((IDeviceConfig)SelectedDevice);
        SelectedMobile.DeviceConfigs.Remove((IDeviceConfig)SelectedDevice);
        if (SelectedMobile.DeviceConfigs.Count > 0)
        {
            SelectedDevice = idx > 0 ? SelectedMobile.DeviceConfigs[idx - 1] : SelectedMobile.DeviceConfigs[0];
        }
        else SelectedDevice = null;
        //SelectedMobile.DeviceConfigs = [.. SelectedMobile.DeviceConfigs];
        //Mobiles = [.. Mobiles];
    }
    private bool CanRemoveDevice()
    {
        if (SelectedDevice is null || SelectedMobile is null) return false;
        return true;
    }

    [RelayCommand]
    private async Task LoadFromFile()
    {
        var ofd = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "Mobile Files (*.mob)|*.mob|All Files (*.*)|*.*",
            Title = "Select Mobiles File",
            CheckFileExists = true,
        };
        var result = ofd.ShowDialog();
        if (result.Value == true)
        {
            //Mobiles = mobileSettings.LoadMobilesFromFile(ofd.FileName);
            await _configService.LoadMobilesFromFileAsync(ofd.FileName);
        }
    }

    [RelayCommand]
    private void SaveToFile()
    {
        var sfd = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "Mobile Files (*.mob)|*.mob|All Files (*.*)|*.*",
            Title = "Save Mobiles To File",
            AddExtension = true,
            DefaultExt = ".mob",
            OverwritePrompt = true,
        };
        var result = sfd.ShowDialog();
        if (result.Value == true)
        {
            mobileSettings.SaveSettings(sfd.FileName);
        }
    }
    [RelayCommand(CanExecute = nameof(CanTestDevice))]
    private void TestDevice()
    {
        // Create the dialog window and its ViewModel
        var dialogViewModel = new ShellDialogViewModel() { IsCloseButtonVisible = false };
        var dialogWindow = new ShellDialogWindow(dialogViewModel);
        
        // Create the DataDisplayDialogPage and its ViewModel
        var terminalViewModel = new TerminalViewModel((IDeviceConfig)SelectedDevice);
        var terminalDialogPage = new TerminalDialogPage(terminalViewModel);
        
        // Navigate the dialog's frame to the page
        dialogWindow.GetDialogFrame().Navigate(terminalDialogPage);
        // Show as dialog
        dialogWindow.ShowDialog();
    }
    private bool CanTestDevice()
    {
        if (SelectedDevice is null) return false;
        return true;
    }
    #endregion

    public void OnNavigatedTo(object parameter)
    {

    }

    public void OnNavigatedFrom()
    {
        SaveToSettings();
    }
}

