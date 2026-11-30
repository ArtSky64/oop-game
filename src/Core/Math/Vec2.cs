using System;

namespace SubZeroProtocol.Core.Math
{
    /// <summary>
    /// Immutable-friendly 2D vector independent of any rendering/engine framework.
    /// </summary>
    public struct Vec2
    {
        public float X;
        public float Y;

        public Vec2(float x, float y)
        {
            X = x;
            Y = y;
        }

        public static Vec2 Zero { get { return new Vec2(0f, 0f); } }

        public float LengthSquared
        {
            get { return X * X + Y * Y; }
        }

        public float Length
        {
            get { return (float)System.Math.Sqrt(X * X + Y * Y); }
        }

        public Vec2 Normalized()
        {
            float len = Length;
            if (len < 1e-6f) return Zero;
            return new Vec2(X / len, Y / len);
        }

        public static float Dot(Vec2 a, Vec2 b)
        {
            return a.X * b.X + a.Y * b.Y;
        }

        public static float Distance(Vec2 a, Vec2 b)
        {
            float dx = a.X - b.X;
            float dy = a.Y - b.Y;
            return (float)System.Math.Sqrt(dx * dx + dy * dy);
        }

        public static float DistanceSquared(Vec2 a, Vec2 b)
        {
            float dx = a.X - b.X;
            float dy = a.Y - b.Y;
            return dx * dx + dy * dy;
        }

        public static Vec2 FromAngle(float radians)
        {
            return new Vec2((float)System.Math.Cos(radians), (float)System.Math.Sin(radians));
        }

        public float ToAngle()
        {
            return (float)System.Math.Atan2(Y, X);
        }

        public static Vec2 operator +(Vec2 a, Vec2 b) { return new Vec2(a.X + b.X, a.Y + b.Y); }
        public static Vec2 operator -(Vec2 a, Vec2 b) { return new Vec2(a.X - b.X, a.Y - b.Y); }
        public static Vec2 operator *(Vec2 a, float s) { return new Vec2(a.X * s, a.Y * s); }
        public static Vec2 operator *(float s, Vec2 a) { return new Vec2(a.X * s, a.Y * s); }
        public static Vec2 operator /(Vec2 a, float s) { return new Vec2(a.X / s, a.Y / s); }

        public static float NormalizeAngle(float angle)
        {
            while (angle > (float)System.Math.PI) angle -= (float)(System.Math.PI * 2.0);
            while (angle < -(float)System.Math.PI) angle += (float)(System.Math.PI * 2.0);
            return angle;
        }

        public static float AngleDifference(float a, float b)
        {
            return NormalizeAngle(a - b);
        }

        public static float Clamp(float value, float min, float max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        public static int ClampInt(int value, int min, int max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        /// <summary>
        /// Continuous swept collision check between segment [a, b] and circle (center, radius).
        /// Outputs normalized hit parameter t in [0, 1].
        /// </summary>
        public static bool SegmentIntersectsCircle(Vec2 a, Vec2 b, Vec2 center, float radius, out float hitT)
        {
            hitT = 0f;
            Vec2 d = b - a;
            float lenSq = d.LengthSquared;
            if (lenSq < 1e-6f)
            {
                return DistanceSquared(a, center) <= radius * radius;
            }

            float t = Dot(center - a, d) / lenSq;
            if (t < 0f) t = 0f;
            else if (t > 1f) t = 1f;

            Vec2 closest = a + d * t;
            if (DistanceSquared(closest, center) <= radius * radius)
            {
                hitT = t;
                return true;
            }
            return false;
        }
    }
}
