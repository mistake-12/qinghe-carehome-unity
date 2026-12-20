using System;

namespace QingHeCareHome.Core
{
    public abstract class LocalPlaybackSource : ISimulationDataSource
    {
        private double remainder;
        public TraceMetadataDto Metadata { get; protected set; }
        public SimulationFrameDto CurrentFrame { get; protected set; }
        public bool IsPlaying { get; private set; }
        public float Speed { get; private set; } = 1;
        public event Action<TraceMetadataDto> MetadataChanged;
        public event Action<SimulationFrameDto> FrameUpdated;

        protected void PublishMetadata() => MetadataChanged?.Invoke(Metadata);
        protected void Publish(SimulationFrameDto frame)
        {
            CurrentFrame = frame;
            FrameUpdated?.Invoke(frame);
        }

        public void Play() { IsPlaying = true; }
        public void Pause() { IsPlaying = false; remainder = 0; }
        public void SetSpeed(float speed)
        {
            if (float.IsNaN(speed) || float.IsInfinity(speed)) throw new ArgumentOutOfRangeException(nameof(speed));
            Speed = Math.Max(0.25f, Math.Min(60, speed));
        }

        public void PumpMainThread(float deltaSeconds)
        {
            if (!IsPlaying) return;
            remainder += Math.Max(0, deltaSeconds) * Speed;
            int ticks = (int)Math.Min(1440, Math.Floor(remainder));
            if (ticks > 0)
            {
                remainder -= ticks;
                int previous = CurrentFrame.tick;
                Step(ticks);
                if (CurrentFrame.tick == previous && CurrentFrame.tick >= LastTick) Pause();
            }
        }

        protected virtual int LastTick => Math.Max(0, Metadata.total_ticks - 1);
        public virtual void Step(int ticks = 1)
        {
            if (ticks < 1 || ticks > 1440) throw new ArgumentOutOfRangeException(nameof(ticks));
            Seek(Math.Min(LastTick, CurrentFrame.tick + ticks));
        }
        public abstract void Seek(int tick);
        public abstract void SwitchArm(string armId);
        public virtual void SwitchRegime(string regimeId)
        {
            if (regimeId == RegimeId.regime_1_scarcity) SwitchArm(ArmId.DirectionA_Full);
            else if (regimeId == RegimeId.regime_2_stratified) SwitchArm(ArmId.R2_FieldStratified);
            else throw new ArgumentException("Unknown regime.", nameof(regimeId));
        }
        public virtual void Dispose()
        {
            Pause();
            FrameUpdated = null;
            MetadataChanged = null;
        }
    }
}
