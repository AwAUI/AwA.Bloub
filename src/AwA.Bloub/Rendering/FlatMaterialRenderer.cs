using System;
using AwAUI;
using AwAUI.Graphics;

namespace AwA.Bloub.Rendering;

/// <summary>Zero-allocation antialiased vector renderer for the Flat finish (exact silhouette + projected eyes).</summary>
internal sealed class FlatMaterialRenderer
{
    private readonly PathBuilder _bodyPath = new();
    private readonly PathBuilder _eyePath = new();

    private static readonly (float Cos, float Sin)[] s_angles = BuildAngles();

    private static (float Cos, float Sin)[] BuildAngles()
    {
        var arr = new (float, float)[BloubConstants.RadialSamples];
        for (int i = 0; i < arr.Length; i++)
        {
            double a = (i / (double)BloubConstants.RadialSamples) * BloubConstants.Tau;
            arr[i] = ((float)Math.Cos(a), (float)Math.Sin(a));
        }
        return arr;
    }

    public void Draw(DrawingContext dc, Rect bounds, Frame frame, AvatarColors colors)
    {
        DrawBodyOnly(dc, bounds, frame, colors.Body);
        DrawEyesOnly(dc, bounds, frame, colors.Eyes);
    }

    public void DrawBodyOnly(DrawingContext dc, Rect bounds, Frame frame, Rgb bodyColor)
    {
        float side = MathF.Min(bounds.Width, bounds.Height);
        if (side <= 0.5f) return;

        float scale = side / (float)BloubConstants.ViewExtent;
        float cx = bounds.X + bounds.Width * 0.5f;
        float cy = bounds.Y + bounds.Height * 0.5f;

        var tr = frame.Transform;
        float tx = (float)tr.X;
        float ty = (float)tr.Y;
        float sx = (float)tr.ScaleX;
        float sy = (float)tr.ScaleY;
        float cos = (float)Math.Cos(tr.Roll);
        float sin = (float)Math.Sin(tr.Roll);
        float m00 = cos * sx * scale;
        float m10 = sin * sx * scale;
        float m01 = -sin * sy * scale;
        float m11 = cos * sy * scale;
        float ox = cx + tx * scale;
        float oy = cy + ty * scale;

        var radii = frame.Body.Radii;
        _bodyPath.Clear();
        for (int i = 0; i < radii.Length; i++)
        {
            float r = (float)radii[i];
            var (ac, as_) = s_angles[i];
            float bx = r * ac;
            float by = r * as_;
            float x = ox + m00 * bx + m01 * by;
            float y = oy + m10 * bx + m11 * by;
            if (i == 0) _bodyPath.MoveTo(x, y);
            else _bodyPath.LineTo(x, y);
        }
        _bodyPath.Close();

        dc.FillPath(_bodyPath.ToPath(), new Color(bodyColor.Rf, bodyColor.Gf, bodyColor.Bf, 1f));
    }

    public void DrawEyesOnly(DrawingContext dc, Rect bounds, Frame frame, Rgb eyeColor, float scaleMultiplier = 1f)
    {
        var eyes = frame.Eyes;
        if (eyes.Count == 0) return;

        float side = MathF.Min(bounds.Width, bounds.Height);
        if (side <= 0.5f) return;

        float scale = side / (float)BloubConstants.ViewExtent;
        float cx = bounds.X + bounds.Width * 0.5f;
        float cy = bounds.Y + bounds.Height * 0.5f;

        var tr = frame.Transform;
        float tx = (float)tr.X;
        float ty = (float)tr.Y;
        float sx = (float)tr.ScaleX * scaleMultiplier;
        float sy = (float)tr.ScaleY * scaleMultiplier;
        float cos = (float)Math.Cos(tr.Roll);
        float sin = (float)Math.Sin(tr.Roll);
        float m00 = cos * sx * scale;
        float m10 = sin * sx * scale;
        float m01 = -sin * sy * scale;
        float m11 = cos * sy * scale;
        float ox = cx + tx * scale;
        float oy = cy + ty * scale;

        var color = new Color(eyeColor.Rf, eyeColor.Gf, eyeColor.Bf, 1f);
        _eyePath.Clear();
        bool any = false;
        for (int e = 0; e < eyes.Count; e++)
        {
            var pts = eyes[e].Points;
            if (pts.Count < 3) continue;
            for (int i = 0; i < pts.Count; i++)
            {
                float bx = (float)pts[i].X;
                float by = (float)pts[i].Y;
                float x = ox + m00 * bx + m01 * by;
                float y = oy + m10 * bx + m11 * by;
                if (i == 0) _eyePath.MoveTo(x, y);
                else _eyePath.LineTo(x, y);
            }
            _eyePath.Close();
            any = true;
        }
        if (any)
        {
            dc.FillPath(_eyePath.ToPath(), color);
        }
    }
}
