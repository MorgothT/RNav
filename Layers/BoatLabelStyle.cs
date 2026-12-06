using Mapper_v1.Converters;
using Mapper_v1.Helpers;
using Mapper_v1.Models;
using Mapsui;
using Mapsui.Extensions;
using Mapsui.Layers;
using Mapsui.Manipulations;
using Mapsui.Projections;
using Mapsui.Rendering;
using Mapsui.Rendering.Skia.SkiaStyles;
using Mapsui.Styles;
using SkiaSharp;
using SkiaSharp.Views.WPF;

namespace Mapper_v1.Layers
{
    public class BoatLabelStyle : LabelStyle, IStyle
    {
        public float LineLength { get; set; } = 50f;
        public float LineWidth { get; set; } = 1f;
        public float LineAngle { get; set; } = 135f;
        public Color LineColor { get; set; } = Color.Black;
        public BoatLabelStyle(BoatShape boat)
        {
            // Set the label style properties
            Enabled = false;
            Font = new Font { Size = 14, Bold = true };
            ForeColor = boat.OutlineColor.ToMapsuiColor();
            Halo = new Pen()
            {
                Color = boat.FillColor.WithAlpha(128).ToMapsuiColor(),
                Width = 1f,
            };
            var size = Math.Max(boat.Extent.Width, boat.Extent.Height);
            Offset = new Offset(-size, size);
            //CollisionDetection = true;
            CollisionDetection = false;
        }
        public BoatLabelStyle()
        {
            // Set the label style properties
            Enabled = false;
            Font = new Font { Size = 12, Bold = true };
            ForeColor = Color.Black;
            Offset = new Offset(0, 0);
            //CollisionDetection = true;
            CollisionDetection = false;
        }
    }

    public class BoatLabelRenderer : ISkiaStyleRenderer
    {
        public bool Draw(SKCanvas canvas, Viewport viewport, ILayer layer, IFeature feature, IStyle style, RenderService renderService, long iteration)
        {
            if (style is not BoatLabelStyle boatLabelStyle || !boatLabelStyle.Enabled)
                return false;
            if (string.IsNullOrWhiteSpace(boatLabelStyle.GetLabelText(feature)) || feature.Extent == null)
                return false;
            if (layer is not BoatShapeLayer boatLayer)
                return false;
            //REDO: shape rotation calc

            MPoint offset = new MPoint(5, 5);
            MPoint worldPoint = feature.Extent.Centroid;
            ScreenPosition screenPoint = viewport.WorldToScreen(worldPoint);
            SKPoint centerPoint = new SKPoint((float)(screenPoint.X), (float)(screenPoint.Y));
            //float pixelRadius = Math.Max(labelStyle.MinPixelRadius,
            //(float)(labelStyle.ClearRadiusMapUnits / viewport.Resolution));

            var latRad = SphericalMercator.ToLonLat(worldPoint).Y * Math.PI / 180;
            float scale = (float)(1 / (viewport.Resolution * Math.Cos(latRad)));
            float pixelRadius = (float)(boatLayer.MaxShapeDist * scale);

            double angleRad = boatLabelStyle.LineAngle * Math.PI / 180.0;
            double cos = Math.Cos(angleRad);
            double sin = Math.Sin(angleRad);

            var startPoint = new SKPoint(
                (float)(centerPoint.X + cos * pixelRadius),
                (float)(centerPoint.Y + sin * pixelRadius)
            );

            //double angleRad = boatLabelStyle.LineAngle * Math.PI / 180;
            float endX = (float)(startPoint.X + boatLabelStyle.LineLength * Math.Cos(angleRad));
            float endY = (float)(startPoint.Y + boatLabelStyle.LineLength * Math.Sin(angleRad));

            using var linePaint = new SKPaint
            {
                Color = boatLabelStyle.LineColor.ToSKColor(),
                StrokeWidth = boatLabelStyle.LineWidth,
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeCap = SKStrokeCap.Round
            };
            canvas.DrawLine(startPoint.X, startPoint.Y, endX, endY, linePaint);

            var typeface = SKTypeface.FromFamilyName(
                boatLabelStyle.Font.FontFamily ?? "Arial",
                boatLabelStyle.Font.Bold ? SKFontStyleWeight.Bold : SKFontStyleWeight.Normal,
                SKFontStyleWidth.Normal,
                boatLabelStyle.Font.Italic ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright);

            using var skFont = new SKFont(typeface, (float)boatLabelStyle.Font.Size);
            // Measure text to align cleanly at the end of the line (left or right depending on angle)
            float textWidth = skFont.MeasureText(boatLabelStyle.GetLabelText(feature));
            bool pointingLeft = Math.Cos(angleRad) < 0;
            float textX = pointingLeft ? endX - textWidth - 4f : endX + 4f;
            float textY = endY + (float)(boatLabelStyle.Font.Size * 0.35f);

            if (boatLabelStyle.Halo != null && boatLabelStyle.Halo.Width > 0)
            {
                using var haloPaint = new SKPaint
                {
                    Color = boatLabelStyle.Halo.Color.ToSKColor(),
                    StrokeWidth = (float)boatLabelStyle.Halo.Width * 2f,
                    Style = SKPaintStyle.Stroke,
                    StrokeJoin = SKStrokeJoin.Round,
                    IsAntialias = true
                };
                canvas.DrawText(boatLabelStyle.GetLabelText(feature), textX, textY, SKTextAlign.Left, skFont, haloPaint);
            }

            using var textPaint = new SKPaint
            {
                //Color = boatShape.FillColor.ToSKColor(),
                Color = boatLabelStyle.ForeColor.ToSKColor(),
                Style = SKPaintStyle.Fill,
                IsAntialias = true
            };
            canvas.DrawText(boatLabelStyle.GetLabelText(feature), textX, textY, SKTextAlign.Left, skFont, textPaint);
            return true;
        }
    }
}
