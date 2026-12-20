using System.Collections.Generic;

namespace QingHeCareHome.Core
{
    /// <summary>Scene-facing API. Read snapshots on binding, then subscribe to Events for later changes.</summary>
    public interface ICareHomeRuntimeService
    {
        TimelineRangeDto TimelineRange { get; }
        IReadOnlyList<TimelineAnchorDto> TimelineAnchors { get; }
        IReadOnlyList<SimulationFrameDto> GetHistorySlice(int upToTick, int maxPoints = 96);
        void SeekNormalized(float t01);
        void JumpToAnchor(string anchorId, bool focusRoom = true);
        IReadOnlyList<DreamRibbonNodeDto> GetDreamscapeNodes();
        RoleplayDialogueOutcomeDto SubmitRoleplayDialogue(RoleplayDialogueChoiceDto choice);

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
        CareHomeEventBus Events { get; }
        SimulationClock Clock { get; }
        RoomManifestDto RoomManifest { get; }
        CohortManifestDto Cohort { get; }
        CowComparisonReportDto Comparison { get; }
        DataSourceMode ActiveMode { get; }
        ConnectionState State { get; }
        void SetMode(DataSourceMode mode);
        AgentDreamBundleDto GetDream(string agentId);
        void RequestDreamDiff(string agentId, int day = 14);
        void SelectAgent(string agentId);
        void HoverRoom(string roomId);
        void FocusRoom(string roomId);
    }
}
