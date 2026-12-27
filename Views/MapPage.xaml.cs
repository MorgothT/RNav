using BruTile.Cache;
using BruTile.Predefined;
using BruTile.Web;
using Mapper_v1.Converters;
using Mapper_v1.Core.Models;
using Mapper_v1.Core.Projections;
using Mapper_v1.Helpers;
using Mapper_v1.Layers;
using Mapper_v1.Models;
using Mapper_v1.Projections;
using Mapper_v1.Properties;
using Mapper_v1.Providers;
using Mapper_v1.ViewModels;
using Mapsui;
using Mapsui.Extensions;
using Mapsui.Extensions.Provider;
using Mapsui.Layers;
using Mapsui.Nts;
using Mapsui.Nts.Extensions;
using Mapsui.Nts.Providers.Shapefile;
using Mapsui.Projections;
using Mapsui.Providers;
using Mapsui.Rendering.Skia;
using Mapsui.Styles;
using Mapsui.Tiling;
using Mapsui.Tiling.Layers;
using Mapsui.UI.Wpf;
using Mapsui.UI.Wpf.Extensions;
using Mapsui.Widgets.ScaleBar;
using netDxf;
using netDxf.Header;
using NetTopologySuite.Geometries;
using NetTopologySuite.IO;
using Newtonsoft.Json;
using SkiaSharp.Views.WPF;
using System.ComponentModel;
using System.Data;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Windows.System.Update;

namespace Mapper_v1.Views;

public partial class MapPage : Page
{
    public Dictionary<Guid, BoatShapeLayer> MobileLayers = new();
    public MemoryLayer BoatTrailLayer;
    private MPoint measureStart;
    private WritableLayer MeasurementLayer;
    private GenericCollectionLayer<List<IFeature>> TargetsLayer = new();
    private int SelectedTargetId = -1;
    private List<TimedPoint> MyTrail = new();
    private readonly MapViewModel vm;
    private string ProjectCRS;

    public event Action<Target> SelectedTargetChanged;
    private Target _selectedTarget;
    public Target SelectedTarget
    {
        get => _selectedTarget;
        set
        {
            if (!Equals(_selectedTarget, value))
            {
                _selectedTarget = value;
                SelectedTargetChanged?.Invoke(_selectedTarget);
            }
        }
    }

    private TileLayer _osm;
    private TileLayer _sat;
    private TileLayer _labels;
    private TileLayer _nautical;

    public MapPage(MapViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;

        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        vm = viewModel;
        vm.MobilesReady += () => Dispatcher.Invoke(InitMapLayers);
        SelectedTargetChanged += OnSelectedTargetChanged;
        InitDataDisplay();
        InitMapControl();
        InitUIControls();

        vm.HeadingChanged += (mobileId) =>
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => UpdateMobileDirection(mobileId)));
        };
        vm.PositionChanged += (mobileId) =>
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => UpdateMobileDirection(mobileId)));
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => UpdateMobilePosition(mobileId)));
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => UpdateTrail(mobileId)));
        };
        
    }
    private void OnSelectedTargetChanged(Target newTarget)
    {
        // Handle the new selected target here, e.g., notify the ViewModel or update UI
        // Example: vm can be notified or you can update UI elements
        vm.OnSelectedTargetChanged(newTarget);
    }
    private void InitMapControl()
    {
        LoadMapControlState();
        MapControl.MouseMove += MapControlOnMouseMove;
        MapControl.Info += MapControl_Click;
        MapControl.MouseRightButtonDown += MapControl_MouseRightButtonDown;

        MapControl.Map.Navigator.RotationLock = false;
        MapControl.Map.Navigator.UnSnapRotation = 30;
        MapControl.Map.Navigator.ReSnapRotation = 5;
        // removes default widgets
        MapControl.Map.Widgets.Clear();
        // Scale Bar Widget
        MapControl.Map.Widgets.Add(new ScaleBarWidget(MapControl.Map)
        {
            MaxWidth = 100,
            ScaleBarMode = ScaleBarMode.Both,
            Margin = new(10, 10),
            //MarginX = 10,
            //MarginY = 10,
            HorizontalAlignment = Mapsui.Widgets.HorizontalAlignment.Left,
            SecondaryUnitConverter = NauticalUnitConverter.Instance
        });
        MapControl.Map.Navigator.OverrideZoomBounds = new MMinMax(1000000, 0.0149); // zoom to about 1m (depens on Lattitude)

        try
        {
            SetCRS();
            //InitMapLayers();
        }
        catch (Exception)
        {
            throw;
        }
    }
    private void InitUIControls()
    {
        ColorSelector.SelectedColor = MapControl.Map.BackColor.ToWMColor();
        Rotation.Foreground = MapControl.Map.BackColor.InvertColor().ToBrush();
        RotationSlider.Value = MapControl.Map.Navigator.Viewport.Rotation / 3.6;
        Rotation.Text = MapControl.Map.Navigator.Viewport.Rotation.ToString("F0");
    }
    private void InitDataDisplay()
    {
        foreach (var item in vm.DataViewItems)
        {
            item.FontSize = vm.MapSettings.FontSize;
        }
    }
    private void SetCRS()
    {
        MapControl.Map.CRS = "EPSG:3857";
        ProjectionDefaults.Projection = new WktProjections(); //new IsraelProjections();
        int epsg = int.Parse(vm.MapSettings.CurrentProjection.Split(':')[1]); 
        ProjectCRS = $"EPSG:{epsg}";
    }


    #region Data Presistence
    private void LoadSavedTargets()
    {
        SelectedTargetId = vm.MapSettings.SelectedTargetId;
        foreach (Target target in vm.MapSettings.TargetList)
        {
            var feature = Target.CreateTargetFeature(target, vm.MapSettings.TargetSettings.TargetRadius, vm.MapSettings.DegreeFormat);
            if ((int)feature["Id"] == SelectedTargetId)
            {
                feature["IsSelected"] = true;
                SelectedTarget = target;
            }
            ProjectionDefaults.Projection.Project(ProjectCRS, MapControl.Map.CRS, feature);
            TargetsLayer?.Features.Add(feature);
        }
    }
    private void InitMapLayers()
    {
        // Special layers
        foreach (var mobile in vm.Mobiles)
        {
            MobileShapeSettings shapeSettings = mobile.MobileShapeSettings;
            var shape = new BoatShape(shapeSettings.ShapePath, shapeSettings.ShapeFill, shapeSettings.ShapeOutline);
            if (mobile.IsPrimery)
            {
                MobileLayers[mobile.Id] = new BoatShapeLayer(MapControl.Map, shape, mobile.Id)
                {
                    CalloutText = mobile.Name,
                    Enabled = true,
                    IsCentered = ToggleTracking.IsChecked.Value,
                    Name = mobile.Name
                };
            }
            else
            {
                MobileLayers[mobile.Id] = new BoatShapeLayer(MapControl.Map, shape, mobile.Id)
                {
                    CalloutText = mobile.Name,
                    Enabled = true,
                    IsCentered = false,
                    Name = mobile.Name
                };
            }
        }
        BoatTrailLayer = new MemoryLayer()
        {
            //Features = new[] { CreateTrailFeature() },
            Name = "BoatTrail",

            Style = new VectorStyle
            {
                Fill = null,
                Outline = null,
                Line = { Color = MobileLayers[vm.Mobiles[0].Id].BoatShape.OutlineColor.ToMapsuiColor() }
            }
        };
        MeasurementLayer = new WritableLayer()
        {
            Name = "Measurement",
            Opacity = 0.7f
        };
        TargetsLayer = new GenericCollectionLayer<List<IFeature>>
        {
            Name = "Targets",
            //IsMapInfoLayer = true,
            Style = new TargetStyle()
            {
                Color = vm.MapSettings.TargetSettings.TargetColor.ToSKColor(),
                SelectedColor = vm.MapSettings.TargetSettings.SelectedTargetColor.ToSKColor(),
                Opacity = vm.MapSettings.TargetSettings.TargetOpacity,
                Radius = vm.MapSettings.TargetSettings.TargetRadius
            }
        };

        // Layer renderers
        MapRenderer.RegisterStyleRenderer(typeof(BoatStyle), new BoatRenderer());
        MapRenderer.RegisterStyleRenderer(typeof(TargetStyle), new TargetRenderer());
        MapRenderer.RegisterStyleRenderer(typeof(PointStyle), new PointRenderer());
        MapRenderer.RegisterStyleRenderer(typeof(BoatLabelStyle), new BoatLabelRenderer());

        // Adding the layers to the map
        AddOverlayLayers(vm.MapSettings.MapOverlay);

        if (vm.MapSettings.FenceArea != null)
        {
            var fenceFeature = vm.MapSettings.FenceArea.ToProjectedFeature(ProjectCRS, MapControl.Map.CRS);
            var fenceLayer = new MemoryLayer()
            {
                Name = "Fence",
                Features = new[] { fenceFeature },
                Style = new VectorStyle
                {
                    Fill = new Brush { Color = Color.Transparent },
                    Outline = new Pen { Color = Color.OrangeRed, Width = 2 }
                }
            };
            MapControl.Map.Layers.Add(fenceLayer);
        }
        AddCharts();
        LoadLastTrail();
        if (vm.MapSettings.ShowTargets == true)
        {
            LoadSavedTargets();
            MapControl.Map.Layers.Add(TargetsLayer);
        }
        MapControl.Map.Layers.Add(BoatTrailLayer);
        foreach (var layer in MobileLayers.Values)
        {
            MapControl.Map.Layers.Add(layer);
        }
        MapControl.Map.Layers.Add(MeasurementLayer);
        //TODO: UI to move charts order and enable layers
    }

    private void AddOverlayLayers(MapOverlayType mapOverlayType)
    {
        // Tile Cache
        string baseCacheDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "RNav", "TileCache");
        // create & add the layers
        _osm = CreateCachedLayer(
            name: "OpenStreetMap",
            url: "https://tile.openstreetmap.org/{z}/{x}/{y}.png",
            cacheFolder: Path.Combine(baseCacheDir, "OSM"),
            format: "png",
            20
            );
        _sat = CreateCachedLayer(
            name: "EsriSatellite",
            url: "https://server.arcgisonline.com/ArcGIS/rest/services/World_Imagery/MapServer/tile/{z}/{y}/{x}",
            cacheFolder: Path.Combine(baseCacheDir, "Satellite"),
            format: "jpg",
            maxZoom: 18
        );
        _labels = CreateCachedLayer(
            name: "HybridLabels",
            url: "https://server.arcgisonline.com/arcgis/rest/services/Reference/World_Boundaries_and_Places/MapServer/tile/{z}/{y}/{x}",
            cacheFolder: Path.Combine(baseCacheDir, "Labels"),
            format: "png",
            maxZoom: 18
        );
        _nautical = CreateCachedLayer(
            name: "OpenSeaMap",
            url: "https://tiles.openseamap.org/seamark/{z}/{x}/{y}.png",
            cacheFolder: Path.Combine(baseCacheDir, "Seamarks"),
            format: "png",
            maxZoom: 18
        );
        MapControl.Map.Layers.Add(_osm, -1);
        MapControl.Map.Layers.Add(_sat, -1);
        MapControl.Map.Layers.Add(_labels, -1);
        MapControl.Map.Layers.Add(_nautical, -1);

        //_osm = OpenStreetMap.CreateTileLayer("RNav_OSM");
        //MapControl.Map.Layers.AddOnBottom(_osm, -1);
        //_sat = CreateSatelliteLayer();
        //MapControl.Map.Layers.AddOnBottom(_sat, -1);

        //"https://server.arcgisonline.com/Reference/World_Boundaries_and_Places/MapServer/tile/"
        //"https://server.arcgisonline.com/ArcGIS/rest/services/World_Imagery/MapServer/tile/{z}/{y}/{x}",
        // set the active one
        SetOverlayMode(mapOverlayType);
    }

    private void SetOverlayMode(MapOverlayType mapOverlayType)
    {
        _osm.Enabled = mapOverlayType == MapOverlayType.OpenStreetMap;
        _sat.Enabled = mapOverlayType == MapOverlayType.Satallite || mapOverlayType == MapOverlayType.Hybrid;
        _labels.Enabled = mapOverlayType == MapOverlayType.Hybrid;
        _nautical.Enabled = mapOverlayType == MapOverlayType.Nautical;
        MapControl.Map.RefreshData();
    }

    private static TileLayer CreateCachedLayer(
        string name, string url, string cacheFolder, string format, int maxZoom)
    {
        var cache = new FileCache(cacheFolder, format);

        var source = new HttpTileSource(
            tileSchema: new GlobalSphericalMercator(0, maxZoom),
            urlFormatter: url,
            name: name,
            persistentCache: cache,
            configureHttpRequestMessage: r =>
                r.Headers.TryAddWithoutValidation("User-Agent", "RNav")
        );

        return new TileLayer(source) { Name = name };
    }
    private void AddCharts()
    {
        foreach (var chart in vm.MapSettings.ChartItems)
        {
            try
            {
                if (ProjectProjections.GetProjections().Contains(chart.Projection) == false)
                    chart.Projection = ProjectProjections.GetProjections()[0];
                if (chart.Enabled == false) continue;   //Skiping inactive charts
                if (File.Exists(chart.Path))
                {
                    switch (chart.ChartType)
                    {
                        case ChartType.Shapefile:
                            MapControl.Map.Layers.Add(CreateShpLayer(chart));
                            break;
                        case ChartType.Geotiff:
                            MapControl.Map.Layers.Add(CreateTiffLayer(chart));
                            break;
                        case ChartType.Dxf:
                            if (DxfDocument.CheckDxfFileVersion(chart.Path) < DxfVersion.AutoCad2000)
                            {
                                MessageBox.Show($"Error: {chart.Path}\nMinimum DXF version is AutoCad2000 !");
                                break;
                            }
                            else
                            {
                                MapControl.Map.Layers.Add(CreateDxfLayer(chart));
                                break;
                            }
                        case ChartType.Ecw:
                            MapControl.Map.Layers.Add(CreateEcwLayer(chart));
                            break;
                        case ChartType.Xyz:
                            MapControl.Map.Layers.Add(CreateSurfaceLayer(chart));
                            break;
                        case ChartType.Unsupported:
                            break;
                        default:
                            break;
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error adding chart layer: {chart.Path}\n{ex.Message}");
                //throw new Exception("Error adding chart layer: " + chart.Path, ex);
            }
        }
    }
    private void LoadLastTrail()
    {
        try
        {
            MyTrail = vm.MapSettings.LastTrail;
            //MyTrail = mapSettings.GetTrail();
        }
        catch (Exception)
        {

        }
        if (MyTrail is null)
        {
            MyTrail = new();
            vm.MapSettings.LastTrail = MyTrail;
            //vm.MapSettings.SaveMapSettings();
            vm.SaveMapSettingsCommand.Execute(null);
        }
    }
    private void SaveMapControlState()
    {
        Properties.MapControl.Default.BackColor = MapControl.Map.BackColor.ToColorString();
        Properties.MapControl.Default.Rotation = MapControl.Map.Navigator.Viewport.Rotation;
        Properties.MapControl.Default.BtnTrackingState = (bool)ToggleTracking.IsChecked;
        Properties.MapControl.Default.BtnHeadingState = (bool)ToggleNoseUp.IsChecked;
        Properties.MapControl.Default.DataDisplayState = DataDisplayPanel.IsExpanded;
        Properties.MapControl.Default.Save();
    }
    private void LoadMapControlState()
    {
        if (MapControl.Map is not null)
        {

            MapControl.Map.BackColor = Properties.MapControl.Default.BackColor.ToMapsuiColor();
            MapControl.Map.Navigator.RotateTo(Properties.MapControl.Default.Rotation);
            ToggleTracking.IsChecked = Properties.MapControl.Default.BtnTrackingState;
            ToggleNoseUp.IsChecked = Properties.MapControl.Default.BtnHeadingState;
            DataDisplayPanel.IsExpanded = Properties.MapControl.Default.DataDisplayState;
        }
    }
    private void SaveViewport()
    {
        Properties.MapControl.Default.Viewport = JsonConvert.SerializeObject(MapControl.Map.Navigator.Viewport);
        Properties.MapControl.Default.Save();
    }
    private void LoadViewport()
    {
        try
        {
            MapControl.Map.Navigator.SetViewport(JsonConvert.DeserializeObject<Viewport>(Properties.MapControl.Default.Viewport));
            MapControl.Map.Navigator.RotateTo(Properties.MapControl.Default.Rotation);
        }
        catch (Exception)
        {
        }
    }
    #endregion

    #region GNSS_Methods
    private void UpdateTrail(Guid mobileId)
    {
        if (vm.MapSettings.TrailDuration == 0) return;
        Mobile mobile = vm.Mobiles.Where(m => m.Id == mobileId).Single();
        if (mobile.IsPrimery == false) return; // Only update trail for primary mobile

        MPoint gpsPoint = new MPoint(mobile.Data.Position.Longitude, mobile.Data.Position.Latitude);
        ProjectionDefaults.Projection.Project("EPSG:4326", ProjectCRS, gpsPoint);
        TimedPoint point = new TimedPoint(gpsPoint.X, gpsPoint.Y, mobile.Data.Time.DateTime.ToLocalTime());
        MyTrail.Add(point);
        if (MyTrail.Count < 2)
        {
            return;
        }
        MyTrail.RemoveAll(x => point.Time.Subtract(x.Time) > TimeSpan.FromMinutes(vm.MapSettings.TrailDuration));
        //mapSettings.SaveTrail(MyTrail);
        vm.MapSettings.LastTrail = MyTrail;
        try
        {
            BoatTrailLayer.Features = [CreateTrailFeature()];
            if (BoatTrailLayer.Features != null && BoatTrailLayer.Features.First() != null)
            {
                ProjectionDefaults.Projection.Project(ProjectCRS, MapControl.Map.CRS, BoatTrailLayer.Features);
            }
        }
        catch (Exception)
        {

        }
    }
    private void ClearTrail()
    {
        try
        {
            if (MyTrail.Count < 2) return;
            MyTrail.RemoveRange(0, MyTrail.Count - 1);
            //mapSettings.SaveTrail(MyTrail);
            vm.MapSettings.LastTrail = MyTrail;
        }
        catch
        {
        }
    }
    private void UpdateMobilePosition(Guid mobileId)
    {
        try
        {
            var position = vm.Mobiles.Single(m => m.Id == mobileId).Data.Position;
            MPoint point = new MPoint(position.Longitude, position.Latitude);
            ProjectionDefaults.Projection.Project("EPSG:4326", MapControl.Map.CRS, point);

            //var layer = MobileLayers.SingleOrDefault(m => m.MobileId == mobileId);
            var layer = MobileLayers.GetValueOrDefault(mobileId);
            if (layer is null)
            {
                var mobile = vm.Mobiles.SingleOrDefault(m => m.Id == mobileId);
                if (mobile is not null)
                    layer = MobileLayers.FirstOrDefault(l => string.Equals(l.Value.Name, mobile.Name, StringComparison.OrdinalIgnoreCase)).Value;
            }
            if (layer is null)
            {
                Debug.WriteLine($"Error: No layer found for mobile id: {mobileId}");
                return;
            }
            layer.UpdateMyLocation(point);
            layer.DataHasChanged();
            MRect pointRect = new(point.X, point.Y);
            if (MapControl.Map.Extent?.Intersects(pointRect) == false && layer.IsCentered)
            {
                MapControl.Map.Navigator.OverridePanBounds = MapControl.Map.Extent.Join(pointRect.Grow(1));
                MapControl.Map.Navigator.CenterOn(point);
            }
            //var extent = MapControl.Map.Navigator.Viewport.ToExtent();
        }
        catch (Exception)
        {
            Debug.WriteLine($"Error updating position for mobile id: {mobileId} ");
            return;
        }
    }
    private void UpdateMobileDirection(Guid mobileId)
    {
        double mapRotation = Properties.MapControl.Default.Rotation;
        var layer = MobileLayers.GetValueOrDefault(mobileId);
        var mobile = vm.Mobiles.SingleOrDefault(m => m.Id == mobileId);
        if (layer is null)
        {
            if (mobile is not null)
            {
                layer = MobileLayers.FirstOrDefault(l => string.Equals(l.Value.Name, mobile.Name, StringComparison.OrdinalIgnoreCase)).Value;
            }
            else
            {
                Debug.WriteLine($"Error: No layer & mobile found for mobile id: {mobileId}");
            }
            if (layer is null)
            {
                Debug.WriteLine($"Error: No layer found for mobile id: {mobileId}");
                return;
            }
        }

        double heading = mobile.Data.Motion.Heading; // Default to 0 if heading is null

        if (ToggleNoseUp.IsChecked.Value)
        {
            if (mobile.IsPrimery)
            {
                layer.UpdateMyDirection(heading, heading);
                MapControl.Map.Navigator.RotateTo(360 - heading);
            }
            else
            {
                layer.UpdateMyDirection(heading, -MapControl.Map.Navigator.Viewport.Rotation);
            }
        }
        else
        {
            layer.UpdateMyDirection((heading + mapRotation) % 360, 0);
        }
    }
    #endregion

    #region LayerCreators
    private ILayer CreateTiffLayer(ChartItem chart)
    {
        var colorTrans = new List<Color>
                        {
                            chart.FillColor.ToMapsuiColor()
                        };
        IProvider tiffsource = new GeoTiffProvider(chart.Path, colorTrans)
        {
            CRS = $"EPSG:{chart.Projection.Split(':')[1]}"
        };
        var datasource = new ProjectingProvider(tiffsource)
        {
            CRS = MapControl.Map.CRS
        };
        var layer = new Layer
        {
            Style = null,
            Opacity = chart.Opacity,
            Enabled = chart.Enabled,
            Name = chart.Name,
            DataSource = datasource //new GeoTiffProvider(chart.Path, colorTrans)
        };

        return layer;
    }
    private ILayer CreateEcwLayer(ChartItem chart)
    {
        var colorTrans = new List<Color>
        {
            chart.FillColor.ToMapsuiColor()
        };
        EcwProvider ecwsource = new EcwProvider(chart.Path, colorTrans, chart.MaxResulotion)
        {
            CRS = $"EPSG:{chart.Projection.Split(':')[1]}"
        };
        var datasource = new ProjectingProvider(ecwsource)
        {
            CRS = MapControl.Map.CRS
        };
        var layer = new Layer
        {
            Opacity = chart.Opacity,
            Enabled = chart.Enabled,
            Name = chart.Name,
            Style = new RasterStyle(),
            DataSource = datasource
        };
        return new RasterizingLayer(layer);
        //return layer;
    }
    private ILayer CreateShpLayer(ChartItem chart)
    {
        IProvider shpsource = new ShapeFile(chart.Path, true, readPrjFile: true, null);
        shpsource.CRS = $"EPSG:{chart.Projection.Split(':')[1]}";
        var datasource = new ProjectingProvider(shpsource)
        {
            CRS = MapControl.Map.CRS
        };
        var layer = new Layer
        {
            Opacity = chart.Opacity,
            Enabled = chart.Enabled,
            Name = chart.Name,
            DataSource = datasource,    //shpsource,
            Style = GetShapefileStyles(chart)
        };
        return layer;
    }
    private DxfLayer CreateDxfLayer(ChartItem chart)
    {
        var layer = new DxfLayer(chart, vm.MapSettings.PointSettings)
        {
            Opacity = chart.Opacity,
            Enabled = chart.Enabled,
            Name = chart.Name,
            //Style = GetDxfStyles(chart),   //TODO: Change styles so labels don't have circles !
        };

        ProjectionDefaults.Projection.Project($"EPSG:{chart.Projection.Split(':')[1]}", MapControl.Map.CRS, layer.Features);
        return layer;
    }
    private static SurfaceLayer CreateSurfaceLayer(ChartItem chart)
    {
        string crs = $"EPSG:{chart.Projection.Split(':')[1]}";
        // LineWidth used as boolean for IsElevation
        SurfaceProvider provider = new(chart.Path, crs,chart.MaxResulotion,chart.LineWidth);
        var layer = new SurfaceLayer
        {
            DataSource = provider,
            Style = null,
            Opacity = chart.Opacity,
            Name = chart.Name,
            Enabled = chart.Enabled,
        };
        return layer;
    }
    //public static TileLayer CreateSatelliteLayer()
    //{
    //    // Example using Esri World Imagery (note: check Esri's terms of use for production/commercial apps)
    //    var tileSource = new HttpTileSource(
    //        tileSchema: new GlobalSphericalMercator(),
    //        urlFormatter: "https://server.arcgisonline.com/ArcGIS/rest/services/World_Imagery/MapServer/tile/{z}/{y}/{x}",
    //        name: "EsriSatellite",
    //        configureHttpRequestMessage: r =>
    //            r.Headers.TryAddWithoutValidation("User-Agent", "RNav-Sat")
    //    );

    //    return new TileLayer(tileSource)
    //    {
    //        Name = "Satellite"
    //    };
    //}
    #endregion

    #region Helpers
    private void ZoomActive()
    {
        //MyBoatLayer.MyLocation.X.ToString();
        MRect ext = null;
        var activeLayers = MapControl.Map.Layers.GetLayersOfAllGroups().Except(MapControl.Map.Layers.GetLayers(-1));
        foreach (var layer in activeLayers)
        {
            if (layer.Enabled)
            {
                if (ext is null)
                {
                    ext = layer.Extent;
                }
                else
                {
                    //if (layer is BoatShapeLayer ml)
                    //    ext = ext.Join(ml.MyLocation.MRect.Grow(10));
                    ext = ext.Join(layer.Extent);
                }
            }
        }
        if (ext is not null)
        {
            //ext = ext.Grow(1.1); //Add 10% margin
            MapControl.Map.Navigator.ZoomToBox(ext);
            //MapControl.Map.Navigator.OverridePanBounds = ext; // lock the panning to data

        }
    }
    private static StyleCollection GetShapefileStyles(ChartItem chart)
    {
        var styles = new StyleCollection();
        styles.Styles.Add(new VectorStyle
        {
            Outline = new Pen   // Outline of Areas and Points
            {
                Width = chart.LineWidth,
                Color = chart.OutlineColor.ToMapsuiColor()//new Color(255, 0, 0, 0)
            },
            Fill = new Brush { Color = chart.FillColor.ToMapsuiColor() },   // Fill of Areas and Points
            Line = new Pen  //Polyline Style
            {
                Width = chart.LineWidth,
                Color = chart.LineColor.ToMapsuiColor()
            }
        }); ;
        styles.Styles.Add(new LabelStyle
        {
            ForeColor = chart.LabelColor.ToMapsuiColor(),
            BackColor = new Brush(chart.BackroundColor.ToMapsuiColor()),
            Font = new Font { FontFamily = "GenericSerif", Size = (double)chart.LabelFontSize },
            HorizontalAlignment = (LabelStyle.HorizontalAlignmentEnum)chart.HorizontalAlignment, //LabelStyle.HorizontalAlignmentEnum.Center,
            VerticalAlignment = (LabelStyle.VerticalAlignmentEnum)chart.VerticalAlignment, //LabelStyle.VerticalAlignmentEnum.Center,
            Offset = new Offset { X = 0, Y = 0 },
            Halo = new Pen { Color = chart.HaloColor.ToMapsuiColor(), Width = 1 },
            CollisionDetection = true,
            LabelColumn = chart.LabelAttributeName
        });
        return styles;
    }
    private void DrawLine(MPoint to)
    {
        MeasurementLayer.Clear();
        var line = new WKTReader().Read($"LINESTRING ({measureStart.X} {measureStart.Y},{to.X} {to.Y})");
        var feature = new GeometryFeature(line);
        ProjectionDefaults.Projection.Project(ProjectCRS, MapControl.Map.CRS, feature);
        ProjectionDefaults.Projection.Project(ProjectCRS, MapControl.Map.CRS, to);
        var label = new GeometryFeature(new GeometryFactory().CreatePoint(to.ToCoordinate()).Buffer(0.001));
        label.Styles.Add(new LabelStyle
        {
            BackColor = null,
            BorderThickness = 0,
            Text = $"{Distance.Text}m\n{Bearing.Text}°",
            Font = new Font { Bold = true, Size = 12 },
            VerticalAlignment = LabelStyle.VerticalAlignmentEnum.Bottom,
            Halo = new Pen { Color = Color.Wheat, Width = 1 },
        });
        MeasurementLayer.Add(feature);
        MeasurementLayer.Add(label);
    }
    private void TurnTargetCalloutOff(CalloutStyle currentCallout = null)
    {
        foreach (var feature in TargetsLayer?.Features)
        {
            var callout = feature.Styles.Where(s => s is CalloutStyle).Cast<CalloutStyle>().FirstOrDefault();
            if (callout == currentCallout) continue;
            callout.Enabled = false;
        }
    }
    private GeometryFeature CreateTrailFeature()
    {
        if (MyTrail.Count < 2) { return null; }
        var trail = new LineString(MyTrail.Select(x => new MPoint(x.X, x.Y).ToCoordinate()).ToArray());
        return new GeometryFeature(trail);
    }
    private void StartMeasurement(MPoint point) // Map CRS -> Project Crs
    {
        ToggleTracking.IsChecked = false;
        // Un center all mobile layers when starting measurement to prevent auto panning while measuring
        MobileLayers.Values.ToList().ForEach(l => l.IsCentered = false);
        //MapControl.Map.Navigator.PanLock = true;
        //measureStart = MapControl.Map.Navigator.Viewport.ScreenToWorld(point);
        ProjectionDefaults.Projection.Project(MapControl.Map.CRS, ProjectCRS, point);
        measureStart = point;
    }
    private void StopMeasurement()
    {
        MeasurementLayer.Clear();
        //MapControl.Map.Navigator.PanLock = false;
        measureStart = null;
        MapControl.Refresh();
    }
    private void ClearMeasurements()
    {
        //measurementLayer.Clear();
        Distance.Text = "";
        Bearing.Text = "";
    }
    private void RemoveTargetFeature(IFeature feature)
    {
        if (feature is null) { return; }
        if (feature.Styles.Count(s => s.GetType() == typeof(BoatStyle)) > 0) return;
        var pointFeature = (PointFeature)feature;
        if (SelectedTargetId == (int)pointFeature["Id"])  // Nullify the SelectedTarget
        {
            SelectedTargetId = -1;
            SelectedTarget = null;
            //vm.MapSettings.SaveMapSettings();
            vm.SaveMapSettingsCommand.Execute(null);
        }
        foreach (Target target in vm.MapSettings.TargetList)
        {
            if (target.Id == (int)pointFeature["Id"])
            {
                vm.MapSettings.TargetList.Remove(target);
                //vm.MapSettings.SaveMapSettings();
                vm.SaveMapSettingsCommand.Execute(null);
                return;
            }
        }
    }
    #endregion

    #region Events
    private void Page_Loaded(object sender, RoutedEventArgs e)
    {
        LoadViewport();
        Focusable = true;
        Focus();
        vm?.MapSettings.PropertyChanged += OverlayChanged;
    }
    private void Page_Unloaded(object sender, RoutedEventArgs e)
    {
        try
        {
            vm?.MapSettings.PropertyChanged -= OverlayChanged;
            SaveMapControlState();
            SaveViewport();
            //foreach (var device in devices)
            //{
            //    device.Dispose();
            //}
            MapControl.Dispose();
            Trace.WriteLine("Disposed of MapControl");

        }
        catch (Exception)
        {
            MessageBox.Show("Failed to close map properly.");
        }
    }
    private void OverlayChanged(object sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MapViewModel.MapSettings.MapOverlay))
        {
            SetOverlayMode(vm.MapSettings.MapOverlay);
        }
    }
    private void ZoomExtent_Click(object sender, RoutedEventArgs e)
    {
        ZoomActive();
    }
    /// <summary>
    /// Adds a new target to the map and to the settings
    /// if fromMap is true then point is in Map CRS, else in Project CRS
    /// </summary>
    /// <param name="point"></param>
    /// <param name="fromMap"></param>
    private void AddNewTarget(MPoint point, bool fromMap = false)
    {
        // generate a new target id based on the max id in the list
        int id = vm.MapSettings.TargetList.Count == 0 ? 0 : vm.MapSettings.TargetList.Max(x => x.Id) + 1;
        if (fromMap)
        {
            ProjectionDefaults.Projection.Project(MapControl.Map.CRS, ProjectCRS, point);
        }
        //ProjectionDefaults.Projection.Project(MapControl.Map.CRS, ProjectCRS, point);
        MPoint wgs = new(point);
        ProjectionDefaults.Projection.Project(ProjectCRS, "EPSG:4326", wgs);
        Target target = Target.CreateTarget(point, id, wgs);
        vm.MapSettings.TargetList.Add(target);
        //vm.MapSettings.SaveMapSettings();
        vm.SaveMapSettingsCommand.Execute(null);
        var feature = Target.CreateTargetFeature(target, vm.MapSettings.TargetSettings.TargetRadius, vm.MapSettings.DegreeFormat);
        ProjectionDefaults.Projection.Project(ProjectCRS, MapControl.Map.CRS, feature);
        TargetsLayer?.Features.Add(feature);
        TargetsLayer.DataHasChanged();
        MapControl.Refresh();
    }
    // Handles all left clicks on the map depending on current map mode
    private void MapControl_Click(object sender, MapInfoEventArgs e)
    {
        if (e.WorldPosition is null)
        {
            return;
        }
        if (vm.MeasurementMode)
        {
            switch (measureStart is null)
            {
                case true:
                    StartMeasurement(e.WorldPosition);  // world pos is Map CRS
                    MeasurementLayer.Enabled = true;
                    break;
                case false:
                    StopMeasurement();
                    MeasurementLayer.Enabled = false;
                    break;
            }
        }
        if (vm.TargetMode)
        {
            AddNewTarget(e.WorldPosition, true);
        }
        if (!vm.MeasurementMode && !vm.TargetMode)
        {
            // Toggle the callout for the clicked feature, if it has a callout style
            // INFO: Add Callout layer here
            List<ILayer> calloutLayers = MobileLayers.Values.Cast<ILayer>().Prepend(TargetsLayer).ToList();
            var mapInfo = e.GetMapInfo(calloutLayers);
            var feature = mapInfo?.Feature;

            //var calloutStyle = feature?.Styles.Where(s => s is CalloutStyle).Cast<CalloutStyle>().FirstOrDefault();
            TurnTargetCalloutOff();
            if (feature?.Styles.OfType<CalloutStyle>().FirstOrDefault() is { } calloutStyle)
            {
                calloutStyle.Enabled = !calloutStyle.Enabled;
                mapInfo?.Layer?.DataHasChanged(); // To trigger a refresh of graphics.
            }
            else if (feature?.Styles.OfType<BoatLabelStyle>().FirstOrDefault() is { } boatLabelStyle)
            {
                boatLabelStyle.Enabled = !boatLabelStyle.Enabled;
                mapInfo?.Layer?.DataHasChanged(); // To trigger a refresh of graphics.
            }
            MapControl.Refresh();
        }
    }
    // Handles all right clicks on the map depending on current map mode
    private void MapControl_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (vm.TargetMode)
        {
            if (TargetsLayer?.Features is null) return;
            var screenPosition = e.GetPosition(MapControl).ToScreenPosition();
            MapInfo info = MapControl.GetMapInfo(screenPosition, [TargetsLayer]);
            // assigns the first target in the location if exists
            var feature = info.MapInfoRecords.FirstOrDefault(l => l.Layer.Name == "Targets")?.Feature;
            //MyTargets.Features.Remove(info.Feature);
            TargetsLayer.Features.Remove(feature);
            //RemoveTargetFeature(info.Feature);
            RemoveTargetFeature(feature);
            MapControl.Refresh();
        }
        if (vm.MeasurementMode) //do nothing in Ruler mode
        {
        }
        else    //Target Selection
        {
            if (TargetsLayer?.Features is null) return;
            var screenPosition = e.GetPosition(MapControl).ToScreenPosition();
            MapInfo info = MapControl.GetMapInfo(screenPosition, [TargetsLayer]);
            if (info.Feature is null || info.Feature.Styles.Any(x => x.GetType() == typeof(BoatStyle))) return;
            if (SelectedTargetId == (int)info.Feature["Id"])
            {
                // Deselect the target
                SelectedTargetId = -1;
                SelectedTarget = null;

            }
            else
            {
                SelectedTargetId = (int)info.Feature["Id"];
            }
            // Update the selection state of all target features
            foreach (var targetFeature in TargetsLayer.Features)
            {
                if ((int)targetFeature["Id"] == SelectedTargetId)
                {
                    targetFeature["IsSelected"] = true;
                    SelectedTarget = Target.CreateTargetFromTargetFeature(targetFeature);
                }
                else
                {
                    targetFeature["IsSelected"] = false;
                }
            }
            vm.MapSettings.SelectedTargetId = SelectedTargetId;
            //vm.MapSettings.SaveMapSettings();
            vm.SaveMapSettingsCommand.Execute(null);
            MapControl.Refresh();
        }
    }
    // Updating cursor position & depth (if available)
    private void MapControlOnMouseMove(object sender, MouseEventArgs e)
    {
        var screenPosition = e.GetPosition(MapControl);
        var worldPosition = MapControl.Map.Navigator.Viewport.ScreenToWorld(screenPosition.X, screenPosition.Y);    // Map CRS
        var mapPosition = worldPosition.Copy();
        ProjectionDefaults.Projection.Project(MapControl.Map.CRS, ProjectCRS, worldPosition);                        // Project CRS
        MousePosX.Text = $"{worldPosition.X:F2}";
        MousePosY.Text = $"{worldPosition.Y:F2}";
        // if on top of depth surface display depth
        List<double> depths = new();
        foreach (var surfaceLayer in MapControl.Map.Layers)
        {
            if (surfaceLayer is not null && surfaceLayer is SurfaceLayer layer)
            {
                //MousePosZ.Text = string.Empty;
                if (layer.DataSource is SurfaceProvider surfaceProvider)
                {
                    if (surfaceProvider.TryGetDepth(mapPosition.X, mapPosition.Y, out double depth))
                        depths.Add(depth);
                }
            }
        }
        // update depth from top most surface.
        if (depths.Count > 0)
        {
            MousePosZ.Text = $"{depths.Last():F2}";
        }
        else
        {
            MousePosZ.Text = string.Empty;
        }
        if (vm.MeasurementMode)
        {
            if (measureStart is not null)
            {
                double bearing = measureStart.CalcBearing(worldPosition);
                double distance = measureStart.Distance(worldPosition);

                Distance.Text = $"{distance:F2}";
                Bearing.Text = $"{bearing:F2}";
                DrawLine(worldPosition);
                MapControl.Refresh();
            }
        }
        else
        {
            ClearMeasurements();
        }
    }
    #endregion

    #region MapControls
    private void ToggleTracking_Click(object sender, RoutedEventArgs e)
    {
        // toggle tracking for the primary mobile
        MobileLayers.First().Value.IsCentered = ToggleTracking.IsChecked.Value;
        SaveMapControlState();
        // Center the map on the primary mobile's location if tracking is enabled
        if (ToggleTracking.IsChecked.Value)
        {
            MapControl.Map.Navigator.CenterOn(MobileLayers.First().Value.MyLocation);
        }
    }
    private void ToggleNoseUp_Checked(object sender, RoutedEventArgs e)
    {
        //MapControl.Map.Navigator.RotateTo(MobileLayers.First().Value.Direction);
        UpdateMobileDirection(MobileLayers.First().Value.MobileId);
        SaveMapControlState();
    }
    private void ToggleNoseUp_Unchecked(object sender, RoutedEventArgs e)
    {
        MapControl.Map.Navigator.RotateTo(0);
        SaveMapControlState();
        UpdateMobileDirection(MobileLayers.First().Value.MobileId);

    }
    private void SelectedColorChanged(object sender, RoutedPropertyChangedEventArgs<System.Windows.Media.Color?> e)
    {
        if (e.NewValue.HasValue)
        {
            MapControl.Map.BackColor = e.NewValue.Value.ToMapsuiColor();
            Rotation.Foreground = MapControl.Map.BackColor.InvertColor().ToBrush();
            SaveMapControlState();
        }
    }
    private void RotationSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        var percent = RotationSlider.Value / (RotationSlider.Maximum - RotationSlider.Minimum);
        MapControl.Map.Navigator.RotateTo(percent * 360);
        Rotation.Text = MapControl.Map.Navigator.Viewport.Rotation.ToString("F0");
        SaveMapControlState();
    }
    private void Button_ClearTrail(object sender, RoutedEventArgs e)
    {
        ClearTrail();
    }
    private void Grid_KeyDown(object sender, KeyEventArgs e)
    {
        //INFO: Add new keyboard shortcuts here
        Trace.WriteLine(e.Key);
        var vp = MapControl.Map.Navigator.Viewport;
        switch (e.Key)
        {
            // Zoom In/Out
            case Key.OemPlus:
            case Key.Add:
                MapControl.Map.Navigator.ZoomIn();
                break;
            case Key.OemMinus:
            case Key.Subtract:
                MapControl.Map.Navigator.ZoomOut();
                break;
            // Pan the map in the direction of the arrow key pressed
            case Key.Left:
            case Key.NumPad4:
                MapControl.Map.Navigator.CenterOn(vp.CenterX - vp.Resolution * 64, vp.CenterY);
                break;
            case Key.Right:
            case Key.NumPad6:
                MapControl.Map.Navigator.CenterOn(vp.CenterX + vp.Resolution * 64, vp.CenterY);
                break;
            case Key.Up:
            case Key.NumPad8:
                MapControl.Map.Navigator.CenterOn(vp.CenterX, vp.CenterY + vp.Resolution * 64);
                break;
            case Key.Down:
            case Key.NumPad2:
                MapControl.Map.Navigator.CenterOn(vp.CenterX, vp.CenterY - vp.Resolution * 64);
                break;
            // Add new target at the primary boat current location
            case Key.F5:
                AddTarget_Click(null, null);
                break;
            default:
                break;
        }
        e.Handled = true;
    }
    // Add target at the primery boat current location
    private void AddTarget_Click(object sender, RoutedEventArgs e)
    {
        AddNewTarget(MobileLayers.First().Value.MyLocation, true);
    }
    private void ToggleMeasure_Click(object sender, RoutedEventArgs e)
    {
        if (vm.MeasurementMode)
        {
            MeasurementLayer.Clear();
            measureStart = null;
            ClearMeasurements();
            MapControl.Cursor = Cursors.Cross;
        }
        else
        {
            MeasurementLayer.Clear();
            MapControl.Refresh();
            MapControl.Cursor = Cursors.Arrow;
        }
    }
    #endregion
}

