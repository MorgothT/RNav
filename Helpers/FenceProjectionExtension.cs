using Mapsui.Nts;
using Mapsui.Projections;
using NetTopologySuite.Geometries;

namespace Mapper_v1.Helpers;

public static class FenceProjectionExtension
{
    public static GeometryFeature ToProjectedFeature(
        this Geometry sourceGeometry,
        string fromCrs,
        string toCrs,
        bool swapLatLon = false)
    {
        // 1. Deep-clone so the ViewModel's original geometry is untouched
        var cloned = sourceGeometry.Copy();

        // 2. Swap X and Y (Lat/Lon -> Lon/Lat) if needed
        if (swapLatLon)
        {
            cloned.Apply(new SwapXYFilter());
            cloned.GeometryChanged();
        }

        // 3. Wrap in GeometryFeature and project
        var feature = new GeometryFeature(cloned);
        ProjectionDefaults.Projection.Project(fromCrs, toCrs, feature);
        feature.Geometry?.GeometryChanged();

        return feature;
    }

    private class SwapXYFilter : ICoordinateSequenceFilter
    {
        public bool Done => false;
        public bool GeometryChanged => true;

        public void Filter(CoordinateSequence seq, int i)
        {
            double x = seq.GetX(i);
            double y = seq.GetY(i);
            seq.SetX(i, y);
            seq.SetY(i, x);
        }
    }
}
