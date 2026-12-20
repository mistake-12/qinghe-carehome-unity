using System;
using System.Collections.Generic;
using QingHeCareHome.Core;
using UnityEngine;
using Pose = QingHeCareHome.Core.Pose;

namespace QingHeCareHome.World
{
    internal static class WorldRuntimeLookup
    {
        internal static ICareHomeRuntimeService Resolve()
        {
            var binder = UnityEngine.Object.FindObjectOfType<WorldBridgeBinder>();
            return binder?.Runtime ?? UnityEngine.Object.FindObjectOfType<Bridge.CareHomeRuntimeService>();
        }
    }

    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-75)]
    public sealed class RoleplayController : MonoBehaviour
    {
        [NonSerialized] private ICareHomeRuntimeService runtime;
        [NonSerialized] private string room;
        [field: NonSerialized] public bool IsActive { get; private set; }

        [field: NonSerialized] public RoleplayRole ActiveRole { get; private set; }

        [field: NonSerialized] public string NearbyResidentId { get; private set; }

        [field: NonSerialized] public string NearbyRoomId { get; private set; }

        [field: NonSerialized] public event Action<bool, RoleplayRole> OnRoleplayStateChanged;
        [field: NonSerialized] public event Action<string, string> OnNearbyInteractableChanged;
        [NonSerialized] private WorldBridgeBinder binder;
        [NonSerialized] private DioramaCameraController rig;
        [NonSerialized] private CinemaDirectorController cinema;
        [NonSerialized] private Camera cam;
        [NonSerialized] private FloorViewMode previousView;
        [NonSerialized] private int floor, previousFloor;
        [NonSerialized] private float yaw, transition, returnSize, returnFov, returnNear, targetYaw;
        [NonSerialized] private Vector3 player, velocity, savedPosition, fromPosition;
        [NonSerialized] private Quaternion savedRotation, fromRotation;
        [NonSerialized] private Matrix4x4 fromProjection, savedProjection;
        [NonSerialized] private TwinElevatorController.Ride riding;
        [NonSerialized] private bool returning;
        [field: NonSerialized] public RoleplayReticleHint CurrentReticleHint { get; } = new RoleplayReticleHint();
        [field: NonSerialized] public string CurrentZoneNameZh { get; private set; }
        public int CurrentFloorIndex => floor;
        [field: NonSerialized] public bool IsPushingWheelchairStroll { get; private set; }
        [field: NonSerialized] public bool IsSeatedContemplating { get; private set; }
        public bool IsInExteriorPark => floor == 0 && (room == Garden || string.IsNullOrEmpty(room));
        [field: NonSerialized] public event Action<RoleplayReticleHint> OnReticleHintChanged;

        [NonSerialized] private GameplaySpatialNavigator navigator;
        [NonSerialized] private readonly List<RoomLayoutSpec> bedsideLayouts = new List<RoomLayoutSpec>(120);
        [NonSerialized] private GameplayDialogueController dialogue;
        [NonSerialized] private DioramaInteractionEffects interaction;
        [NonSerialized] private WardAssetLibrary assetLibrary;
        [NonSerialized] private float nextPeerLookup, targetPitch, pitch, eyeHeight, shoulderBlend, stepPhase;
        [NonSerialized] private float _wheelchairTurnVelDeg, wheelSpeed, _bridgeSlopePitchDeg, lastReportedSlope;
        [NonSerialized] private bool selectedRole, savedOrthographic;
        [NonSerialized] private int lastDropFrame = -1;

        internal Vector3 PlayerPosition => player;
        internal bool IsUsingElevator => riding != null;
        internal void InterruptElevatorForSeek()
        {
            if (riding == null)
                return;
            var wait = FloorRouteGraph.XZ(riding.Cab.Spec.lobby_wait_pos);
            floor = Mathf.Abs(player.y - binder.Assembler.GetFloorYOffset(riding.From)) <= Mathf.Abs(player.y - binder.Assembler.GetFloorYOffset(riding.To)) ? riding.From : riding.To;
            player = new Vector3(wait.x, binder.Assembler.GetFloorYOffset(floor), wait.y);
            room = navigator.Locate(floor, wait);
            CancelRide();
            binder.Assembler.SetViewMode(FloorViewMode.StackedCutaway, floor, true);
            RefreshNearby();
        }

        private void CancelRide()
        {
            if (riding != null)
                binder.TwinElevatorController.Cancel(riding);
            riding = null;
        }

        private void Awake()
        {
            if (Input.imeCompositionMode != IMECompositionMode.Off) Input.imeCompositionMode = IMECompositionMode.Off;
            dialogue = GetComponent<GameplayDialogueController>();
            if (!dialogue) dialogue = gameObject.AddComponent<GameplayDialogueController>();
        }

        private void OnEnable()
        {
            if (Input.imeCompositionMode != IMECompositionMode.Off) Input.imeCompositionMode = IMECompositionMode.Off;
            ResolvePeers(true);
        }

        private void Start() => ResolvePeers(true);

        private void ResolvePeers(bool immediate)
        {
            if (!immediate && Time.unscaledTime < nextPeerLookup) return;
            nextPeerLookup = Time.unscaledTime + 2f;
            if (!binder) binder = FindObjectOfType<WorldBridgeBinder>();
            if (!rig) rig = FindObjectOfType<DioramaCameraController>();
            if (!cinema) cinema = FindObjectOfType<CinemaDirectorController>();
            if (!assetLibrary) assetLibrary = FindObjectOfType<WardAssetLibrary>();
            if (!cam) cam = rig ? rig.ControlledCamera : Camera.main;
            if (!interaction)
            {
                interaction = FindObjectOfType<DioramaInteractionEffects>();
                if (interaction) interaction.OnWorldDoubleClickDropRequested += HandleWorldDrop;
            }
        }

        private void HandleWorldDrop(RoleplayDropTarget target)
        {
            RoleplayRole role = selectedRole ? ActiveRole : !target.IsExteriorPark ? RoleplayRole.Caregiver :
                Mathf.Abs(target.WorldPosition.x) <= 50.4f && target.WorldPosition.z >= 61.4f ?
                RoleplayRole.ResidentWheelchair : RoleplayRole.VisitingFamily;
            EnterRoleplayAtTarget(role, target);
        }

        private bool BeginRoleplay(RoleplayRole role)
        {
            if (IsActive) return true;
            ResolvePeers(true);
            if (!cam || !binder || !binder.Assembler || binder.FloorRouteGraph == null) return false;
            if (returning) FinishReturn();
            runtime = binder.Runtime;
            if (runtime == null) return false;
            var assembler = binder.Assembler;
            navigator = GameplaySpatialNavigator.ForManifest(assembler.CurrentManifest, binder.FloorRouteGraph, assembler.CampusBounds.size.z);
            if (navigator == null) return false;
            cinema?.SetTourActive(false);
            previousView = assembler.ActiveViewMode;
            previousFloor = assembler.SelectedFloorIndex;
            savedPosition = cam.transform.position;
            savedRotation = cam.transform.rotation;
            savedOrthographic = cam.orthographic;
            returnSize = cam.orthographicSize;
            returnFov = cam.fieldOfView;
            returnNear = cam.nearClipPlane;
            savedProjection = cam.projectionMatrix;
            rig?.SetExternalCameraControl(true);
            IsActive = true;
            ActiveRole = role;
            selectedRole = true;
            runtime.Events.ExperienceModeChanged += HandleMode;
            runtime.Events.RoleplayDialogueResolved += Feedback;
            runtime.Events.FrameUpdated += CachePresenterRenderers;
            CachePresenterRenderers(runtime.CurrentFrame);
            bedsideLayouts.Clear();
            foreach (var layout in assembler.RoomLayouts.Values)
                if (layout.HasBedsideLamp) bedsideLayouts.Add(layout);
            runtime.Events.RaiseExperienceModeChanged(ExperienceMode.EmbodiedRoleplay);
            return true;
        }

        public void EnterRoleplay(RoleplayRole role, string startRoomId = null)
        {
            if (IsActive) { SwitchRole(role); return; }
            if (!BeginRoleplay(role)) return;
            Spawn(startRoomId);
            PublishRole();
        }

        private void PublishRole()
        {
            runtime.Events.RaiseRoleplayRoleChanged(ActiveRole);
            OnRoleplayStateChanged?.Invoke(true, ActiveRole);
        }

        public void EnterRoleplayAtTarget(RoleplayRole role, RoleplayDropTarget target)
        {
            if (lastDropFrame == Time.frameCount || !BeginRoleplay(role)) return;
            lastDropFrame = Time.frameCount;
            ActiveRole = role;
            dialogue?.CloseSession();
            StopWheelchairStroll();
            IsSeatedContemplating = false;
            var p = new Vector2(target.WorldPosition.x, target.WorldPosition.z);
            int targetFloor = Mathf.Clamp(target.FloorIndex, 0, binder.Assembler.FloorCount - 1);
            string targetRoom = target.IsExteriorPark ? Garden : target.RoomId;
            float heading = cam.transform.eulerAngles.y;
            float tilt = 0f;
            bool hasResident = TryGetResidentPresenter(target.ResidentAgentId, out var resident);
            var suite = FindSuiteOnFloor(targetRoom, targetFloor);
            if (suite == null && hasResident)
                suite = FindSuiteOnFloor(resident.CurrentRoomId, resident.VisualFloorIndex);
            Vector3? residentPosition = hasResident ? resident.LogicalPosition : (Vector3?)null;
            string residentPose = GameplayDialogueController.FindResident(runtime, target.ResidentAgentId)?.pose;
            if (TryComputeSuiteBedsideFraming(suite, residentPosition, residentPose, out var stand, out float suiteYaw, out float suitePitch))
            {
                p = stand;
                targetFloor = suite.floor_index;
                targetRoom = suite.room_id;
                heading = suiteYaw;
                tilt = suitePitch;
            }
            else if (hasResident)
            {
                var residentPoint = new Vector2(resident.LogicalPosition.x, resident.LogicalPosition.z);
                Vector3 forward = resident.transform.forward;
                var direction = new Vector2(forward.x, forward.z).normalized;
                var right = new Vector2(direction.y, -direction.x);
                p = navigator.ResolveNearestWalkablePoint(targetFloor, residentPoint + direction * 1.15f, targetRoom);
                var a = navigator.ResolveNearestWalkablePoint(targetFloor, residentPoint + right * 1.15f, targetRoom);
                var b = navigator.ResolveNearestWalkablePoint(targetFloor, residentPoint - right * 1.15f, targetRoom);
                if (AnchorScore(a, residentPoint) < AnchorScore(p, residentPoint)) p = a;
                if (AnchorScore(b, residentPoint) < AnchorScore(p, residentPoint)) p = b;
                Vector2 toward = residentPoint - p;
                if (toward.sqrMagnitude > .001f) heading = Mathf.Atan2(toward.x, toward.y) * Mathf.Rad2Deg;
            }
            else if (target.IsExteriorPark && Mathf.Abs(p.x) <= 50.4f && p.y >= 61.4f) heading = 24f;
            PlaceAt(p, targetFloor, targetRoom, heading, tilt, false);
            PublishRole();
        }

        private static float AnchorScore(Vector2 p, Vector2 resident) => Mathf.Abs(Vector2.Distance(p, resident) - 1.15f);

        public void TeleportToAnchorForQa(Vector3 worldPos, int floorIndex, float yawDeg, float pitchDeg = 0f)
        {
            bool wasActive = IsActive;
            if (!BeginRoleplay(ActiveRole)) return;
            PlaceAt(new Vector2(worldPos.x, worldPos.z), floorIndex, null, yawDeg, pitchDeg, true);
            if (!wasActive) PublishRole();
        }

        private void Spawn(string startRoomId)
        {
            var manifest = binder.Assembler.CurrentManifest;
            var id = startRoomId ?? (ActiveRole == RoleplayRole.VisitingFamily ? "lobby_vestibule" : "nurse_station");
            var spec = FindRoom(id);
            var p = spec?.center != null ? FloorRouteGraph.XZ(spec.center) : Vector2.zero;
            floor = spec?.floor_index ?? 0;
            string spawnRoom = spec?.room_id;
            float heading = 0f, tilt = 0f;
            bool v36WaterfrontPark = binder.Assembler.CampusBounds.size.z >= 120f;
            if (ActiveRole == RoleplayRole.ResidentWheelchair && startRoomId == null)
            {
                if (v36WaterfrontPark)
                {
                    // V3.6 R2 Cantilevered Smoked-Cedar Waterfront Overlook Boardwalk (X = +14.5m, Z = +64.55m, deck Y = +0.09m, yaw = +24 deg)
                    // framing foreground waterside park greenery/bench on left, 20m jewel-teal canal, full 30.6m East White Bridge on right,
                    // gliding white cars (Z=+98.5m), Louvered Academy Hall & Civic Rotunda cleanly over the non-emissive 0.94m cedar rail!
                    p = new Vector2(14.5f, 64.55f);
                }
                else
                {
                    var garden = manifest.courtyard_restricted_bounds;
                    if (garden != null)
                    {
                        float fenceStopZ = garden.north_fence_z > garden.z_min
                            ? (float)garden.north_fence_z - 1.35f
                            : (float)garden.z_max - 1.65f;
                        p = new Vector2(5.5f, Mathf.Clamp(24.50f, (float)garden.z_min + .6f, fenceStopZ));
                    }
                }
                floor = 0;
                spawnRoom = Garden;
                heading = v36WaterfrontPark ? 24f : 15f;
            }
            else if (TryComputeSuiteBedsideFraming(spec, null, null, out var stand, out float suiteYaw, out float suitePitch))
            {
                p = stand;
                heading = suiteYaw;
                tilt = suitePitch;
            }
            else if (spec?.room_type == "corridor" && spec.bounds != null)
            {
                var b = spec.bounds;
                heading = b.x_max - b.x_min >= b.z_max - b.z_min ? 78f : 12f;
                tilt = 3.5f;
            }
            PlaceAt(p, floor, spawnRoom, heading, tilt, false);
        }

        private void PlaceAt(Vector2 p, int targetFloor, string targetRoom, float heading, float tilt, bool immediate)
        {
            SetPlayerPose(p, targetFloor, targetRoom, heading, tilt);
            if (immediate) { CompleteCameraTransitionImmediate(); return; }
            BeginTransition();
            binder.Assembler.SetViewMode(FloorViewMode.StackedCutaway, floor, true);
            cam.orthographic = false;
            cam.nearClipPlane = .035f;
            RefreshNearby();
        }

        private void SetPlayerPose(Vector2 p, int targetFloor, string targetRoom, float heading, float tilt)
        {
            CancelRide();
            floor = Mathf.Clamp(targetFloor, 0, binder.Assembler.FloorCount - 1);
            p = navigator.ResolveNearestWalkablePoint(floor, p, targetRoom);
            room = navigator.Locate(floor, p, targetRoom);
            yaw = targetYaw = heading;
            pitch = targetPitch = ClampPitch(tilt);
            velocity = Vector3.zero;
            wheelSpeed = _wheelchairTurnVelDeg = shoulderBlend = stepPhase = 0f;
            IsSeatedContemplating = false;
            eyeHeight = DesiredEyeHeight;
            float y = navigator.SampleSurfaceElevation(floor, binder.Assembler.GetFloorYOffset(floor), p, HeadingXZ, out float slope);
            _bridgeSlopePitchDeg = ActiveRole == RoleplayRole.ResidentWheelchair ? Mathf.Clamp(slope, -7.8f, 7.8f) : 0f;
            player = new Vector3(p.x, y, p.y);
        }

        private void BeginTransition()
        {
            transition = 0;
            if (!cam)
                return;
            fromPosition = cam.transform.position;
            fromRotation = cam.transform.rotation;
            fromProjection = cam.projectionMatrix;
        }

        public void SwitchRole(RoleplayRole role)
        {
            if (!IsActive || ActiveRole == role)
                return;
            dialogue?.CloseSession();
            StopWheelchairStroll();
            ActiveRole = role;
            Spawn(null);
            PublishRole();
        }

        public void FaceBedsideResident(string agentId)
        {
            if (!IsActive || !TryGetResidentPresenter(agentId, out var resident)) return;

            var state = GameplayDialogueController.FindResident(runtime, agentId);
            var livePosition = resident.LogicalPosition;
            var suite = FindSuiteOnFloor(resident.CurrentRoomId, floor);
            if (suite == null && (state?.room_id == room || resident.VisualFloorIndex == floor &&
                navigator.Locate(floor, new Vector2(livePosition.x, livePosition.z), room) == room))
                suite = FindSuiteOnFloor(room, floor);

            if (suite != null) IsSeatedContemplating = false;
            if (TryComputeSuiteBedsideFraming(suite, livePosition, state?.pose, out var stand, out float heading, out float tilt))
            {
                StopWheelchairStroll();
                SetPlayerPose(stand, floor, suite.room_id, heading, tilt);
            }
            else
            {
                var toward = livePosition - player;
                if (toward.x * toward.x + toward.z * toward.z > .001f)
                    yaw = targetYaw = Mathf.Atan2(toward.x, toward.z) * Mathf.Rad2Deg;
                pitch = targetPitch = ClampPitch(14.5f);
            }

            if (IsCameraTransitionComplete)
            {
                GetCameraPose(out var position, out var rotation);
                cam.transform.SetPositionAndRotation(position, rotation);
            }
            RefreshNearby();
        }

        private bool TryGetResidentPresenter(string agentId, out CharacterMotionPresenter resident)
        {
            resident = null;
            return !string.IsNullOrEmpty(agentId) && binder.Assembler.Agents.TryGetValue(agentId, out resident) && resident;
        }

        private RoomDefinitionDto FindRoom(string roomId)
        {
            if (string.IsNullOrEmpty(roomId)) return null;
            var rooms = binder.Assembler.CurrentManifest.rooms;
            for (int i = 0; i < rooms.Length; i++)
                if (rooms[i]?.room_id == roomId) return rooms[i];
            return null;
        }

        private RoomDefinitionDto FindSuiteOnFloor(string roomId, int floorIndex)
        {
            var spec = FindRoom(roomId);
            return spec?.room_type == "resident_single" && spec.floor_index == floorIndex ? spec : null;
        }

        private bool TryComputeSuiteBedsideFraming(RoomDefinitionDto suite, Vector3? liveResidentWorldPos, string residentPose,
            out Vector2 standXZ, out float yawDeg, out float pitchDeg)
        {
            standXZ = default;
            yawDeg = pitchDeg = 0f;
            if (suite?.room_type != "resident_single" || suite.bounds == null) return false;

            Vector2? bed = null, memoryCard = null, nightstand = null;
            float? planterX = null;
            var anchors = suite.anchors;
            if (anchors != null)
                for (int i = 0; i < anchors.Length; i++)
                {
                    var anchor = anchors[i];
                    if (anchor?.pos == null || anchor.pos.Length < 2) continue;
                    switch (anchor.slot_id)
                    {
                        case "bed_0": bed = FloorRouteGraph.XZ(anchor.pos); break;
                        case "memory_card_stand_0": memoryCard = FloorRouteGraph.XZ(anchor.pos); break;
                        case "nightstand_0": nightstand = FloorRouteGraph.XZ(anchor.pos); break;
                        case "windowsill_planter": planterX = (float)anchor.pos[0]; break;
                    }
                }

            var b = suite.bounds;
            float xMin = (float)b.x_min, xMax = (float)b.x_max;
            float zMin = (float)b.z_min, zMax = (float)b.z_max;
            float winZ = .5f * (zMin + zMax);
            Vector2 center = suite.center != null && suite.center.Length >= 2 ? FloorRouteGraph.XZ(suite.center) :
                new Vector2(.5f * (xMin + xMax), winZ);
            var live = liveResidentWorldPos.GetValueOrDefault();
            var liveXZ = new Vector2(live.x, live.z);
            bool liveInSuite = liveResidentWorldPos.HasValue && liveXZ.x >= xMin && liveXZ.x <= xMax && liveXZ.y >= zMin && liveXZ.y <= zMax;
            Vector2 bedXZ = bed ?? (liveInSuite ? liveXZ : center);
            Vector2 cardXZ = memoryCard ?? nightstand ?? bedXZ;
            bool windowOnMaxX = planterX.HasValue ? Mathf.Abs(planterX.Value - xMax) < 1f : bedXZ.x >= center.x;
            float winX = windowOnMaxX ? xMax : xMin;
            float winSign = windowOnMaxX ? 1f : -1f;

            // Stand on the living side of the bed, clear of the ensuite.
            float camX = bedXZ.x - winSign * 2.48f;
            float bathLimitZ = suite.ensuite_bath_bounds != null ? (float)suite.ensuite_bath_bounds.z_min - .45f : zMax - .85f;
            float camZ = Mathf.Min(bathLimitZ, Mathf.Max(zMin + 1.45f, winZ));
            standXZ = navigator.ResolveNearestWalkablePoint(suite.floor_index, new Vector2(camX, camZ), suite.room_id);

            Vector2 subjectXZ = liveInSuite ? liveXZ : bedXZ - new Vector2(0f, .20f);
            bool lying = residentPose == Pose.lying || string.IsNullOrEmpty(residentPose);
            if (lying && liveInSuite && bed.HasValue && (liveXZ - bedXZ).sqrMagnitude <= .75f * .75f)
                subjectXZ.y -= .18f;
            float tx = subjectXZ.x * .60f + cardXZ.x * .18f + winX * .22f;
            float tz = subjectXZ.y * .56f + cardXZ.y * .16f + winZ * .28f;
            float subjectY = lying ? .72f : residentPose == Pose.sit || residentPose == Pose.wheelchair_sit ? .90f : 1.12f;
            float dx = tx - standXZ.x, dz = tz - standXZ.y;
            float horizontalDistance = Mathf.Max(.8f, Mathf.Sqrt(dx * dx + dz * dz));
            yawDeg = Mathf.Atan2(dx, dz) * Mathf.Rad2Deg;

            // Lift the composition into the open stage above the dialogue card.
            float alphaRad = Mathf.Atan2(subjectY - DesiredEyeHeight, horizontalDistance);
            float tanHalfFov = Mathf.Tan(.5f * DesiredFov * Mathf.Deg2Rad);
            float betaRad = Mathf.Atan((.585f - .50f) * 2f * tanHalfFov);
            float framingPitch = (betaRad - alphaRad) * Mathf.Rad2Deg;
            pitchDeg = ActiveRole == RoleplayRole.ResidentWheelchair ? Mathf.Clamp(framingPitch, 10f, 14f) :
                Mathf.Clamp(framingPitch, 16.5f, 24.2f);
            return true;
        }

        public void ExitRoleplay() => Leave(true);
        private void OnDisable()
        {
            if (interaction) interaction.OnWorldDoubleClickDropRequested -= HandleWorldDrop;
            interaction = null;
            Leave(true);
            if (returning)
                FinishReturn();
        }

        private void HandleMode(ExperienceMode mode)
        {
            if (mode == ExperienceMode.EmbodiedRoleplay)
                return;
            Leave(false);
            if (returning)
                FinishReturn();
        }

        private void Leave(bool publish)
        {
            if (!IsActive)
                return;
            IsActive = false;
            returning = true;
            CancelRide();
            runtime.Events.ExperienceModeChanged -= HandleMode;
            runtime.Events.RoleplayDialogueResolved -= Feedback;
            runtime.Events.FrameUpdated -= CachePresenterRenderers;
            dialogue?.CloseSession();
            StopWheelchairStroll();
            IsSeatedContemplating = false;
            if (publish)
                runtime.Events.RaiseExperienceModeChanged(ExperienceMode.Diorama);
            RestoreCoLocatedStaffRenderers();
            rendererCache.Clear();
            CurrentZoneNameZh = null;
            SetReticle(null, 0f);
            NearbyResidentId = null;
            NearbyRoomId = null;
            OnNearbyInteractableChanged?.Invoke(null, null);
            OnRoleplayStateChanged?.Invoke(false, ActiveRole);
            if (binder && binder.Assembler)
                binder.Assembler.SetViewMode(previousView, previousFloor);
            if (cam)
                BeginTransition();
            else
                returning = false;
        }

        public bool IsCameraTransitionComplete => (!IsActive && !returning) || transition >= 0.999f;

        public void CompleteCameraTransitionImmediate()
        {
            if (returning)
            {
                FinishReturn();
                return;
            }

            if (!IsActive || cam == null || binder == null || binder.Assembler == null)
            {
                return;
            }

            transition = 1f;
            binder.Assembler.SetViewMode(FloorViewMode.FullBuilding, floor, true);
            cam.orthographic = false;
            cam.nearClipPlane = .035f;
            cam.fieldOfView = DesiredFov;
            cam.ResetProjectionMatrix();
            GetCameraPose(out var position, out var rotation);
            cam.transform.SetPositionAndRotation(position, rotation);
            RefreshNearby();
            UpdateCompanion(1f);
        }

        public void CompleteCameraReturn()
        {
            if (returning)
                FinishReturn();
        }

        private void FinishReturn()
        {
            returning = false;
            if (cam)
            {
                cam.transform.SetPositionAndRotation(savedPosition, savedRotation);
                cam.orthographic = savedOrthographic;
                cam.orthographicSize = returnSize;
                cam.fieldOfView = returnFov;
                cam.nearClipPlane = returnNear;
                cam.ResetProjectionMatrix();
            }
            if (rig)
                rig.SetExternalCameraControl(false);
        }

        private void LateUpdate()
        {
            if (Input.imeCompositionMode != IMECompositionMode.Off) Input.imeCompositionMode = IMECompositionMode.Off;
            if (!interaction) ResolvePeers(false);
            if (!IsActive && !returning) return;
            float dt = Mathf.Min(.08f, Time.unscaledDeltaTime);
            if (returning)
            {
                transition = Mathf.Min(1f, transition + dt / 1.1f);
                BlendPose(savedPosition, savedRotation, savedProjection, false);
                if (transition >= 1f) FinishReturn();
                return;
            }
            bool wasOpen = dialogue && (dialogue.IsSessionOpen || dialogue.WasClosedThisFrame);
            if (wasOpen && dialogue.IsSessionOpen) HandleDialogueKeys();
            else if (!wasOpen && Input.GetKeyDown(KeyCode.Escape) && !(cinema && cinema.PhotoKeyConsumed))
            {
                ExitRoleplay();
                return;
            }

            if (riding != null) AdvanceRide(dt);
            else if (transition >= 1f)
            {
                bool usedE = !wasOpen && HandleInteractionKeys();
                if (riding == null) Move(dt, wasOpen || (dialogue && dialogue.IsSessionOpen), usedE);
                RefreshNearby();
            }
            eyeHeight = Mathf.Lerp(eyeHeight, DesiredEyeHeight, 1f - Mathf.Exp(-7f * dt));
            float shoulderTarget = 0f;
            if (ActiveRole == RoleplayRole.Caregiver && !navigator.UseFirstPersonOnly(room, PositionXZ) &&
                navigator.IsClearStep(floor, PositionXZ, PositionXZ + ShoulderOffset, room))
                shoulderTarget = IsInExteriorPark ? 1f : .2f;
            shoulderBlend = Mathf.Lerp(shoulderBlend, shoulderTarget, 1f - Mathf.Exp(-10f * dt));
            UpdateCompanion(dt);
            GetCameraPose(out var eye, out var facing);
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, DesiredFov, 1f - Mathf.Exp(-8f * dt));
            cam.ResetProjectionMatrix();
            bool entering = transition < 1f;
            transition = Mathf.Min(1f, transition + dt / .72f);
            if (entering && transition >= 1f) binder.Assembler.SetViewMode(FloorViewMode.FullBuilding, floor);
            if (transition < 1f) BlendPose(eye, facing, cam.projectionMatrix, true);
            else cam.transform.SetPositionAndRotation(eye, facing);
        }

        private void HandleDialogueKeys()
        {
            if (Input.GetKeyDown(KeyCode.Escape)) dialogue.CloseSession();
            else if (dialogue.WasSelectedThisFrame) return;
            else if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1)) dialogue.SelectOptionByIndex(0);
            else if (Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2)) dialogue.SelectOptionByIndex(1);
            else if (Input.GetKeyDown(KeyCode.Alpha3) || Input.GetKeyDown(KeyCode.Keypad3)) dialogue.SelectOptionByIndex(2);
        }

        private bool HandleInteractionKeys()
        {
            if (Input.GetKeyDown(KeyCode.E) && ExecutePrimaryInteract()) return true;
            if (Input.GetKeyDown(KeyCode.C) || Input.GetKeyDown(KeyCode.Tab)) ExecuteSecondaryInteract();
            if (Input.GetKeyDown(KeyCode.G))
            {
                if (IsSeatedContemplating) SetSeatedPose(false);
                else if (IsPushingWheelchairStroll) StopWheelchairStroll();
                else if (ActiveRole == RoleplayRole.VisitingFamily) StartWheelchairStroll();
            }
            if (Input.GetKeyDown(KeyCode.F))
            {
                int next = AdjacentFloor();
                RequestElevatorToFloor(next >= binder.Assembler.FloorCount ? floor - 1 : next);
            }
            return false;
        }

        private int AdjacentFloor() => floor + (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ? -1 : 1);
        private float DesiredEyeHeight => ActiveRole == RoleplayRole.ResidentWheelchair ? 1.08f :
            ActiveRole == RoleplayRole.Caregiver ? 1.62f : IsSeatedContemplating ? 1.18f : 1.65f;
        private float DesiredFov => ActiveRole == RoleplayRole.ResidentWheelchair ? 55f : ActiveRole == RoleplayRole.Caregiver ? 52f : 50f;
        private Vector2 PositionXZ => new Vector2(player.x, player.z);
        private Vector2 HeadingXZ => new Vector2(Mathf.Sin(yaw * Mathf.Deg2Rad), Mathf.Cos(yaw * Mathf.Deg2Rad));
        private Vector2 ShoulderOffset
        {
            get { var h = HeadingXZ; return new Vector2(h.y, -h.x) * .18f - h * .36f; }
        }
        private float ClampPitch(float angle) => Mathf.Clamp(angle, ActiveRole == RoleplayRole.ResidentWheelchair ? -18f : -24f,
            ActiveRole == RoleplayRole.ResidentWheelchair ? 32f : ActiveRole == RoleplayRole.Caregiver ? 28f : 30f);
        private static float Axis(KeyCode positive, KeyCode negative) =>
            (Input.GetKey(positive) ? 1f : 0f) - (Input.GetKey(negative) ? 1f : 0f);

        private void Move(float dt, bool dialogueOpen, bool usedE)
        {
            bool chair = ActiveRole == RoleplayRole.ResidentWheelchair;
            float horizontal = dialogueOpen ? 0f : Axis(KeyCode.D, KeyCode.A);
            float longitudinal = dialogueOpen ? 0f : Axis(KeyCode.W, KeyCode.S);
            float turn = dialogueOpen ? 0f : (Input.GetKey(KeyCode.E) && !usedE ? 1f : 0f) - (Input.GetKey(KeyCode.Q) ? 1f : 0f);
            if (IsSeatedContemplating && (horizontal != 0f || longitudinal != 0f)) IsSeatedContemplating = false;
            if (!dialogueOpen && Input.GetMouseButton(1))
            {
                targetYaw += Input.GetAxisRaw("Mouse X") * 2.7f;
                targetPitch = ClampPitch(targetPitch - Input.GetAxisRaw("Mouse Y") * 2.4f);
            }
            if (chair)
            {
                turn = Mathf.Clamp(turn + horizontal, -1f, 1f);
                _wheelchairTurnVelDeg = turn == 0f ? Mathf.MoveTowards(_wheelchairTurnVelDeg, 0f, 135f * dt) :
                    Mathf.Clamp(_wheelchairTurnVelDeg + turn * 205f * dt, -78f, 78f);
                targetYaw += _wheelchairTurnVelDeg * dt;
            }
            else targetYaw += turn * 78f * dt;
            yaw = Mathf.LerpAngle(yaw, targetYaw, 1f - Mathf.Exp(-12f * dt));
            pitch = Mathf.Lerp(pitch, targetPitch, 1f - Mathf.Exp(-12f * dt));
            Vector2 heading = HeadingXZ;
            if (chair)
            {
                float desired = longitudinal >= 0f ? longitudinal * 1.55f : longitudinal * .82f;
                float stroke = .24f * Mathf.Sin(stepPhase * 5f);
                wheelSpeed = Mathf.MoveTowards(wheelSpeed, desired, dt * (longitudinal == 0f ? 2.2f : 2.65f + stroke));
                if (Mathf.Abs(wheelSpeed) > .035f)
                    wheelSpeed = Mathf.Clamp(wheelSpeed + Mathf.Sin(_bridgeSlopePitchDeg * Mathf.Deg2Rad) * dt * 1.45f, -.82f, 1.55f);
                velocity = new Vector3(heading.x * wheelSpeed, 0f, heading.y * wheelSpeed);
            }
            else
            {
                float speed = ActiveRole == RoleplayRole.Caregiver ?
                    (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ? 3.65f : 2.75f) :
                    IsPushingWheelchairStroll ? 1.48f : 2.35f;
                Vector2 wish = Vector2.ClampMagnitude(heading * longitudinal + new Vector2(heading.y, -heading.x) * horizontal, 1f) * speed;
                velocity = Vector3.MoveTowards(velocity, new Vector3(wish.x, 0f, wish.y), dt * (ActiveRole == RoleplayRole.Caregiver ? 10f : 6f));
            }
            Vector2 p = PositionXZ;
            Vector2 delta = new Vector2(velocity.x, velocity.z) * dt;
            if (IsPushingWheelchairStroll && delta.sqrMagnitude > .000001f)
            {
                Vector2 axle = p + heading * 1.02f;
                string axleRoom = navigator.Locate(floor, axle, room);
                if (axleRoom != null && navigator.IsClearStep(floor, p, axle, room) &&
                    !navigator.IsClearStep(floor, axle, axle + delta, axleRoom)) delta = Vector2.zero;
            }
            if (navigator.TryMove(floor, ref p, ref room, delta)) stepPhase += (p - PositionXZ).magnitude * 3.25f;
            else if (chair) wheelSpeed = Mathf.MoveTowards(wheelSpeed, 0f, 4f * dt);
            float y = navigator.SampleSurfaceElevation(floor, binder.Assembler.GetFloorYOffset(floor), p, heading, out float slope);
            player = new Vector3(p.x, y, p.y);
            _bridgeSlopePitchDeg = Mathf.Lerp(_bridgeSlopePitchDeg, chair ? Mathf.Clamp(slope, -7.8f, 7.8f) : 0f, 1f - Mathf.Exp(-8f * dt));
        }

        private void GetCameraPose(out Vector3 eye, out Quaternion facing)
        {
            facing = Quaternion.Euler(pitch + _bridgeSlopePitchDeg, yaw, 0f);
            float bob = ActiveRole == RoleplayRole.Caregiver ? .016f * Mathf.Sin(stepPhase * 3f) * Mathf.Clamp01(velocity.magnitude) : 0f;
            eye = player + Vector3.up * (eyeHeight + bob);
            if (shoulderBlend < .001f || navigator.UseFirstPersonOnly(room, PositionXZ)) return;
            Vector2 offset = ShoulderOffset * shoulderBlend;
            if (navigator.IsClearStep(floor, PositionXZ, PositionXZ + offset, room)) eye += new Vector3(offset.x, 0f, offset.y);
        }

        private void BlendPose(Vector3 position, Quaternion rotation, Matrix4x4 projection, bool arc)
        {
            float t = Mathf.SmoothStep(0f, 1f, transition);
            Vector3 blended = Vector3.Lerp(fromPosition, position, t);
            if (arc) blended.y += Mathf.Sin(t * Mathf.PI) * Mathf.Min(8f, Vector3.Distance(fromPosition, position) * .08f);
            cam.transform.SetPositionAndRotation(blended, Quaternion.Slerp(fromRotation, rotation, t));
            Matrix4x4 matrix = fromProjection;
            for (int i = 0; i < 16; i++) matrix[i] = Mathf.Lerp(fromProjection[i], projection[i], t);
            cam.projectionMatrix = matrix;
        }

        private const string Garden = GameplaySpatialNavigator.Courtyard;
        [NonSerialized] private readonly List<Vector2> elevatorPath = new List<Vector2>(48);
        [NonSerialized] private int waypoint;
        [NonSerialized] private TwinElevatorController.Phase ridePhase;

        public bool RequestElevatorToFloor(int targetFloorIndex)
        {
            if (!IsActive || riding != null || binder.TwinElevatorController == null ||
                targetFloorIndex == floor || targetFloorIndex < 0 || targetFloorIndex >= binder.Assembler.FloorCount) return false;
            var cabs = binder.Assembler.CurrentManifest.elevators;
            if (cabs == null) return false;
            string lobby = FloorRouteGraph.OnFloor(floor, "elevator_lobby");
            for (int i = 0; i < cabs.Length; i++)
            {
                var cab = cabs[i];
                if (cab.floors == null || Array.IndexOf(cab.floors, targetFloorIndex) < 0 || Array.IndexOf(cab.floors, floor) < 0) continue;
                var wait = FloorRouteGraph.XZ(cab.lobby_wait_pos);
                if (!navigator.TryBuildLiftPath(floor, room, PositionXZ, lobby, wait, elevatorPath)) continue;
                riding = binder.TwinElevatorController.Request(floor, targetFloorIndex, cab.shaft_index);
                if (riding == null) continue;
                SetSeatedPose(false);
                StopWheelchairStroll();
                velocity = Vector3.zero;
                _bridgeSlopePitchDeg = wheelSpeed = _wheelchairTurnVelDeg = 0f;
                waypoint = 0;
                ridePhase = TwinElevatorController.Phase.Waiting;
                binder.Assembler.SetViewMode(FloorViewMode.FullBuilding, floor);
                return true;
            }
            return false;
        }

        private void AdvanceRide(float dt)
        {
            var cab = riding.Cab;
            if (ridePhase != riding.State)
            {
                ridePhase = riding.State;
                elevatorPath.Clear();
                waypoint = 0;
                if (ridePhase == TwinElevatorController.Phase.Boarding)
                {
                    elevatorPath.Add(FloorRouteGraph.XZ(cab.Spec.lobby_wait_pos));
                    elevatorPath.Add(FloorRouteGraph.XZ(cab.Spec.door_pos));
                    elevatorPath.Add(FloorRouteGraph.XZ(cab.Spec.cab_center));
                }
                if (ridePhase == TwinElevatorController.Phase.Alighting)
                {
                    elevatorPath.Add(FloorRouteGraph.XZ(cab.Spec.door_pos));
                    elevatorPath.Add(FloorRouteGraph.XZ(cab.Spec.lobby_wait_pos));
                }
            }

            player.y = ridePhase == TwinElevatorController.Phase.Waiting ? binder.Assembler.GetFloorYOffset(floor) : cab.WorldY;
            if (waypoint < elevatorPath.Count)
            {
                Vector2 goal = elevatorPath[waypoint];
                Vector3 target = new Vector3(goal.x,player.y,goal.y);
                player = Vector3.MoveTowards(player, target, dt * 2.7f);
                if (ridePhase == TwinElevatorController.Phase.Waiting) room = navigator.Locate(floor, PositionXZ, room);
                if (player != target || ++waypoint < elevatorPath.Count) return;
            }
            if (riding.State == TwinElevatorController.Phase.Waiting)
                riding.AtPickup();
            if (riding.State == TwinElevatorController.Phase.Boarding)
                riding.Inside();
            if (riding.State != TwinElevatorController.Phase.Alighting && riding.State != TwinElevatorController.Phase.Complete)
                return;
            if (riding.State == TwinElevatorController.Phase.Alighting)
            {
                riding.Outside();
                return;
            }

            floor = riding.To;
            riding = null;
            room = navigator.Locate(floor, PositionXZ);
            binder.Assembler.SetViewMode(FloorViewMode.FullBuilding, floor);
            RefreshNearby();
        }

        private void RefreshNearby()
        {
            string suite = room;
            float bestPlaque = 1.8f * 1.8f;
            for (int i = 0; i < bedsideLayouts.Count; i++)
            {
                var layout = bedsideLayouts[i];
                if (layout.FloorIndex != floor) continue;
                float distance = (PositionXZ - new Vector2(layout.PlaqueAnchor.x, layout.PlaqueAnchor.z)).sqrMagnitude;
                if (distance >= bestPlaque) continue;
                bestPlaque = distance;
                suite = layout.RoomId;
            }

            var agents = runtime.CurrentFrame?.agents;
            AgentStateDto resident = null;
            string suiteResidentId = null;
            float best = 3.05f * 3.05f;
            if (agents != null)
                for (int i = 0; i < agents.Length; i++)
                {
                    var agent = agents[i];
                    if (agent?.role != Role.resident || agent.agent_id == _strollResidentId) continue;
                    bool sameSuite = suite != null && suite != Garden && agent.room_id == suite;
                    if (sameSuite && suiteResidentId == null) suiteResidentId = agent.agent_id;
                    if (!binder.Assembler.Agents.TryGetValue(agent.agent_id, out var presenter) || !presenter ||
                        presenter.VisualFloorIndex != floor) continue;
                    var offset = presenter.LogicalPosition - player;
                    var horizontal = new Vector2(offset.x, offset.z);
                    if (!sameSuite && (!IsInExteriorPark || (presenter.CurrentRoomId != Garden && !string.IsNullOrEmpty(presenter.CurrentRoomId)) ||
                        Vector2.Dot(horizontal, HeadingXZ) < -.25f)) continue;
                    float distance = horizontal.sqrMagnitude;
                    if (distance >= best) continue;
                    best = distance;
                    resident = agent;
                }

            string residentId = resident?.agent_id ?? suiteResidentId;
            if (residentId != NearbyResidentId || suite != NearbyRoomId)
            {
                NearbyResidentId = residentId;
                NearbyRoomId = suite;
                OnNearbyInteractableChanged?.Invoke(residentId, suite);
                if (ActiveRole == RoleplayRole.VisitingFamily && residentId != null)
                {
                    var sentinels = runtime.Cohort?.sentinels;
                    if (sentinels != null)
                        for (int i = 0; i < sentinels.Length; i++)
                            if (sentinels[i]?.agent_id == residentId) { runtime.RequestDreamDiff(residentId); break; }
                }
            }
            CurrentZoneNameZh = navigator.ResolveZoneDisplayNameZh(floor, room, PositionXZ);
            SetReticle(resident, resident != null ? Mathf.Sqrt(best) : 0f);
            UpdateCoLocatedStaffVisibility(agents, suite);
        }

        private void SetReticle(AgentStateDto resident, float distance)
        {
            RoleplayInteractKind primary = RoleplayInteractKind.None, secondary = RoleplayInteractKind.None;
            string primaryLabel = null, secondaryLabel = null, primaryKey = null, secondaryKey = null;
            string targetName = resident?.name, subline = null, targetId = resident?.agent_id;
            bool hasCard = false;
            if (IsActive && IsPushingWheelchairStroll)
            {
                secondary = RoleplayInteractKind.PushWheelchairStroll;
                secondaryLabel = "结束轮椅伴行";
                secondaryKey = "G";
            }
            if (resident != null)
            {
                var profile = GameplayDialogueController.FindProfile(runtime, targetId);
                var card = profile?.cue_card;
                targetName = card?.preferred_name ?? targetName;
                hasCard = card != null;
                subline = GameplayDialogueController.CognitiveLabel(GameplayDialogueController.ResolveTier(profile, resident));
                primary = RoleplayInteractKind.TalkToResident;
                primaryLabel = "轻声交谈";
                primaryKey = "E";
                if (!IsPushingWheelchairStroll && ActiveRole == RoleplayRole.VisitingFamily)
                {
                    secondary = RoleplayInteractKind.PushWheelchairStroll;
                    secondaryLabel = "推轮椅游园";
                    secondaryKey = "G";
                }
                else if (secondary == RoleplayInteractKind.None && hasCard && ActiveRole == RoleplayRole.Caregiver)
                {
                    secondary = RoleplayInteractKind.InspectMemoryCard;
                    secondaryLabel = "查阅床头卡";
                    secondaryKey = "C";
                }
            }
            else if (IsActive && IsInExteriorPark && ActiveRole != RoleplayRole.Caregiver && Mathf.Abs(player.x) <= 50.4f && player.z >= 61.4f)
            {
                primary = RoleplayInteractKind.WaterfrontContemplation;
                primaryLabel = "凭栏静坐观城";
                primaryKey = "E";
                targetName = CurrentZoneNameZh;
            }
            else if (IsActive && ActiveRole == RoleplayRole.VisitingFamily && IsInExteriorPark &&
                Mathf.Abs(player.z - 49f) <= 2.7f && (Mathf.Abs(player.x + 28f) <= 3.8f || Mathf.Abs(player.x - 31f) <= 3.8f))
            {
                primary = RoleplayInteractKind.SitForTea;
                primaryLabel = "陪坐品茶";
                primaryKey = "E";
                targetName = CurrentZoneNameZh;
            }
            else if (IsActive && IsNearElevator())
            {
                primary = RoleplayInteractKind.UseElevator;
                primaryLabel = "乘梯跨层";
                primaryKey = "F";
                targetName = "双梯门厅";
            }
            else if (IsActive && ActiveRole == RoleplayRole.Caregiver && NearbyResidentId != null)
            {
                hasCard = GameplayDialogueController.FindProfile(runtime, NearbyResidentId)?.cue_card != null;
                if (hasCard)
                {
                    secondary = RoleplayInteractKind.InspectMemoryCard;
                    secondaryLabel = "查阅床头卡";
                    secondaryKey = "C";
                    targetId = NearbyResidentId;
                }
            }

            var hint = CurrentReticleHint;
            bool changed = hint.PrimaryKind != primary || hint.SecondaryKind != secondary || hint.TargetAgentId != targetId ||
                hint.CurrentZoneNameZh != CurrentZoneNameZh || hint.IsStrollingWithResident != IsPushingWheelchairStroll ||
                hint.IsSeatedContemplating != IsSeatedContemplating || Mathf.Abs(lastReportedSlope - _bridgeSlopePitchDeg) >= .5f;
            hint.PrimaryKind = primary;
            hint.SecondaryKind = secondary;
            hint.PrimaryActionLabelZh = primaryLabel;
            hint.PrimaryKeyHint = primaryKey;
            hint.SecondaryActionLabelZh = secondaryLabel;
            hint.SecondaryKeyHint = secondaryKey;
            hint.TargetAgentId = targetId;
            hint.TargetDisplayNameZh = targetName;
            hint.TargetSublineZh = subline;
            hint.CurrentZoneNameZh = CurrentZoneNameZh;
            hint.CurrentFloorIndex = floor;
            hint.SlopePitchDeg = _bridgeSlopePitchDeg;
            hint.IsStrollingWithResident = IsPushingWheelchairStroll;
            hint.IsSeatedContemplating = IsSeatedContemplating;
            hint.HasMemoryCard = hasCard;
            hint.DistanceMeters = distance;
            if (!changed) return;
            lastReportedSlope = _bridgeSlopePitchDeg;
            OnReticleHintChanged?.Invoke(hint);
        }

        private bool IsNearElevator()
        {
            var cabs = binder.Assembler.CurrentManifest.elevators;
            if (cabs == null) return false;
            for (int i = 0; i < cabs.Length; i++)
                if ((PositionXZ - FloorRouteGraph.XZ(cabs[i].lobby_wait_pos)).sqrMagnitude <= 2.6f * 2.6f) return true;
            return false;
        }

        public bool ExecutePrimaryInteract() => ExecuteInteraction(CurrentReticleHint.PrimaryKind);
        public bool ExecuteSecondaryInteract() => ExecuteInteraction(CurrentReticleHint.SecondaryKind);

        private bool ExecuteInteraction(RoleplayInteractKind kind)
        {
            if (!IsActive || riding != null || (dialogue && dialogue.IsSessionOpen)) return false;
            switch (kind)
            {
                case RoleplayInteractKind.TalkToResident:
                case RoleplayInteractKind.InspectMemoryCard:
                    return dialogue && dialogue.TryBeginSession(CurrentReticleHint.TargetAgentId ?? NearbyResidentId, ActiveRole, kind);
                case RoleplayInteractKind.SitForTea:
                    SetSeatedPose(!IsSeatedContemplating);
                    return true;
                case RoleplayInteractKind.PushWheelchairStroll:
                    if (!IsPushingWheelchairStroll) return StartWheelchairStroll(CurrentReticleHint.TargetAgentId);
                    StopWheelchairStroll();
                    return true;
                case RoleplayInteractKind.WaterfrontContemplation:
                    return dialogue && dialogue.TryBeginWaterfrontContemplation(ActiveRole);
                case RoleplayInteractKind.UseElevator:
                    int destination = AdjacentFloor();
                    return RequestElevatorToFloor(destination >= binder.Assembler.FloorCount ? floor - 1 : destination);
                default:
                    return false;
            }
        }

        public void SetSeatedPose(bool seated, float? lookYawDeg = null)
        {
            if (!IsActive) return;
            if (seated) StopWheelchairStroll();
            IsSeatedContemplating = seated;
            if (lookYawDeg.HasValue) targetYaw = lookYawDeg.Value;
            if (seated) velocity = Vector3.zero;
            RefreshNearby();
        }

        private sealed class RendererSet
        {
            private readonly Renderer[] renderers;
            private readonly bool[] enabled;
            private bool hidden;
            public int HiddenFrame = -1;

            public RendererSet(CharacterMotionPresenter presenter)
            {
                renderers = presenter.GetComponentsInChildren<Renderer>(true);
                enabled = new bool[renderers.Length];
            }

            public void Hide(bool value)
            {
                if (value == hidden) return;
                hidden = value;
                for (int i = 0; i < renderers.Length; i++)
                {
                    var renderer = renderers[i];
                    if (!renderer) continue;
                    if (value) enabled[i] = renderer.enabled;
                    renderer.enabled = !value && enabled[i];
                }
            }
        }

        [NonSerialized] private readonly Dictionary<CharacterMotionPresenter, RendererSet> rendererCache =
            new Dictionary<CharacterMotionPresenter, RendererSet>();
        [NonSerialized] private readonly List<CharacterMotionPresenter> retiredPresenters = new List<CharacterMotionPresenter>();
        [NonSerialized] private Transform companion;
        [NonSerialized] private CharacterMotionPresenter strollPresenter;
        [NonSerialized] private string _strollResidentId;
        [NonSerialized] private float companionYaw;
        [NonSerialized] private bool companionPositioned;

        public bool StartWheelchairStroll(string residentAgentId = null)
        {
            if (!IsActive || ActiveRole != RoleplayRole.VisitingFamily || riding != null) return false;
            residentAgentId = residentAgentId ?? NearbyResidentId;
            if (string.IsNullOrEmpty(residentAgentId) || !binder.Assembler.Agents.TryGetValue(residentAgentId, out var presenter) ||
                !presenter || presenter.Role != Role.resident) return false;
            if (IsPushingWheelchairStroll && _strollResidentId == residentAgentId) return true;
            if (!companion)
            {
                const string key = "res_dementia_wheelchair";
                string path = null;
                binder.Assembler.CurrentManifest.character_catalog?.TryGetValue(key, out path);
                if (!assetLibrary) assetLibrary = FindObjectOfType<WardAssetLibrary>();
                var model = assetLibrary ? assetLibrary.ResolveCharacterPrefab(key, path) : null;
                if (!model) return false;
                var instance = Instantiate(model, transform, false);
                instance.name = "Roleplay wheelchair companion";
                WardLayoutBuilder.EnsureBuiltInStandardMaterials(instance, assetLibrary);
                var colliders = instance.GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < colliders.Length; i++) colliders[i].enabled = false;
                companion = instance.transform;
            }
            StopWheelchairStroll();
            IsSeatedContemplating = false;
            _strollResidentId = residentAgentId;
            strollPresenter = presenter;
            IsPushingWheelchairStroll = true;
            companionYaw = yaw;
            CachePresenterRenderers(runtime.CurrentFrame);
            RefreshNearby();
            UpdateCompanion(1f);
            return true;
        }

        public void StopWheelchairStroll()
        {
            if (!IsPushingWheelchairStroll) return;
            IsPushingWheelchairStroll = false;
            _strollResidentId = null;
            if (strollPresenter && rendererCache.TryGetValue(strollPresenter, out var cached)) cached.Hide(false);
            strollPresenter = null;
            companionPositioned = false;
            if (companion) companion.gameObject.SetActive(false);
            if (IsActive) RefreshNearby();
        }

        private void UpdateCompanion(float dt)
        {
            if (!IsPushingWheelchairStroll || !companion) return;
            companionYaw = Mathf.LerpAngle(companionYaw, yaw, 1f - Mathf.Exp(-9f * dt));
            float heading = companionYaw * Mathf.Deg2Rad;
            Vector2 forward = new Vector2(Mathf.Sin(heading), Mathf.Cos(heading));
            Vector2 p = PositionXZ;
            float offset = 1.02f;
            while (offset >= .43f && !navigator.IsClearStep(floor, p, p + forward * offset, room)) offset -= .15f;
            bool visible = offset >= .43f;
            if (companion.gameObject.activeSelf != visible) companion.gameObject.SetActive(visible);
            if (strollPresenter && rendererCache.TryGetValue(strollPresenter, out var cached)) cached.Hide(visible);
            if (!visible)
            {
                companionPositioned = false;
                return;
            }

            Vector2 axle = p + forward * offset;
            float y = navigator.SampleSurfaceElevation(floor, binder.Assembler.GetFloorYOffset(floor), axle, forward, out float slope);
            var position = new Vector3(axle.x, y, axle.y);
            var rotation = Quaternion.Euler(slope, companionYaw, 0f);
            float blend = companionPositioned ? 1f - Mathf.Exp(-18f * dt) : 1f;
            companion.SetPositionAndRotation(Vector3.Lerp(companion.position, position, blend), Quaternion.Slerp(companion.rotation, rotation, blend));
            companionPositioned = true;
        }

        private void CachePresenterRenderers(SimulationFrameDto frame)
        {
            if (frame?.agents == null || !binder || !binder.Assembler) return;
            retiredPresenters.Clear();
            foreach (var pair in rendererCache)
                if (!pair.Key) retiredPresenters.Add(pair.Key);
            for (int i = 0; i < retiredPresenters.Count; i++) rendererCache.Remove(retiredPresenters[i]);
            var agents = frame.agents;
            for (int i = 0; i < agents.Length; i++)
            {
                var agent = agents[i];
                if (agent == null || (agent.role == Role.resident && agent.agent_id != _strollResidentId) ||
                    !binder.Assembler.Agents.TryGetValue(agent.agent_id, out var presenter) || !presenter || rendererCache.ContainsKey(presenter)) continue;
                rendererCache.Add(presenter, new RendererSet(presenter));
            }
        }

        private void RestoreCoLocatedStaffRenderers()
        {
            foreach (var cached in rendererCache.Values) cached.Hide(false);
        }

        private void UpdateCoLocatedStaffVisibility(AgentStateDto[] agents, string suite)
        {
            int frame = Time.frameCount;
            if (ActiveRole == RoleplayRole.Caregiver && agents != null)
                for (int i = 0; i < agents.Length; i++)
                {
                    var agent = agents[i];
                    if (agent == null || agent.role == Role.resident ||
                        !binder.Assembler.Agents.TryGetValue(agent.agent_id, out var presenter) || !presenter ||
                        presenter.VisualFloorIndex != floor || !rendererCache.TryGetValue(presenter, out var cached)) continue;
                    if (!(suite != null && suite == agent.room_id) && (presenter.LogicalPosition - player).sqrMagnitude >= 2.35f * 2.35f) continue;
                    cached.HiddenFrame = frame;
                    cached.Hide(true);
                }
            foreach (var pair in rendererCache)
                if (pair.Key != strollPresenter && pair.Value.HiddenFrame != frame) pair.Value.Hide(false);
        }

        private void Feedback(RoleplayDialogueOutcomeDto outcome)
        {
            if (outcome != null && !(dialogue && dialogue.IsSessionOpen))
                interaction?.ShowDialogueFeedback(outcome.room_id, outcome.mood_delta >= 0);
        }

        public void TriggerCaregiverDialogue(CaregiverDialogueStyle style, string residentId = null)
        {
            if (!IsActive || ActiveRole != RoleplayRole.Caregiver || runtime.CurrentFrame?.agents == null)
                return;
            var target = GameplayDialogueController.FindResident(runtime, residentId ?? NearbyResidentId);
            if (target != null)
                runtime.SubmitRoleplayDialogue(new RoleplayDialogueChoiceDto{player_role = ActiveRole, resident_agent_id = target.agent_id, room_id = target.room_id, style = style});
        }
    }
}
