using NetTopologySuite.Geometries;
using System.IO;

namespace Mapper_v1.Models
{
    internal static class Fence
    {


        /// <summary>
        /// Read CSV with XY coordinates that represent a closed loop
        /// </summary>
        /// <param name="fencePath"></param>
        /// <returns>An array of coordinates representing the polygon, or null if parsing fails</returns>
        public static Coordinate[]? ParsePolygon(string fencePath)
        {
            try
            {
                using (var reader = new StreamReader(fencePath))
                {
                    var coordinates = new List<Coordinate>();
                    while (!reader.EndOfStream)
                    {
                        var line = reader.ReadLine();
                        if (line != null)
                        {
                            var values = line.Split(',');
                            if (values.Length >= 2 &&
                                double.TryParse(values[0], out double x) &&
                                double.TryParse(values[1], out double y))
                            {
                                coordinates.Add(new Coordinate(x, y));
                            }
                        }
                    }
                    // Ensure the polygon is closed by adding the first coordinate at the end if it's not already there
                    if (coordinates.Count > 0 && !coordinates[0].Equals2D(coordinates[^1]))
                    {
                        coordinates.Add(coordinates[0]);
                    }
                    return coordinates.ToArray();
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        internal static Polygon LoadFromFile(string fencePath)
        {
            var coordinates = ParsePolygon(fencePath);
            if (coordinates == null)
            {
                return null;
                //throw new InvalidOperationException("Failed to parse fence coordinates.");
            }
            var linearRing = new LinearRing(coordinates);
            return new Polygon(linearRing) { UserData = Path.GetFileName(fencePath) };
        }
    }
}
