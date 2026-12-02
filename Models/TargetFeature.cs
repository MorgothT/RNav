using Mapsui;
using Mapsui.Layers;

namespace Mapper_v1.Models;
// NOT USED YET
public class TargetFeature : PointFeature, IFeature, IDisposable
{
    public int Id { get; set; }
    public string Name { get; set; }

    public TargetFeature(int id, string name, MPoint point) : base(point)
    {
        Id = id;
        Name = name;
    }
}

