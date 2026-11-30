using System;
using SubZeroProtocol.Core.Math;

namespace SubZeroProtocol.Core.Entities
{
    /// <summary>
    /// Abstract Factory pattern for floor-specific monster spawning.
    /// </summary>
    public interface IFloorEnemyFactory
    {
        BaseEnemy CreateRoamingEnemy(Vec2 position, Random rng);
        BaseEnemy CreateEliteEnemy(Vec2 position, Random rng);
        BaseEnemy CreateSporeCyst(Vec2 position);
    }

    public class Floor1EnemyFactory : IFloorEnemyFactory
    {
        public BaseEnemy CreateRoamingEnemy(Vec2 position, Random rng)
        {
            double r = rng.NextDouble();
            if (r < 0.42) return new ShamblerEnemy(position);
            if (r < 0.65) return new CrawlerEnemy(position);
            if (r < 0.84) return new StalkerHoundEnemy(position);
            if (r < 0.94) return new ParasiteSwarmEnemy(position);
            return new MimicCrateEnemy(position);
        }

        public BaseEnemy CreateEliteEnemy(Vec2 position, Random rng)
        {
            return new AcidSpitterEnemy(position);
        }

        public BaseEnemy CreateSporeCyst(Vec2 position)
        {
            return new SporeCystEnemy(position);
        }
    }

    public class Floor2EnemyFactory : IFloorEnemyFactory
    {
        public BaseEnemy CreateRoamingEnemy(Vec2 position, Random rng)
        {
            double r = rng.NextDouble();
            if (r < 0.18) return new ShamblerEnemy(position);
            if (r < 0.34) return new StalkerHoundEnemy(position);
            if (r < 0.50) return new ParasiteSwarmEnemy(position);
            if (r < 0.68) return new AcidSpitterEnemy(position);
            if (r < 0.82) return new BloaterEnemy(position);
            if (r < 0.92) return new LurkerEnemy(position);
            return new MimicCrateEnemy(position);
        }

        public BaseEnemy CreateEliteEnemy(Vec2 position, Random rng)
        {
            double r = rng.NextDouble();
            if (r < 0.55) return new AmalgamEnemy(position);
            if (r < 0.80) return new BloaterEnemy(position);
            return new LurkerEnemy(position);
        }

        public BaseEnemy CreateSporeCyst(Vec2 position)
        {
            return new SporeCystEnemy(position);
        }
    }

    public class Floor3EnemyFactory : IFloorEnemyFactory
    {
        public BaseEnemy CreateRoamingEnemy(Vec2 position, Random rng)
        {
            double r = rng.NextDouble();
            if (r < 0.22) return new AcidSpitterEnemy(position);
            if (r < 0.44) return new LurkerEnemy(position);
            if (r < 0.62) return new BloaterEnemy(position);
            if (r < 0.78) return new ParasiteSwarmEnemy(position);
            if (r < 0.90) return new CrawlerEnemy(position);
            return new AmalgamEnemy(position);
        }

        public BaseEnemy CreateEliteEnemy(Vec2 position, Random rng)
        {
            double r = rng.NextDouble();
            if (r < 0.40) return new OverlordEnemy(position);
            if (r < 0.72) return new SirenEnemy(position);
            return new AmalgamEnemy(position);
        }

        public BaseEnemy CreateSporeCyst(Vec2 position)
        {
            return new SporeCystEnemy(position);
        }
    }

    public static class EnemyFactoryProvider
    {
        public static IFloorEnemyFactory ForFloor(int floorNumber)
        {
            if (floorNumber <= 1) return new Floor1EnemyFactory();
            if (floorNumber == 2) return new Floor2EnemyFactory();
            return new Floor3EnemyFactory();
        }
    }
}
