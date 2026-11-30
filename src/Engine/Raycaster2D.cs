using SubZeroProtocol.Core.Math;
using SubZeroProtocol.Core.World;

namespace SubZeroProtocol.Engine
{
    public static class Raycaster2D
    {
        /// <summary>
        /// Single-pass zero-allocation raycast filling a reusable buffer of world-space cone vertices.
        /// </summary>
        public static int BuildFlashlightConeWorld(FloorMap map, Vec2 origin, float facingAngle, float halfAngle, float maxDist, Vec2[] buffer)
        {
            int rayCount = buffer.Length - 2;
            buffer[0] = origin;

            for (int i = 0; i <= rayCount; i++)
            {
                float t = (float)i / rayCount;
                float a = facingAngle - halfAngle + (halfAngle * 2f) * t;
                float dist = map.Raycast(origin, a, maxDist, true);
                buffer[i + 1] = origin + Vec2.FromAngle(a) * dist;
            }
            return buffer.Length;
        }
    }
}
