using System.Drawing;
using System.Drawing.Drawing2D;
using SubZeroProtocol.Core.Math;

namespace SubZeroProtocol.Engine
{
    /// <summary>
    /// Project Zomboid-style 2.5D isometric projection math and vector UI geometry helpers.
    /// </summary>
    public static class IsoProjection
    {
        public const float IsoX = 0.86f;
        public const float IsoY = 0.45f;

        public static PointF WorldToIso(Vec2 w)
        {
            return new PointF((w.X - w.Y) * IsoX, (w.X + w.Y) * IsoY);
        }

        public static PointF WorldToScreen(Vec2 w, Vec2 camWorld, int viewW, int viewH)
        {
            float camIx = (camWorld.X - camWorld.Y) * IsoX;
            float camIy = (camWorld.X + camWorld.Y) * IsoY;
            float ix = (w.X - w.Y) * IsoX;
            float iy = (w.X + w.Y) * IsoY;
            return new PointF(viewW * 0.5f + (ix - camIx), viewH * 0.5f + (iy - camIy));
        }

        public static Vec2 ScreenToWorld(float sx, float sy, Vec2 camWorld, int viewW, int viewH)
        {
            float camIx = (camWorld.X - camWorld.Y) * IsoX;
            float camIy = (camWorld.X + camWorld.Y) * IsoY;
            float ix = (sx - viewW * 0.5f) + camIx;
            float iy = (sy - viewH * 0.5f) + camIy;

            float a = ix / IsoX; // wx - wy
            float b = iy / IsoY; // wx + wy
            return new Vec2((a + b) * 0.5f, (b - a) * 0.5f);
        }

        public static GraphicsPath CreateRoundedRect(RectangleF rect, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float d = radius * 2f;
            if (d > rect.Width) d = rect.Width;
            if (d > rect.Height) d = rect.Height;
            if (d <= 0.5f)
            {
                path.AddRectangle(rect);
                return path;
            }
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
