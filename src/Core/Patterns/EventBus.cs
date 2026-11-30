using System;
using System.Collections.Generic;
using SubZeroProtocol.Core.Interfaces;
using SubZeroProtocol.Core.Math;

namespace SubZeroProtocol.Core.Patterns
{
    public enum NoiseCategory
    {
        Footstep,
        Splash,
        Gunshot,
        Explosion,
        DoorBreak,
        ElevatorMotor,
        SirenShriek,
        EnemyStep
    }

    public struct NoiseEvent
    {
        public Vec2 Origin;
        public float Radius;
        public float Loudness;
        public bool IsQuietStep;
        public bool FromPlayer;
        public NoiseCategory Category;

        public NoiseEvent(Vec2 origin, float radius, float loudness, bool isQuietStep, bool fromPlayer, NoiseCategory category)
        {
            Origin = origin;
            Radius = radius;
            Loudness = loudness;
            IsQuietStep = isQuietStep;
            FromPlayer = fromPlayer;
            Category = category;
        }
    }

    public struct HudMessageEvent
    {
        public string Text;
        public float Duration;
        public bool IsAlert;

        public HudMessageEvent(string text, float duration, bool isAlert)
        {
            Text = text;
            Duration = duration;
            IsAlert = isAlert;
        }
    }

    public struct SoundEffectEvent
    {
        public string EffectName;
        public float Volume;

        public SoundEffectEvent(string effectName, float volume)
        {
            EffectName = effectName;
            Volume = volume;
        }
    }

    /// <summary>
    /// Observer pattern implementation: decouples sound emitters, PDC radar, HUD alerts,
    /// audio playback, and noise-reactive enemies.
    /// </summary>
    public class GameEventBus
    {
        private readonly List<INoiseListener> _noiseListeners = new List<INoiseListener>();
        private readonly Dictionary<Type, List<Delegate>> _subscribers = new Dictionary<Type, List<Delegate>>();

        public void Subscribe<TEvent>(Action<TEvent> handler)
        {
            if (handler == null) return;
            Type key = typeof(TEvent);
            List<Delegate> list;
            if (!_subscribers.TryGetValue(key, out list))
            {
                list = new List<Delegate>();
                _subscribers[key] = list;
            }
            if (!list.Contains(handler))
                list.Add(handler);
        }

        public void Unsubscribe<TEvent>(Action<TEvent> handler)
        {
            if (handler == null) return;
            List<Delegate> list;
            if (_subscribers.TryGetValue(typeof(TEvent), out list))
                list.Remove(handler);
        }

        public void Publish<TEvent>(TEvent evt)
        {
            List<Delegate> list;
            if (!_subscribers.TryGetValue(typeof(TEvent), out list)) return;

            // Iterate over a snapshot so handlers can safely subscribe/unsubscribe
            Delegate[] snapshot = list.ToArray();
            for (int i = 0; i < snapshot.Length; i++)
            {
                Action<TEvent> action = snapshot[i] as Action<TEvent>;
                if (action != null) action(evt);
            }
        }

        public void RegisterNoiseListener(INoiseListener listener)
        {
            if (listener != null && !_noiseListeners.Contains(listener))
                _noiseListeners.Add(listener);
        }

        public void UnregisterNoiseListener(INoiseListener listener)
        {
            _noiseListeners.Remove(listener);
        }

        public void ClearNoiseListeners()
        {
            _noiseListeners.Clear();
        }

        public int NoiseListenerCount { get { return _noiseListeners.Count; } }

        public void EmitNoise(NoiseEvent noise, Func<Vec2, Vec2, int> wallAttenuationCount)
        {
            Publish(noise);

            if (!noise.FromPlayer) return;

            INoiseListener[] snapshot = _noiseListeners.ToArray();
            for (int i = 0; i < snapshot.Length; i++)
            {
                INoiseListener listener = snapshot[i];
                float dist = Vec2.Distance(noise.Origin, listener.Position);
                int wallsBetween = wallAttenuationCount != null ? wallAttenuationCount(noise.Origin, listener.Position) : 0;
                // Each wall dampens sound propagation by 28%
                float attenuation = 1.0f;
                for (int w = 0; w < wallsBetween; w++) attenuation *= 0.72f;

                float effectiveRadius = noise.Radius * listener.HearingMultiplier * attenuation;
                if (dist <= effectiveRadius)
                {
                    listener.OnNoiseHeard(noise.Origin, effectiveRadius, noise.Loudness * attenuation, noise.IsQuietStep);
                }
            }
        }
    }
}
