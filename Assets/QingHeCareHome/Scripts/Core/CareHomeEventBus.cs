using System;

namespace QingHeCareHome.Core
{
    /// <summary>Instance-scoped, main-thread notifications. A failing subscriber cannot suppress later handlers.</summary>
    public sealed class CareHomeEventBus
    {
        public event Action<TraceMetadataDto> MetadataChanged;
        public event Action<SimulationFrameDto> FrameUpdated;
        public event Action<int> TimelineSeek;
        public void RaiseTimelineSeek(int tick) => Publish(TimelineSeek,tick);
        public event Action<string> ArmChanged;
        public event Action<string> RegimeChanged;
        public event Action<AgentDreamBundleDto> DreamUpdated;
        public event Action<CohortManifestDto> CohortUpdated;
        public event Action<RoomManifestDto> RoomManifestLoaded;
        public event Action<ConnectionState> ConnectionStateChanged;
        public event Action<string> AgentSelected;
        public event Action<string> RoomHovered;
        public event Action<string> RoomFocusRequested;
        public event Action<BridgeErrorDto> ErrorRaised;

        public void RaiseMetadataChanged(TraceMetadataDto value) => Publish(MetadataChanged, value);
        public void RaiseFrameUpdated(SimulationFrameDto value) => Publish(FrameUpdated, value);
        public void RaiseArmChanged(string value) => Publish(ArmChanged, value);
        public void RaiseRegimeChanged(string value) => Publish(RegimeChanged, value);
        public void RaiseDreamUpdated(AgentDreamBundleDto value) => Publish(DreamUpdated, value);
        public void RaiseCohortUpdated(CohortManifestDto value) => Publish(CohortUpdated, value);
        public void RaiseRoomManifestLoaded(RoomManifestDto value) => Publish(RoomManifestLoaded, value);
        public void RaiseConnectionStateChanged(ConnectionState value) => Publish(ConnectionStateChanged, value);
        public void RaiseAgentSelected(string value) => Publish(AgentSelected, value);
        public void RaiseRoomHovered(string value) => Publish(RoomHovered, value);
        public void RaiseRoomFocusRequested(string value) => Publish(RoomFocusRequested, value);
        public void RaiseErrorRaised(BridgeErrorDto value) => Publish(ErrorRaised, value);

        public event Action<TimelineRangeDto> TimelineAnchorsUpdated;
        public void RaiseTimelineAnchorsUpdated(TimelineRangeDto value) => Publish(TimelineAnchorsUpdated, value);
        public event Action<RoleplayDialogueOutcomeDto> RoleplayDialogueResolved;
        public void RaiseRoleplayDialogueResolved(RoleplayDialogueOutcomeDto value) => Publish(RoleplayDialogueResolved, value);
        public event Action<ExperienceMode> ExperienceModeChanged;
        public void RaiseExperienceModeChanged(ExperienceMode value) => Publish(ExperienceModeChanged, value);
        public event Action<RoleplayRole> RoleplayRoleChanged;
        public void RaiseRoleplayRoleChanged(RoleplayRole value) => Publish(RoleplayRoleChanged, value);
        public event Action<WeatherPreset> WeatherChanged;
        public void RaiseWeatherChanged(WeatherPreset value) => Publish(WeatherChanged, value);
        public event Action<bool> PhotoModeChanged;
        public void RaisePhotoModeChanged(bool value) => Publish(PhotoModeChanged, value);
        public event Action<DreamRibbonNodeDto> DreamRibbonSelected;
        public void RaiseDreamRibbonSelected(DreamRibbonNodeDto value) => Publish(DreamRibbonSelected, value);

        private static void Publish<T>(Action<T> handlers, T value)
        {
            if (handlers == null) return;
            foreach (Action<T> handler in handlers.GetInvocationList())
            {
                try { handler(value); }
                catch (Exception error) { UnityEngine.Debug.LogException(error); }
            }
        }

        public void ClearAllSubscribers()
        {
            MetadataChanged = null;
            FrameUpdated = null;
            ArmChanged = null;
            TimelineSeek = null;
            RegimeChanged = null;
            DreamUpdated = null;
            CohortUpdated = null;
            RoomManifestLoaded = null;
            ConnectionStateChanged = null;
            AgentSelected = null;
            RoomHovered = null;
            RoomFocusRequested = null;
            ErrorRaised = null;
            TimelineAnchorsUpdated = null;
            RoleplayDialogueResolved = null;
            ExperienceModeChanged = null;
            RoleplayRoleChanged = null;
            WeatherChanged = null;
            PhotoModeChanged = null;
            DreamRibbonSelected = null;
        }
    }
}
