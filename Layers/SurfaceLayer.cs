using Mapsui;
using Mapsui.Layers;
using Mapsui.Nts;
using Mapsui.Providers;
using NetTopologySuite.Geometries;


//using NetTopologySuite.Features;
using Tinner;
using Windows.Storage.Provider;

namespace Mapper_v1.Layers;

public class SurfaceLayer : Layer
{
    public IProvider Provider;
}