using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using Mapper_v1.Core.Projections;
using Mapsui;
using Mapsui.Layers;
using Mapsui.Projections;
using Mapsui.Providers;
using Mapsui.Styles;
using SkiaSharp;

namespace Mapper_v1.Providers;

public class SurfaceProvider : IProvider
{
    private readonly int _width;
    private readonly int _height;
    private readonly double _minX, _maxX, _minY, _maxY, _spanX, _spanY;
    private readonly double[] _depths;
    private readonly RasterFeature _feature;
    private readonly MRect _extent;

    public string CRS { get; set; } = "EPSG:3857";

    public SurfaceProvider(string xyzFilePath,
                            string sourceCrs,
                            double gridSpacingMeters,
                            int isElevation = 0,
                            IProjection projection = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(gridSpacingMeters);

        projection ??= new WktProjections();

        var points = new List<(double X, double Y, double Z)>();
        double minX = double.MaxValue, maxX = double.MinValue;
        double minY = double.MaxValue, maxY = double.MinValue;
        double minZ = double.MaxValue, maxZ = double.MinValue;
        double mercatorScale = 1.0;
        bool scaleComputed = false;

        foreach (var line in File.ReadLines(xyzFilePath))
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            var parts = line.Split(new[] { ' ', '\t', ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3) continue;

            if (double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double x) &&
                double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double y) &&
                double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double z))
            {
                var (px, py) = projection.Project(sourceCrs, "EPSG:3857", x, y);

                if (!scaleComputed)
                {
                    // Convert 1m in source CRS to EPSG:3857 units at this location
                    var (px2, py2) = projection.Project(sourceCrs, "EPSG:3857", x + 1.0, y);
                    mercatorScale = Math.Sqrt((px2 - px) * (px2 - px) + (py2 - py) * (py2 - py));
                    if (mercatorScale <= 0) mercatorScale = 1.0;
                    scaleComputed = true;
                }

                points.Add((px, py, z));
                if (px < minX) minX = px;
                if (px > maxX) maxX = px;
                if (py < minY) minY = py;
                if (py > maxY) maxY = py;
                if (z < minZ) minZ = z;
                if (z > maxZ) maxZ = z;
            }
        }

        double cellSize = gridSpacingMeters * mercatorScale;
        double halfCell = cellSize * 0.5;
        minX -= halfCell; maxX += halfCell;
        minY -= halfCell; maxY += halfCell;

        double spanX = maxX - minX;
        double spanY = maxY - minY;

        // Cap max dimension at 4096px to protect memory if spacing is very small
        const int maxDim = 4096;
        int width = Math.Max(2, (int)Math.Ceiling(spanX / cellSize));
        int height = Math.Max(2, (int)Math.Ceiling(spanY / cellSize));
        if (width > maxDim || height > maxDim)
        {
            double ratio = Math.Min((double)maxDim / width, (double)maxDim / height);
            width = Math.Max(2, (int)Math.Round(width * ratio));
            height = Math.Max(2, (int)Math.Round(height * ratio));
        }

        int total = width * height;
        var zSum = new double[total];
        var counts = new int[total];

        // 1. Bin all projected points into cells
        foreach (var (px, py, z) in points)
        {
            int col = (int)((px - minX) / spanX * width);
            int row = (int)((maxY - py) / spanY * height);
            if (col < 0) col = 0; else if (col >= width) col = width - 1;
            if (row < 0) row = 0; else if (row >= height) row = height - 1;

            int idx = row * width + col;
            zSum[idx] += z;
            counts[idx]++;
        }
        _width = width;
        _height = height;
        _minX = minX; _maxX = maxX; _spanX = spanX;
        _minY = minY; _maxY = maxY; _spanY = spanY;
        _depths = new double[total];
        Array.Fill(_depths, double.NaN); // or a simple for-loop on .NET Framework

                                         // 2. Build pixel buffer (filling 1-pixel rotation gaps, keeping real holes transparent)
        var pixels = new uint[total];
            for (int row = 0; row < height; row++)
            {
                for (int col = 0; col < width; col++)
                {
                    int idx = row * width + col;
                    double z;

                    if (counts[idx] > 0)
                    {
                        z = zSum[idx] / counts[idx];
                    }
                    else
                    {
                        // Only fill if surrounded on >= 3 sides (closes rotation seams, preserves real holes)
                        int nCount = 0;
                        double nSum = 0;

                        if (col > 0 && counts[idx - 1] > 0) { nSum += zSum[idx - 1] / counts[idx - 1]; nCount++; }
                        if (col < width - 1 && counts[idx + 1] > 0) { nSum += zSum[idx + 1] / counts[idx + 1]; nCount++; }
                        if (row > 0 && counts[idx - width] > 0) { nSum += zSum[idx - width] / counts[idx - width]; nCount++; }
                        if (row < height - 1 && counts[idx + width] > 0) { nSum += zSum[idx + width] / counts[idx + width]; nCount++; }

                        if (nCount < 3) continue; // Remains 0 (transparent)
                        z = nSum / nCount;
                    }
                _depths[idx] = z;
                pixels[idx] = DepthToPremulRgba(z, minZ, maxZ, isElevation == 1);
                }
            }

            using var bitmap = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
            Marshal.Copy(MemoryMarshal.AsBytes(pixels.AsSpan()).ToArray(), 0, bitmap.GetPixels(), pixels.Length * 4);

            using var image = SKImage.FromBitmap(bitmap);
            using var encoded = image.Encode(SKEncodedImageFormat.Png, 100);

            _extent = new MRect(minX, minY, maxX, maxY);
            _feature = new RasterFeature(new MRaster(encoded.ToArray(), _extent))
            {
                Styles = { new RasterStyle() }
            };
        }

        public MRect GetExtent() => _extent;

        public Task<IEnumerable<IFeature>> GetFeaturesAsync(FetchInfo fetchInfo)
        {
            if (fetchInfo.Extent.Intersects(_extent))
                return Task.FromResult<IEnumerable<IFeature>>(new[] { _feature });

            return Task.FromResult<IEnumerable<IFeature>>(Array.Empty<IFeature>());
        }

        private static uint DepthToPremulRgba(double z, double minZ, double maxZ, bool inverse)
        {
            double t = maxZ > minZ ? (z - minZ) / (maxZ - minZ) : 0.0;
            t = Math.Max(0.0, Math.Min(1.0, t));
            if (inverse) 
                t = 1 - t;
            var c = SKColor.FromHsv((float)(t * 300.0), 100f, 100f, 255);

            // Premultiply RGB by alpha (220/255) for SKColorType.Rgba8888 + SKAlphaType.Premul
            byte r = (byte)(c.Red * c.Alpha / 255);
            byte g = (byte)(c.Green * c.Alpha / 255);
            byte b = (byte)(c.Blue * c.Alpha / 255);

            return (uint)(r | (g << 8) | (b << 16) | (c.Alpha << 24));
        }
    public bool TryGetDepth(double mapX, double mapY, out double depth)
    {
        depth = double.NaN;

        if (mapX < _minX || mapX >= _maxX || mapY <= _minY || mapY > _maxY)
            return false;

        int col = (int)((mapX - _minX) / _spanX * _width);
        int row = (int)((_maxY - mapY) / _spanY * _height);

        if (col < 0 || col >= _width || row < 0 || row >= _height)
            return false;

        depth = _depths[row * _width + col];
        return !double.IsNaN(depth);
    }
}
    //public class SurfaceProvider : IProvider
    //{
    //    private readonly RasterFeature _feature;
    //    private readonly MRect _extent;

    //    public string CRS { get; set; } = "EPSG:3857";

    //    public SurfaceProvider(string xyzFilePath, string sourceCrs, IProjection projection = null)
    //    {
    //        projection ??= new WktProjections();

    //        var points = new List<(double X, double Y, double Z)>();
    //        var xs = new SortedSet<double>();
    //        var ys = new SortedSet<double>();

    //        double minZ = double.MaxValue, maxZ = double.MinValue;

    //        foreach (var line in File.ReadLines(xyzFilePath))
    //        {
    //            if (string.IsNullOrWhiteSpace(line)) continue;
    //            var parts = line.Split(new[] { ' ', '\t', ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
    //            if (parts.Length < 3) continue;

    //            if (double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double x) &&
    //                double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double y) &&
    //                double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double z))
    //            {
    //                points.Add((x, y, z));
    //                xs.Add(x);
    //                ys.Add(y);
    //                if (z < minZ) minZ = z;
    //                if (z > maxZ) maxZ = z;
    //            }
    //        }

    //        double srcMinX = xs.Min, srcMaxX = xs.Max;
    //        double srcMinY = ys.Min, srcMaxY = ys.Max;
    //        double srcDx = FindGridStep(xs);
    //        double srcDy = FindGridStep(ys);

    //        int srcCols = (int)Math.Round((srcMaxX - srcMinX) / srcDx) + 1;
    //        int srcRows = (int)Math.Round((srcMaxY - srcMinY) / srcDy) + 1;

    //        // Initialize all cells to NaN so omitted (x, y) points remain transparent holes
    //        var grid = new double[srcRows, srcCols];
    //        for (int r = 0; r < srcRows; r++)
    //            for (int c = 0; c < srcCols; c++)
    //                grid[r, c] = double.NaN;

    //        foreach (var (x, y, z) in points)
    //        {
    //            int c = (int)Math.Round((x - srcMinX) / srcDx);
    //            int r = (int)Math.Round((y - srcMinY) / srcDy);
    //            if (r >= 0 && r < srcRows && c >= 0 && c < srcCols)
    //                grid[r, c] = z;
    //        }

    //        // Project the 4 corners (expanded by half a cell) to get the EPSG:3857 bounding box
    //        double halfX = srcDx * 0.5, halfY = srcDy * 0.5;
    //        var corners = new[]
    //        {
    //            projection.Project(sourceCrs, "EPSG:3857", srcMinX - halfX, srcMinY - halfY),
    //            projection.Project(sourceCrs, "EPSG:3857", srcMaxX + halfX, srcMinY - halfY),
    //            projection.Project(sourceCrs, "EPSG:3857", srcMinX - halfX, srcMaxY + halfY),
    //            projection.Project(sourceCrs, "EPSG:3857", srcMaxX + halfX, srcMaxY + halfY)
    //        };

    //        double outMinX = double.MaxValue, outMaxX = double.MinValue;
    //        double outMinY = double.MaxValue, outMaxY = double.MinValue;
    //        foreach (var (cx, cy) in corners)
    //        {
    //            if (cx < outMinX) outMinX = cx;
    //            if (cx > outMaxX) outMaxX = cx;
    //            if (cy < outMinY) outMinY = cy;
    //            if (cy > outMaxY) outMaxY = cy;
    //        }

    //        double spanX = outMaxX - outMinX;
    //        double spanY = outMaxY - outMinY;
    //        int maxDim = Math.Min(2048, Math.Max(srcCols, srcRows));
    //        int width = spanX >= spanY ? maxDim : Math.Max(2, (int)Math.Round(maxDim * (spanX / spanY)));
    //        int height = spanY >= spanX ? maxDim : Math.Max(2, (int)Math.Round(maxDim * (spanY / spanX)));

    //        using var bitmap = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
    //        bitmap.Erase(SKColors.Transparent);

    //        // Inverse resample: every output pixel checks the exact source grid cell
    //        for (int row = 0; row < height; row++)
    //        {
    //            double py = outMaxY - ((row + 0.5) / height) * spanY;
    //            for (int col = 0; col < width; col++)
    //            {
    //                double px = outMinX + ((col + 0.5) / width) * spanX;
    //                var (sx, sy) = projection.Project("EPSG:3857", sourceCrs, px, py);

    //                int sc = (int)Math.Round((sx - srcMinX) / srcDx);
    //                int sr = (int)Math.Round((sy - srcMinY) / srcDy);

    //                if (sr >= 0 && sr < srcRows && sc >= 0 && sc < srcCols)
    //                {
    //                    double z = grid[sr, sc];
    //                    if (!double.IsNaN(z))
    //                    {
    //                        bitmap.SetPixel(col, row, DepthToColor(z, minZ, maxZ));
    //                    }
    //                }
    //            }
    //        }

    //        using var image = SKImage.FromBitmap(bitmap);
    //        using var encoded = image.Encode(SKEncodedImageFormat.Png, 100);

    //        _extent = new MRect(outMinX, outMinY, outMaxX, outMaxY);
    //        _feature = new RasterFeature(new MRaster(encoded.ToArray(), _extent))
    //        {
    //            Styles = { new RasterStyle() }
    //        };
    //        //var projectedPoints = new List<(double X, double Y, double Z)>();
    //        //double minX = double.MaxValue, maxX = double.MinValue;
    //        //double minY = double.MaxValue, maxY = double.MinValue;
    //        //double minZ = double.MaxValue, maxZ = double.MinValue;

    //        //foreach (var line in File.ReadLines(xyzFilePath))
    //        //{
    //        //    if (string.IsNullOrWhiteSpace(line)) continue;
    //        //    var parts = line.Split(new[] { ' ', '\t', ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
    //        //    if (parts.Length < 3) continue;

    //        //    if (double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double x) &&
    //        //        double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double y) &&
    //        //        double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double z))
    //        //    {
    //        //        // Project each point into EPSG:3857 before rasterizing
    //        //        var (px, py) = projection.Project(sourceCrs, "EPSG:3857", x, y);

    //        //        projectedPoints.Add((px, py, z));
    //        //        if (px < minX) minX = px;
    //        //        if (px > maxX) maxX = px;
    //        //        if (py < minY) minY = py;
    //        //        if (py > maxY) maxY = py;
    //        //        if (z < minZ) minZ = z;
    //        //        if (z > maxZ) maxZ = z;
    //        //    }
    //        //}

    //        //// Choose output bitmap resolution (e.g., based on grid count or max 2048px)
    //        //int gridSide = Math.Max(2, (int)Math.Ceiling(Math.Sqrt(projectedPoints.Count)));
    //        //int width = Math.Min(2048, gridSide);
    //        //int height = Math.Min(2048, gridSide);

    //        //using var bitmap = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
    //        //bitmap.Erase(SKColors.Transparent);

    //        //double dx = (maxX - minX) / (width - 1);
    //        //double dy = (maxY - minY) / (height - 1);

    //        //foreach (var (px, py, z) in projectedPoints)
    //        //{
    //        //    int col = (int)Math.Round((px - minX) / dx);
    //        //    int row = (int)Math.Round((maxY - py) / dy);
    //        //    if (col >= 0 && col < width && row >= 0 && row < height)
    //        //    {
    //        //        bitmap.SetPixel(col, row, DepthToColor(z, minZ, maxZ));
    //        //    }
    //        //}

    //        //using var image = SKImage.FromBitmap(bitmap);
    //        //using var encoded = image.Encode(SKEncodedImageFormat.Png, 100);

    //        //_extent = new MRect(minX - dx / 2.0, minY - dy / 2.0, maxX + dx / 2.0, maxY + dy / 2.0);
    //        //_feature = new RasterFeature(new MRaster(encoded.ToArray(), _extent))
    //        //{
    //        //    Styles = { new RasterStyle() }
    //        //};
    //    }

    //    public MRect GetExtent() => _extent;

    //    public Task<IEnumerable<IFeature>> GetFeaturesAsync(FetchInfo fetchInfo)
    //    {
    //        if (fetchInfo.Extent.Intersects(_extent))
    //        {
    //            return Task.FromResult<IEnumerable<IFeature>>(new[] { _feature });
    //        }

    //        return Task.FromResult<IEnumerable<IFeature>>(Array.Empty<IFeature>());
    //    }

    //    private static double FindGridStep(SortedSet<double> sortedValues)
    //    {
    //        double minStep = double.MaxValue;
    //        double prev = double.NaN;

    //        foreach (double val in sortedValues)
    //        {
    //            if (!double.IsNaN(prev))
    //            {
    //                double diff = val - prev;
    //                if (diff > 1e-9 && diff < minStep)
    //                    minStep = diff;
    //            }
    //            prev = val;
    //        }

    //        return minStep < double.MaxValue ? minStep : 1.0;
    //    }

    //    private static SKColor DepthToColor(double z, double minZ, double maxZ)
    //    {
    //        double t = maxZ > minZ ? (z - minZ) / (maxZ - minZ) : 0.0;
    //        t = Math.Max(0.0, Math.Min(1.0, t));
    //        // Maps minZ -> 0° (Red) and maxZ -> 300° (Magenta)
    //        float hue = (float)(t * 300.0);
    //        // SKColor.FromHsv expects hue: 0-360, saturation: 0-100, value: 0-100, alpha: 0-255
    //        return SKColor.FromHsv(hue, 100f, 100f, 220);
    //    }
    //}


