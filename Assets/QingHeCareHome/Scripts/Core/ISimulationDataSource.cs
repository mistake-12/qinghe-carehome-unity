using System;

namespace QingHeCareHome.Core
{
    /// <summary>Main-thread playback control. Pump from Update using unscaled real seconds. Dispose when switching sources.</summary>
    public interface ISimulationDataSource : IDisposable
    {
        TraceMetadataDto Metadata { get; }
        SimulationFrameDto CurrentFrame { get; }
        bool IsPlaying { get; }
        float Speed { get; }
        void Play();
        void Pause();
        void Step(int ticks = 1);
        void Seek(int tick);
        void SetSpeed(float speed);
        void SwitchArm(string armId);
        void SwitchRegime(string regimeId);
        event Action<TraceMetadataDto> MetadataChanged;
        event Action<SimulationFrameDto> FrameUpdated;
        void PumpMainThread(float deltaSeconds);
    }
}
