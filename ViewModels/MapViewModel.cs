using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mapper_v1.Contracts.Services;
using Mapper_v1.Contracts.ViewModels;
using Mapper_v1.Core;
using Mapper_v1.Core.Contracts.Services;
using Mapper_v1.Core.Models;
using Mapper_v1.Core.Models.DataStruct;
using Mapper_v1.Core.Projections;
using Mapper_v1.Helpers;
using Mapper_v1.Models;
using Mapper_v1.Views;
using Mapsui;
using Mapsui.Projections;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;

namespace Mapper_v1.ViewModels;

public partial class MapViewModel : ObservableObject, INavigationAware
{
    public WktProjections Projection = new WktProjections();
    public MapSettings MapSettings => _configService.MapConfig;
    //[ObservableProperty]
    //private MapSettings mapSettings = new MapSettings().GetMapSettings();
    public MobileSettings MobileSettings => _configService.MobileConfig;
    //[ObservableProperty]
    //private MobileSettings mobileSettings = new();
    [ObservableProperty]
    private Dictionary<string, object> data = new();
    [ObservableProperty]
    private bool measurementMode = false;
    [ObservableProperty]
    private bool targetMode = false;
    [ObservableProperty]
    private MapMode currentMapMode;
    [ObservableProperty]
    private ObservableCollection<Mobile> mobiles;
    [ObservableProperty]
    private ObservableCollection<DataViewItem> dataViewItems = new();
    [ObservableProperty]
    private ObservableCollection<string> fenceOffenders = new();
    [ObservableProperty]
    private bool fenceAlarmActive;
    [ObservableProperty]
    private bool loggingEnabled = false;
    //private PropertyChangedEventHandler mobileDataChanged;


    private string ProjectCRS;
    private Target currentTarget;
    private string lineName;
    private Guid _primeryMobileId;

    public event Action<Guid> PositionChanged;
    public event Action<Guid> HeadingChanged;
    public event Action MobilesReady;

    // 1. Maintain a strong typed dictionary reference to handlers per Mobile ID 
    // to cleanly find and remove them when unbinding the view.
    private readonly Dictionary<Guid, PropertyChangedEventHandler> _propertyHandlers = new();
    private readonly Dictionary<Guid, string> _fenceOffendersById = new();

    private readonly IConfigService _configService;
    private readonly IRawLogger _rawLogger;
    public MapViewModel(IConfigService configService, IRawLogger rawLogger)
    {
        _configService = configService;
        _rawLogger = rawLogger;

        // FIX: Load Mobiles from settings so that they are available when the view is initialized
        Mobiles = MobileSettings.Mobiles;
        //_primeryMobileId = Mobiles.FirstOrDefault(m => m.IsPrimery)?.Id ?? Guid.Empty;
    }
    
    private void InitProjection()
    {
        int epsg = int.Parse(MapSettings.CurrentProjection.Split(':')[1]);
        ProjectCRS = $"EPSG:{epsg}";

        // Set Position conversion delegates for ENToLatLon and LatLonToEN
        Position.LatLonToEN = (lon, lat) =>
        {
            MPoint p = new MPoint(lon, lat);
            Projection.Project("EPSG:4326", ProjectCRS, p);
            return (p.X, p.Y);
        };
        Position.ENToLatLon = (east, north) =>
        {
            MPoint p = new MPoint(east, north);
            Projection.Project(ProjectCRS, "EPSG:4326", p);
            return (p.Y, p.X); // Mapsui.MPoint: X=lon, Y=lat
        };
    }
    private void InitDataView()
    {
        // Load the data view items from the settings
        LoadDataViewItems();
    }
    private async Task InitMobilesAsync()
    {
        try
        {
            Mobiles = MobileSettings.Mobiles;
            // there must be at least 1 mobile
            if (Mobiles.Count < 1) throw new Exception("There must be at least 1 mobile !");
            // there must be only 1 primery
            if (Mobiles.Count(m => m.IsPrimery) > 1)
            {
                // remove primery from all 
                foreach (var mobile in Mobiles)
                {
                    mobile.IsPrimery = false;
                }
            }
            if (Mobiles.Count(m => m.IsPrimery) == 0)
            {
                // make the 1st primery
                Mobiles.First().IsPrimery = true;
            }
            // INIT Mobiles devices
            foreach (var mobile in Mobiles)
            {
                mobile.StatusChanged += StatusUpdated;
                await mobile.InitDevicesAsync();
                // Binds perfectly now because the signatures match Action<Guid, string>
                // Unique per-mobile lambda reference cached in dictionary for safe detachment later
                PropertyChangedEventHandler handler = (sender, e) =>
                {
                    if (e.PropertyName == nameof(Position))
                    {
                        OnMobilePositionChanged(mobile.Id, mobile.Data.Position);
                    }
                    else if (e.PropertyName == nameof(Motion))
                    {
                        OnMobileHeadingChanged(mobile.Id, mobile.Data.Motion.Heading);
                    }
                    UpdateDataView(mobile.Id);
                };
                _propertyHandlers[mobile.Id] = handler;
                mobile.Data.PropertyChanged += handler;
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Error: {ex.Message}");
        }
        MobilesReady?.Invoke();
    }
    private void InitMobiles()
    {
        try
        {
            Mobiles = MobileSettings.Mobiles;
            // there must be at least 1 mobile
            if (Mobiles.Count < 1) throw new Exception("There must be at least 1 mobile !");
            // there must be only 1 primery
            if (Mobiles.Count(m => m.IsPrimery) > 1)
            {
                // remove primery from all 
                foreach (var mobile in Mobiles)
                {
                    mobile.IsPrimery = false;
                }
            }
            if (Mobiles.Count(m => m.IsPrimery) == 0)
            {
                // make the 1st primery
                Mobiles.First().IsPrimery = true;
            }

            // INIT Mobiles devices
            foreach (var mobile in Mobiles)
            {
                mobile.StatusChanged += StatusUpdated;

                mobile.InitDevices();
                // Unique per-mobile lambda reference cached in dictionary for safe detachment later
                PropertyChangedEventHandler handler = (sender, e) =>
                {
                    if (e.PropertyName == nameof(Position))
                    {
                        OnMobilePositionChanged(mobile.Id, mobile.Data.Position);
                    }
                    else if (e.PropertyName == nameof(Motion))
                    {
                        OnMobileHeadingChanged(mobile.Id, mobile.Data.Motion.Heading);
                    }
                    else if (e.PropertyName == nameof(Depth))
                    {
                        OnMobileDepthChanged(mobile.Id, mobile.Data.Depth);
                    }
                    else if (e.PropertyName == nameof(MobileData.RawMessage))
                    {
                        OnMobileRawChanged(mobile.Id, mobile.Data.RawMessage);
                    }
                    UpdateDataView(mobile.Id);
                };
                _propertyHandlers[mobile.Id] = handler;
                mobile.Data.PropertyChanged += handler;
                //StatusUpdated;
                //mobileDataChanged = (sender, e) =>
                //{
                //    // Handle property changes in the mobile's data
                //    if (e.PropertyName == nameof(Position))
                //    {
                //        OnMobilePositionChanged(mobile.Id, mobile.Data.Position);
                //        // Notify UI about position change
                //    }
                //    else if (e.PropertyName == nameof(Motion))
                //    {
                //        OnMobileHeadingChanged(mobile.Id, mobile.Data.Motion.Heading);
                //    }
                //    // Update the data view for this mobile
                //    UpdateDataView(mobile.Id);
                //};
                //mobile.Data.PropertyChanged += mobileDataChanged;
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Error: {ex.Message}");
        }
        _primeryMobileId = Mobiles.FirstOrDefault(m => m.IsPrimery)?.Id ?? Guid.Empty;
        MobilesReady?.Invoke();
    }

    private void StatusUpdated(Guid id, string status)
    {
        Debug.WriteLine($"Mobile {Mobiles.First(m => m.Id == id).Name}: {status}");
    }

    private void UpdateDataView(Guid id)
    {
        // Find the mobile by ID
        Mobile mobile = Mobiles.FirstOrDefault(m => m.Id == id);
        foreach (var item in DataViewItems)
        {
            //item.FontSize = MapSettings.FontSize;
            if (item.MobileId == id)
            {
                // Support nested property names, e.g. "Position.Latitude"
                object current = mobile.Data;
                var parts = item.Name.Split('.').Skip(1);
                foreach (var part in parts)
                {
                    if (current == null) break;
                    var prop = current.GetType().GetProperty(part);
                    if (prop == null) { current = null; break; }
                    current = prop.GetValue(current);
                }
                item.Value = FormatData(item, current);
            }
            if (item.MobileId == DataViewItem.SystemId)
            {
                object current = null;
                // Handle system-wide properties
                if (item.Name == "LOGGING")
                {
                    item.Value = LoggingEnabled? "ON" : "OFF";
                }

                // handle Traget properties
                if (item.Name.StartsWith("Target "))
                {
                    if (currentTarget is null)
                    {
                        current = double.NaN; // or "N/A" for string properties
                    }
                    else if(mobile.IsPrimery)
                    {
                        MPoint vesselPoint = new MPoint(mobile.Data.Position.East, mobile.Data.Position.North);
                        switch (item.Name)
                        {
                            case "Target X":
                                current = currentTarget.X;
                                break;
                            case "Target Y":
                                current = currentTarget.Y;
                                break;
                            case "Target Dist":
                                current = vesselPoint.Distance(currentTarget);
                                break;
                            case "Target Brg":
                                current = vesselPoint.CalcBearing(currentTarget);
                                break;
                            case "Target Name":
                                current = currentTarget.Name;
                                break;
                        }
                    }
                }
                if (current is not null)
                {
                    item.Value = FormatData(item, current);
                }
            }
        }
    }

    private void OnMobileHeadingChanged(Guid mobileId, double heading)
    {
        HeadingChanged?.Invoke(mobileId);
    }

    private void OnMobilePositionChanged(Guid mobileId, Position position)
    {
        TimedPoint currentLocation = new TimedPoint(position.East, position.North, Mobiles.Single(m=>m.Id == mobileId).Data.Time.DateTime.ToLocalTime());
        // Log the location to a file
        LogLocation(mobileId, currentLocation);
        if (mobileId == _primeryMobileId && LoggingEnabled)
        {
            // log position to the current line file
            LogLine(currentLocation.ToString());
        }
        // Notify the view
        PositionChanged?.Invoke(mobileId);
        CheckFence(mobileId, position);
    }
    private void OnMobileDepthChanged(Guid id, Depth depth)
    {
        Debug.WriteLine($"Mobile {Mobiles.FirstOrDefault(x => x.Id == id)?.Name} - Depth: {depth.Meters}m");
        // TODO: Implement depth alarm logic here
        // Check if the depth is below a certain threshold and trigger an alarm if necessary
        // per mobile depth alarm settings
    }
    private void OnMobileRawChanged(Guid id, string rawMessage)
    {
        // TODO: Implement raw message handling logic here
        // Handle raw message changes if needed
        // For example, you could log the raw message or update a UI element
        if (id == _primeryMobileId && LoggingEnabled)
        {
            // log raw message to the current line file
            LogLine(rawMessage);
        }
    }
    private void CheckFence(Guid mobileId, Position position)
    {
        Mobile mobile = Mobiles.FirstOrDefault(m => m.Id == mobileId);
        if (mobile == null)
        {
            return;
        }
        bool isOffender = false;
        if (MapSettings.FenceArea != null && MapSettings.FenceArea.IsValid)
        {
            bool isInsideFence = MapSettings.FenceArea.Contains(new NetTopologySuite.Geometries.Point(position.East, position.North));
            isOffender = MapSettings.FenceInside ? !isInsideFence : isInsideFence;
        }

        void UpdateAlarm()
        {
            if (isOffender)
            {
                if (_fenceOffendersById.TryGetValue(mobileId, out string previousName))
                {
                    int previousIndex = FenceOffenders.IndexOf(previousName);
                    if (previousIndex >= 0)
                    {
                        FenceOffenders[previousIndex] = mobile.Name;
                    }
                }
                else
                {
                    FenceOffenders.Add(mobile.Name);
                }
                _fenceOffendersById[mobileId] = mobile.Name;
            }
            else if (_fenceOffendersById.Remove(mobileId, out string offenderName))
            {
                int offenderIndex = FenceOffenders.IndexOf(offenderName);
                if (offenderIndex >= 0)
                {
                    FenceOffenders.RemoveAt(offenderIndex);
                }
            }

            FenceAlarmActive = FenceOffenders.Count > 0;
        }

        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher != null && !dispatcher.CheckAccess())
        {
            dispatcher.Invoke(UpdateAlarm);
        }
        else
        {
            UpdateAlarm();
        }
    }

    /// <summary>
    /// Logs the location of a mobile device to a daily log file.
    /// </summary>
    /// <remarks>This method writes the location data to a log file in the directory specified by <see
    /// cref="MapSettings.LogDirectory"/>. The log file is named using the current date in the format "yyyyMMdd.log". If
    /// the log directory does not exist, it is created.</remarks>
    /// <param name="mobileId">The unique identifier of the mobile device whose location is being logged.</param>
    /// <param name="gpsPoint">The GPS coordinates of the mobile device, represented as an <see cref="MPoint"/> object.</param>
    private void LogLocation(Guid mobileId, TimedPoint point)
    {
        string mobileName = Mobiles.FirstOrDefault(m => m.Id == mobileId)?.Name ?? "UnknownMobile";
        string logPath = @$"{MapSettings.LogDirectory}\{DateTime.Today.ToString("yyyyMMdd")}_{mobileName}.log";
        if (!Directory.Exists(MapSettings.LogDirectory))
        {
            Directory.CreateDirectory(MapSettings.LogDirectory);
        }
        //var mobileData = Mobiles.Where(m => m.IsPrimery).FirstOrDefault().Data;
        //MPoint gpsPoint = new MPoint(mobileData.Position.Longitude, mobileData.Position.Latitude);
        //ProjectionDefaults.Projection.Project("EPSG:4326", ProjectCRS, gpsPoint);
        //// Create a new TimedPoint with the projected coordinates and the local time
        //TimedPoint point = new TimedPoint(gpsPoint.X, gpsPoint.Y, mobileData.Time.DateTime.ToLocalTime());
        File.AppendAllText(logPath, $"{point}\n");
    }

    /// <summary>
    /// Logging vessel trail to file using WGS84 -> Project projection
    /// </summary>
    private void LogLocation()
    {
        string logPath = @$"{MapSettings.LogDirectory}\{DateTime.Today.ToString("yyyyMMdd")}.log";
        if (!Directory.Exists(MapSettings.LogDirectory))
        {
            Directory.CreateDirectory(MapSettings.LogDirectory);
        }
        var mobileData = Mobiles.Where(m => m.IsPrimery).FirstOrDefault().Data;
        MPoint gpsPoint = new MPoint(mobileData.Position.Longitude, mobileData.Position.Latitude);
        ProjectionDefaults.Projection.Project("EPSG:4326", ProjectCRS, gpsPoint);
        // Create a new TimedPoint with the projected coordinates and the local time
        TimedPoint point = new TimedPoint(gpsPoint.X, gpsPoint.Y, mobileData.Time.DateTime.ToLocalTime());
        File.AppendAllText(logPath, $"{point.ToLocalTime()}\n");
    }
    private void LogLine(string data)
    {
        _rawLogger.LogLine(data);
    
        // Log the line to a file
        // TODO: Implement the logic to log the line to a file
        Debug.WriteLine($"Logging {lineName} with data: {data}");
    }
    private object FormatData(DataViewItem item, object current)
    {
        if (item.Type == typeof(double))
        {
            if (item.DisplayName.Contains("Latitude") || item.DisplayName.Contains("Longitude"))
            {
                // Format Lat/Lon values to type in settings
                item.Value = ((double)current).FormatLatLong(MapSettings.DegreeFormat);
            }
            else
            {
                // Format double values to n decimal places
                item.Value = ((double)current).ToString($"F{item.DecimalPlaces}");
            }
        }
        else if (item.Type == typeof(string))
        {
            // For string values, just assign the value directly
            item.Value = current?.ToString() ?? "N/A";
        }
        else if (item.Type == typeof(float))
        {
            // Format float values to n decimal places
            item.Value = ((float)current).ToString($"F{item.DecimalPlaces}");
        }
        else if (item.Type == typeof(int))
        {
            // Format int values as whole numbers
            item.Value = ((int)current).ToString();
        }
        else if (item.Type == typeof(bool))
        {
            // Convert bool to Yes/No
            item.Value = (bool)current ? "Yes" : "No";
        }
        else if (item.Type.BaseType == typeof(Enum))
        {
            item.Value = current.ToString().Replace('_', ' ');
        }
        else
        {
            item.Value = current?.ToString() ?? "N/A";
        }
        return item.Value;
    }
    private void LoadDataViewItems()
    {
        // Load the selected items from the default settings location
        DataViewItems = DataViewSettings.LoadDataViewSettingsFromFile();
        // Check if the loaded items are null or empty
        DataViewItems ??= [];
        if (DataViewItems.Count == 0)
        {
            // If no items are loaded, add default items
            AddDefaultDataViewItems();
            SaveDataViewItems();
        }
        ClearDataValues();
    }

    private void ClearDataValues()
    {
        foreach (var item in DataViewItems)
        {
            item.Value = null; // Clear the value for each item
        }
    }

    private void SaveDataViewItems()
    {
        DataViewSettings.SaveDataViewSettings(DataViewItems);
    }

    private void AddDefaultDataViewItems()
    {
        DataViewItems.Add(new DataViewItem("LOGGING", typeof(bool),DataViewItem.SystemId, false));
    }
    internal void OnSelectedTargetChanged(Target newTarget)
    {
        // Update the current target
        currentTarget = newTarget;
        UpdateDataView(Mobiles.Where(m => m.IsPrimery).FirstOrDefault().Id);
    }

    #region Commands
    [RelayCommand]
    private void Measure()
    {
        if (MeasurementMode)
        {
            CurrentMapMode = MapMode.Measure;
            TargetMode = false;
        }
        else if (!TargetMode) { CurrentMapMode = MapMode.Navigate; }
    }
    [RelayCommand]
    private void Target()
    {
        if (TargetMode)
        {
            CurrentMapMode = MapMode.Target;
            MeasurementMode = false;
        }
        else if (!MeasurementMode) { CurrentMapMode = MapMode.Navigate; }
    }
    [RelayCommand]
    private void OpenDataDisplayDialog()
    {
        // Create the dialog window and its ViewModel
        var dialogViewModel = new ShellDialogViewModel();
        var dialogWindow = new ShellDialogWindow(dialogViewModel);

        // Create the DataDisplayDialogPage and its ViewModel
        var dataDisplayDialogViewModel = new DataDisplayDialogViewModel(DataViewItems, MobileSettings);
        var dataDisplayDialogPage = new DataDisplayDialogPage(dataDisplayDialogViewModel);

        // Navigate the dialog's frame to the page
        dialogWindow.GetDialogFrame().Navigate(dataDisplayDialogPage);
        // Show as dialog
        dialogWindow.ShowDialog();
        DataViewItems = dataDisplayDialogViewModel.SelectedItems;
        //foreach (var item in DataViewItems)
        //{
        //    item.FontSize = MapSettings.FontSize;
        //}
        SaveDataViewItems();
    }
    [RelayCommand]
    public async Task SaveMapSettingsAsync()
    {
        await _configService.SaveMapSettingsAsync();
    }
    [RelayCommand]
    public void ToggleLogging()
    {
        //LoggingEnabled = !LoggingEnabled;
        // Update the DataViewItem for logging
        //var loggingItem = DataViewItems.FirstOrDefault(item => item.Name == "LOGGING");
        //if (loggingItem != null)
        //{
        //    loggingItem.Value = LoggingEnabled ? "ON" : "OFF";
        //}
        switch (LoggingEnabled)
        {
            case true:
                // start a logging task to log a line to file with date-time in the name
                lineName = $"{DateTime.Now:yyyyMMdd_HHmmss}.raw";
                _rawLogger?.StartLogging(Path.Combine(MapSettings.LogDirectory, lineName));
                break;
            case false:
                // stop logging
                lineName = string.Empty;
                _rawLogger?.StopLogging();
                break;
        }
    }
    #endregion

    public void OnNavigatedTo(object parameter)
    {
        InitMobiles();
        //_ = InitMobilesAsync();
        InitDataView();
        InitProjection();
        //MapSettings = MapSettings.GetMapSettings();
        //MobileSettings = new MobileSettings();
    }
    public void OnNavigatedFrom()
    {
        _ = _configService.SaveMapSettingsAsync();
        //MapSettings.SaveMapSettings();
        try
        {
            foreach (var mobile in Mobiles)
            {
                // Detach Action<Guid, string> pointer using matching signature
                mobile.StatusChanged -= StatusUpdated;
                // Detach PropertyChanged handlers safely using stored delegate targets
                if (_propertyHandlers.TryGetValue(mobile.Id, out var handler))
                {
                    if (mobile.Data != null)
                    {
                        mobile.Data.PropertyChanged -= handler;
                    }
                    _propertyHandlers.Remove(mobile.Id);
                }
                mobile.Dispose();
            }
            _rawLogger?.Dispose();
        }
        catch (Exception)
        {
            throw;
        }
    }
}
