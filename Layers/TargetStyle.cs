using Mapsui;
using Mapsui.Extensions;
using Mapsui.Layers;
using Mapsui.Rendering;
using Mapsui.Rendering.Skia.SkiaStyles;
using Mapsui.Styles;
using SkiaSharp;

namespace Mapper_v1.Layers;

public class TargetStyle : BaseStyle, IStyle
{
    public new float Opacity { get; set; } = 0.5f;
    //public float Scale { get; set; }
    public double Radius { get; set; } = 5;
    public SKColor Color { get; set; }
    public SKColor SelectedColor { get; set; }
}

public class TargetRenderer : ISkiaStyleRenderer
{
    public bool Draw(SKCanvas canvas, Viewport viewport, ILayer layer, IFeature feature, IStyle style, RenderService renderCache, long iteration)
    {
        MPoint worldPoint;
        string name = feature["Name"]?.ToString() ?? string.Empty;
        //if (feature is GeometryFeature geometryFeature)
        //{
        //    worldPoint = new MPoint(geometryFeature.Geometry.InteriorPoint.X, geometryFeature.Geometry.InteriorPoint.Y);
        //}
        if (feature is PointFeature pointFeature)
        {
            worldPoint = new MPoint(pointFeature.Point.X, pointFeature.Point.Y);
        }
        else
        {
            return false;
        }

        var screenPoint = viewport.WorldToScreen(worldPoint);
        TargetStyle targetStyle = (TargetStyle)style;

        using var colored = new SKPaint { Style = SKPaintStyle.Stroke };
        using var filled = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
        if ((bool)feature["IsSelected"] == true)
        {
            colored.Color = targetStyle.SelectedColor;
            filled.Color = targetStyle.SelectedColor.WithAlpha((byte)(255 * targetStyle.Opacity));
        }
        else
        {
            colored.Color = targetStyle.Color;
            filled.Color = targetStyle.Color.WithAlpha((byte)(255 * targetStyle.Opacity));
        }
        canvas.Translate((float)screenPoint.X, (float)screenPoint.Y);
        canvas.Scale((float)(1.0 / viewport.Resolution));
        canvas.DrawCircle(0, 0, (float)targetStyle.Radius, colored);
        canvas.DrawCircle(0, 0, (float)targetStyle.Radius, filled);

        if (string.IsNullOrEmpty(name) == false)
        {
            DrawTargetName(canvas, name, targetStyle);
        }
        DrawTriangle(canvas, colored, 0.25f);
        canvas.DrawPoint(0, 0, colored);
        return true;
    }
    private static void DrawTargetName(SKCanvas canvas, string name, TargetStyle targetStyle)
    {
        SKTypeface typeface;
        SKPaint textPaint;
        SKFont font;
        SKTextBlob textBlob;
        float maxTextWidth = (float)(targetStyle.Radius * 2 * 0.75);
        float baseFontSize = 1f;
        typeface = SKTypeface.FromFamilyName(
            "Segoe UI",
            SKFontStyleWeight.Light,
            SKFontStyleWidth.Normal,
            SKFontStyleSlant.Upright);
        textPaint = new SKPaint
        {
            //Typeface = typeface,
            //TextSize = baseFontSize,
            Color = SKColors.Black,
            IsAntialias = true
        };
        var textFont = new SKFont(typeface, baseFontSize);
        float textWidth = textFont.MeasureText(name); //textPaint.MeasureText(name);
        float finalFontSize = baseFontSize;

        if (textWidth > maxTextWidth && textWidth > 0)
        {
            finalFontSize = baseFontSize * (maxTextWidth / textWidth);
        }
        //textPaint.TextSize = finalFontSize;
        textFont.Size = finalFontSize;
        SKRect tightBounds = new();
        //textPaint.MeasureText(name, ref tightBounds);
        textFont.MeasureText(name, out tightBounds);
        tightBounds.Offset(0, (float)(targetStyle.Radius / 2.0));
        font = new SKFont(typeface, finalFontSize);
        textBlob = SKTextBlob.Create(name, font, new(0, -(float)(targetStyle.Radius / 2.0)));
        float x = -tightBounds.MidX;
        float y = 0;// -tightBounds.MidY ; //-(float)(targetStyle.Radius / 2) - tightBounds.MidY * 2;
        if (textBlob != null)
        {
            canvas.DrawText(textBlob, x, y, textPaint);
        }
    }

    private static void DrawTriangle(SKCanvas canvas, SKPaint colored, float scale)
    {
        SKPoint[] triangle =
                [
            new(0f, -1f * scale),               // Top vertex
            new(0.8660254f * scale, 0.5f * scale),      // Bottom-right vertex
            new(-0.8660254f * scale, 0.5f * scale),     // Bottom-left vertex
            new(0f, -1f * scale)
                ];

        canvas.DrawPoints(SKPointMode.Polygon, triangle, colored);
    }
}


