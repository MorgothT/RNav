using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mapper_v1.Contracts.Services;
using Mapper_v1.Models;
using Microsoft.Win32;
using System.Text;

namespace Mapper_v1.ViewModels;

public partial class ChartsViewModel : ObservableObject
{

    //[ObservableProperty]
    //private MapSettings mapSettings = new MapSettings().GetMapSettings();
    public MapSettings MapSettings => _configService.MapConfig;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(MoveDownCommand), nameof(MoveUpCommand),
        nameof(MoveTopCommand), nameof(MoveButtomCommand), nameof(RemoveChartCommand), nameof(ExportChartsCommand))]
    private ChartItem selectedChart;
    private readonly IConfigService _configService;

    public ChartsViewModel(IConfigService configService)
    {
        _configService = configService;
    }

    [RelayCommand]
    private void SaveCharts()
    {
        //MapSettings.SaveMapSettings();
        _configService.SaveMapSettingsAsync();
    }
    [RelayCommand]
    private void AddChart()
    {
        // INFO: add more Chart types here
        StringBuilder builder = new StringBuilder()
            .Append("Vector files(*.shp; *.dxf)| *.shp; *.dxf")
            .Append("|Raster files (*.tif;*.ecw)|*.tif;*.ecw")
            .Append("|XYZ files (*.xyz;*.csv)|*.xyz;*.csv")
            .Append("|All files (*.*)|*.*");
        OpenFileDialog ofd = new OpenFileDialog
        {
            Filter = builder.ToString()
            //@"Vector files (*.shp;*.dxf)|*.shp;*.dxf|Raster files (*.tif;*.ecw)|*.tif;*.ecw|All files (*.*)|*.*"
        };
        if (ofd.ShowDialog() == true)
        {
            if (!MapSettings.ChartItems.Any(x => x.Path == ofd.FileName))
            {
                ChartItem chart = new(ofd.FileName);
                chart.Projection = MapSettings.CurrentProjection;
                MapSettings.ChartItems.Add(chart);
                SelectedChart = chart;
            }
        }
        //MapSettings.SaveMapSettings();
    }
    [RelayCommand(CanExecute = "CanMoveItem")]
    private void RemoveChart()
    {
        if (SelectedChart is not null)
        {
            int idx = MapSettings.ChartItems.IndexOf(SelectedChart);
            MapSettings.ChartItems.Remove(SelectedChart);
            if (MapSettings.ChartItems.Count > 0)
            {
                SelectedChart = idx < MapSettings.ChartItems.Count - 1 ? MapSettings.ChartItems[idx + 1] : MapSettings.ChartItems.Last();
            }
            //MapSettings.SaveMapSettings();
        }
    }
    [RelayCommand(CanExecute = "CanMoveItem")]
    private void MoveUp()
    {
        int idx = MapSettings.ChartItems.IndexOf(SelectedChart);
        if (idx > 0)
        {
            MapSettings.ChartItems.Move(idx, idx - 1);
            SelectedChart = MapSettings.ChartItems[idx - 1];
        }
        //MapSettings.SaveMapSettings();
    }
    [RelayCommand(CanExecute = "CanMoveItem")]
    private void MoveDown()
    {
        int idx = MapSettings.ChartItems.IndexOf(SelectedChart);
        if (idx < MapSettings.ChartItems.Count - 1)
        {
            MapSettings.ChartItems.Move(idx, idx + 1);
            SelectedChart = MapSettings.ChartItems[idx + 1];
        }
        //MapSettings.SaveMapSettings();
    }
    [RelayCommand(CanExecute = "CanMoveItem")]
    private void MoveTop()
    {
        int idx = MapSettings.ChartItems.IndexOf(SelectedChart);
        if (idx > 0)
        {
            MapSettings.ChartItems.Move(idx, 0);
            SelectedChart = MapSettings.ChartItems[0];
        }
        //MapSettings.SaveMapSettings();
    }
    [RelayCommand(CanExecute = "CanMoveItem")]
    private void MoveButtom()
    {
        int idx = MapSettings.ChartItems.IndexOf(SelectedChart);
        if (idx < MapSettings.ChartItems.Count - 1)
        {
            MapSettings.ChartItems.Move(idx, MapSettings.ChartItems.Count - 1);
            SelectedChart = MapSettings.ChartItems[MapSettings.ChartItems.Count - 1];
        }
        //MapSettings.SaveMapSettings();
    }
    private bool CanMoveItem()
    {
        return SelectedChart is not null;
    }

    [RelayCommand]
    private void ImportCharts()
    {
        MapSettings.ImportCharts();
    }
    [RelayCommand(CanExecute = nameof(CanExportCharts))]
    private void ExportCharts()
    {
        MapSettings.ExportCharts();
    }
    private bool CanExportCharts()
    {
        return MapSettings.ChartItems.Count > 0;
    }

}
