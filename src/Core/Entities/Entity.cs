using SubZeroProtocol.Core.Math;

namespace SubZeroProtocol.Core.Entities
{
    public abstract class Entity
    {
        private static int _nextId = 1;

        public int Id { get; private set; }
        public Vec2 Position { get; set; }
        public float Radius { get; protected set; }
        public float FacingAngle { get; set; }
        public bool IsAlive { get; protected set; }

        protected Entity(Vec2 position, float radius)
        {
            Id = _nextId++;
            Position = position;
            Radius = radius;
            IsAlive = true;
        }
    }
}
