using SubZeroProtocol.Core.Math;

namespace SubZeroProtocol.Core.Interfaces
{
    /// <summary>
    /// Observer subscriber contract for objects reacting to acoustic impulses (enemies, spore cysts).
    /// </summary>
    public interface INoiseListener
    {
        Vec2 Position { get; }
        float HearingMultiplier { get; }
        void OnNoiseHeard(Vec2 origin, float radius, float loudness, bool isQuietStep);
    }
}
