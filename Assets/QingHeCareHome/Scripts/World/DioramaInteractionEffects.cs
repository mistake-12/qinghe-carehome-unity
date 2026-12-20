using System;
using System.Collections.Generic;
using UnityEngine;

namespace QingHeCareHome.World
{
    /// <summary>
    /// Coordinates world hover/click raycasting across 1F–4F cutaway layers and drives
    /// DioramaGroundVisuals (hover room outline, selected character ground halo, call-bell &
    /// micro-round ripples) strictly gated by UI Toolkit pointer hit-testing.
    /// </summary>
    public sealed class DioramaInteractionEffects : MonoBehaviour
    {
        [SerializeField] private Camera _worldCamera;
        [SerializeField] private float _outlineHeight = 0.045f;
        [SerializeField] private float _outlineLineWidth = 0.075f;

        [field: NonSerialized] public event Action<string> OnRoomHovered;
        [field: NonSerialized] public event Action<string> OnRoomClicked;
        [field: NonSerialized] public event Action<string> OnAgentClicked;
        [field: NonSerialized] public event Action<RoleplayDropTarget> OnWorldDoubleClickDropRequested;

        [NonSerialized] private readonly RaycastHit[] _raycastHits = new RaycastHit[48];
        [NonSerialized] private float _lastWorldClickTime = -10f;
        [NonSerialized] private Vector3 _lastWorldClickScreenPos;
        [NonSerialized] private string _lastClickedTargetKey;
        [NonSerialized] private float _nextPeerLookupTime;
        [NonSerialized] private WorldBridgeBinder _binder;
        [NonSerialized] private Camera _fallbackCamera;

        public void SimulateDoubleClickDrop(RoleplayDropTarget target) => OnWorldDoubleClickDropRequested?.Invoke(target);

        [NonSerialized] private readonly Dictionary<string, WardRoomVisualRig> _rooms = new Dictionary<string, WardRoomVisualRig>(StringComparer.OrdinalIgnoreCase);

        [NonSerialized] private DioramaGroundVisuals _groundVisuals;
        [NonSerialized] private Func<bool> _isPointerOverUi;
        [NonSerialized] private Func<int, bool> _isFloorVisible;
        [NonSerialized] private Func<int, float> _floorYResolver;
        [NonSerialized] private Func<int, Vector3> _floorOffsetResolver;
        [NonSerialized] private Action<int> _onExplodedFloorClicked;
        [NonSerialized] private Transform _selectedAgentTransform;
        [NonSerialized] private IReadOnlyList<RoomDynamicState> _lastRoomStates;
        [NonSerialized] private string _hoveredRoomId;
        [NonSerialized] private float _animTime;
        [NonSerialized] private bool _pointerDownOnWorld;
        [NonSerialized] private Vector3 _pointerDownPos;

        [field: NonSerialized] internal bool DioramaPickingEnabled { get; set; } = true;
        public bool IsPointerOverUi => _isPointerOverUi?.Invoke() ?? false;
        [NonSerialized] private float feedbackEnd;
        [NonSerialized] private Vector3 feedbackAnchor;
        [NonSerialized] private Color feedbackColor;
        public void ShowDialogueFeedback(string roomId,bool warm)
        {
            if (roomId == null || !_rooms.TryGetValue(roomId,out var room)) return;
            feedbackAnchor = room.Layout.Bounds.CenterOnFloor(ResolveFloorY(room.FloorIndex)+.06f)+ResolveFloorOffset(room.FloorIndex);
            feedbackColor = warm ? new Color(1,.76f,.35f) : new Color(.93f,.34f,.18f);
            feedbackEnd = Time.unscaledTime+1.65f;
        }
        public string HoveredRoomId => _hoveredRoomId;

        private void Awake()
        {
            _groundVisuals = new DioramaGroundVisuals(transform, _outlineLineWidth);
        }

        private void OnDestroy()
        {
            _groundVisuals?.Dispose();
        }

        private void Update()
        {
            _animTime += Time.deltaTime;
            if (DioramaPickingEnabled) UpdateHoverAndClickSelection();
            else
            {
                _pointerDownOnWorld = false;
                _lastWorldClickTime = -10f;
                if (_hoveredRoomId != null) SetHoveredRoom(null);
            }
            RefreshHoveredOutlineTransform();
            _groundVisuals?.UpdateSelectionHalo(_selectedAgentTransform, _animTime);
            if (feedbackEnd>Time.unscaledTime) _groundVisuals?.ActivateRipple(15,feedbackAnchor,feedbackColor);
            else if(feedbackEnd>0) { feedbackEnd=0; SyncRoomRipples(_lastRoomStates); }
            _groundVisuals?.AnimateRipples(_animTime);
        }

        public void SetCamera(Camera cam)
        {
            _worldCamera = cam;
        }

        public void SetPointerOverUiGate(Func<bool> gate)
        {
            _isPointerOverUi = gate;
        }

        public void SetFloorResolvers(
            Func<int, bool> isFloorVisible,
            Func<int, float> floorYResolver,
            Func<int, Vector3> floorOffsetResolver = null,
            Action<int> onExplodedFloorClicked = null)
        {
            _isFloorVisible = isFloorVisible;
            _floorYResolver = floorYResolver;
            _floorOffsetResolver = floorOffsetResolver;
            _onExplodedFloorClicked = onExplodedFloorClicked;
        }

        public void NotifyFloorCutawayChanged()
        {
            if (!string.IsNullOrEmpty(_hoveredRoomId)
                && _rooms.TryGetValue(_hoveredRoomId, out WardRoomVisualRig rig)
                && rig != null
                && !CheckFloorVisible(rig.FloorIndex))
            {
                SetHoveredRoom(null);
            }

            if (_lastRoomStates != null)
            {
                SyncRoomRipples(_lastRoomStates);
            }
        }

        public void RegisterRoom(WardRoomVisualRig rig)
        {
            if (rig != null && !string.IsNullOrEmpty(rig.RoomId))
            {
                _rooms[rig.RoomId] = rig;
            }
        }

        public void ClearRooms()
        {
            _rooms.Clear();
            _lastRoomStates = null;
            SetHoveredRoom(null);
            _groundVisuals?.ClearRipples();
        }

        public void SetSelectedAgent(Transform agentTransform)
        {
            _selectedAgentTransform = agentTransform;
            _groundVisuals?.UpdateSelectionHalo(_selectedAgentTransform, _animTime);
        }

        public void PulseRoomHighlight(string roomId)
        {
            if (!string.IsNullOrEmpty(roomId))
            {
                SetHoveredRoom(roomId);
            }
        }

        /// <summary>
        /// Refreshes active 3D floor ripples for call bells (Terracotta) and proactive micro-rounds (Sage),
        /// strictly filtered to currently visible floors so hidden upper floors never emit ghost ripples.
        /// </summary>
        public void SyncRoomRipples(IReadOnlyList<RoomDynamicState> roomStates)
        {
            _lastRoomStates = roomStates;
            if (_groundVisuals == null)
            {
                return;
            }

            _groundVisuals.ClearRipples();
            if (roomStates == null)
            {
                return;
            }

            int used = 0;
            for (int i = 0; i < roomStates.Count; i++)
            {
                RoomDynamicState st = roomStates[i];
                bool isBell = st.CallBell || st.DoorLight == "call_bell" || st.DoorLight == "critical_bell";
                bool isRound = !isBell && st.DoorLight == "proactive_round";
                if (!isBell && !isRound)
                {
                    continue;
                }

                if (!_rooms.TryGetValue(st.RoomId, out WardRoomVisualRig rig) || rig == null || rig.Layout == null)
                {
                    continue;
                }

                if (!CheckFloorVisible(rig.Layout.FloorIndex))
                {
                    continue;
                }

                Vector3 anchor = isBell ? rig.Layout.CallBellAnchor : rig.Layout.Bounds.CenterOnFloor(0f);
                Vector3 floorOffset = ResolveFloorOffset(rig.Layout.FloorIndex);
                anchor.x += floorOffset.x;
                anchor.y = ResolveFloorY(rig.Layout.FloorIndex) + floorOffset.y + 0.042f;
                anchor.z += floorOffset.z;
                Color color = isBell ? WardSpatialConstants.TerracottaAccent : WardSpatialConstants.SageAccent;

                if (!_groundVisuals.ActivateRipple(used, anchor, color))
                {
                    break;
                }

                used++;
            }
        }

        private void UpdateHoverAndClickSelection()
        {
            if (!_worldCamera && !_fallbackCamera && Time.unscaledTime >= _nextPeerLookupTime)
            {
                _nextPeerLookupTime = Time.unscaledTime + 2f;
                _fallbackCamera = Camera.main;
            }
            Camera cam = _worldCamera ? _worldCamera : _fallbackCamera;
            if (cam == null)
            {
                return;
            }

            if (_isPointerOverUi != null && _isPointerOverUi())
            {
                _pointerDownOnWorld = false;
                _lastWorldClickTime = -10f;
                if (!string.IsNullOrEmpty(_hoveredRoomId))
                {
                    SetHoveredRoom(null);
                }
                return;
            }

            Ray ray = cam.ScreenPointToRay(Input.mousePosition);
            int hitCount = Physics.RaycastNonAlloc(ray, _raycastHits, 260f);

            CharacterMotionPresenter hitAgent = null;
            WardRoomVisualRig hitRoom = null;
            float bestAgentDist = float.MaxValue;
            float bestRoomDist = float.MaxValue;

            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _raycastHits[i].collider;
                if (col == null) continue;

                CharacterMotionPresenter agent = col.GetComponentInParent<CharacterMotionPresenter>();
                if (agent != null && agent.gameObject.activeInHierarchy && _raycastHits[i].distance < bestAgentDist)
                {
                    hitAgent = agent;
                    bestAgentDist = _raycastHits[i].distance;
                }

                WardRoomVisualRig room = col.GetComponentInParent<WardRoomVisualRig>();
                if (room != null
                    && room.gameObject.activeInHierarchy
                    && CheckFloorVisible(room.FloorIndex)
                    && _raycastHits[i].distance < bestRoomDist)
                {
                    hitRoom = room;
                    bestRoomDist = _raycastHits[i].distance;
                }
            }

            string nextHoverRoom = hitRoom != null ? hitRoom.RoomId : null;
            if (nextHoverRoom != _hoveredRoomId)
            {
                SetHoveredRoom(nextHoverRoom);
            }

            if (Input.GetMouseButtonDown(0))
            {
                _pointerDownOnWorld = !Input.GetKey(KeyCode.LeftAlt) && !Input.GetKey(KeyCode.RightAlt);
                _pointerDownPos = Input.mousePosition;
            }
            else if (Input.GetMouseButtonUp(0) && _pointerDownOnWorld)
            {
                _pointerDownOnWorld = false;
                if ((Input.mousePosition - _pointerDownPos).sqrMagnitude <= 36f)
                {
                    string targetKey = hitAgent ? hitAgent.AgentId : hitRoom ? hitRoom.RoomId : GameplaySpatialNavigator.Courtyard;
                    Vector3 screenPos = Input.mousePosition;
                    bool doubleClick = targetKey == _lastClickedTargetKey && Time.unscaledTime - _lastWorldClickTime <= .36f &&
                        (screenPos - _lastWorldClickScreenPos).sqrMagnitude <= 196f;
                    if (doubleClick)
                    {
                        _lastWorldClickTime = -10f;
                        if (RequestDrop(ray, hitAgent, hitRoom)) return;
                    }
                    else
                    {
                        _lastClickedTargetKey = targetKey;
                        _lastWorldClickTime = Time.unscaledTime;
                        _lastWorldClickScreenPos = screenPos;
                    }

                    if (hitAgent != null)
                    {
                        SetSelectedAgent(hitAgent.transform);
                        OnAgentClicked?.Invoke(hitAgent.AgentId);
                    }
                    else if (hitRoom != null)
                    {
                        _onExplodedFloorClicked?.Invoke(hitRoom.FloorIndex);
                        OnRoomClicked?.Invoke(hitRoom.RoomId);
                    }
                }
            }
        }

        private bool RequestDrop(Ray ray, CharacterMotionPresenter agent, WardRoomVisualRig room)
        {
            if (!_binder) _binder = FindObjectOfType<WorldBridgeBinder>();
            var assembler = _binder ? _binder.Assembler : null;
            var navigator = assembler ? GameplaySpatialNavigator.ForManifest(assembler.CurrentManifest, _binder.FloorRouteGraph, assembler.CampusBounds.size.z) : null;
            if (agent)
            {
                int floor = agent.VisualFloorIndex;
                string roomId = agent.CurrentRoomId;
                bool isPark = floor == 0 && (string.IsNullOrEmpty(roomId) || roomId == GameplaySpatialNavigator.Courtyard);
                Vector3 pos = agent.LogicalPosition;
                string zone = GameplaySpatialNavigator.DescribeZoneStatic(floor, roomId, new Vector2(pos.x, pos.z));
                SimulateDoubleClickDrop(new RoleplayDropTarget(roomId, agent.AgentId, zone, floor, pos, isPark));
                return true;
            }
            if (room)
            {
                int floor = room.FloorIndex;
                Vector3 center = room.Layout != null ? room.Layout.Bounds.CenterOnFloor(ResolveFloorY(floor)) : room.transform.position;
                SimulateDoubleClickDrop(new RoleplayDropTarget(room.RoomId, null, room.Layout?.DisplayName ?? room.RoomId, floor, center, false));
                return true;
            }

            var plane = new Plane(Vector3.up, Vector3.zero);
            if (navigator == null || !plane.Raycast(ray, out float distance) || distance <= 0f || distance >= 420f) return false;
            Vector3 hit = ray.GetPoint(distance);
            if (Mathf.Abs(hit.x) > 88.5f || hit.z < -73.5f || hit.z > 67.5f) return false;
            var p = navigator.ResolveNearestWalkablePoint(0, new Vector2(hit.x, hit.z), GameplaySpatialNavigator.Courtyard);
            float y = navigator.SampleSurfaceElevation(0, ResolveFloorY(0), p, Vector2.zero, out _);
            string outdoorZone = navigator.ResolveZoneDisplayNameZh(0, GameplaySpatialNavigator.Courtyard, p);
            SimulateDoubleClickDrop(new RoleplayDropTarget(GameplaySpatialNavigator.Courtyard, null, outdoorZone, 0, new Vector3(p.x, y, p.y), true));
            return true;
        }

        private void SetHoveredRoom(string roomId)
        {
            _hoveredRoomId = roomId;
            OnRoomHovered?.Invoke(roomId);

            if (_groundVisuals == null)
            {
                return;
            }

            if (string.IsNullOrEmpty(roomId)
                || !_rooms.TryGetValue(roomId, out WardRoomVisualRig rig)
                || rig == null
                || rig.Layout == null
                || !CheckFloorVisible(rig.Layout.FloorIndex))
            {
                _groundVisuals.HideHoverRoomOutline();
                return;
            }

            RefreshHoveredOutlineTransform();
        }

        private void RefreshHoveredOutlineTransform()
        {
            if (_groundVisuals == null || string.IsNullOrEmpty(_hoveredRoomId))
            {
                return;
            }

            if (!_rooms.TryGetValue(_hoveredRoomId, out WardRoomVisualRig rig)
                || rig == null
                || rig.Layout == null
                || !CheckFloorVisible(rig.Layout.FloorIndex))
            {
                _groundVisuals.HideHoverRoomOutline();
                return;
            }

            Vector3 floorOffset = ResolveFloorOffset(rig.Layout.FloorIndex);
            RoomBoundsSpec shifted = new RoomBoundsSpec
            {
                XMin = rig.Layout.Bounds.XMin + floorOffset.x,
                XMax = rig.Layout.Bounds.XMax + floorOffset.x,
                ZMin = rig.Layout.Bounds.ZMin + floorOffset.z,
                ZMax = rig.Layout.Bounds.ZMax + floorOffset.z
            };
            float y = ResolveFloorY(rig.Layout.FloorIndex) + floorOffset.y + _outlineHeight;
            _groundVisuals.ShowHoverRoomOutline(shifted, y);
        }

        private bool CheckFloorVisible(int floorIndex)
        {
            return _isFloorVisible == null || _isFloorVisible(floorIndex);
        }

        private float ResolveFloorY(int floorIndex)
        {
            return _floorYResolver != null
                ? _floorYResolver(floorIndex)
                : Mathf.Max(0, floorIndex) * WardSpatialConstants.FloorHeightMeters;
        }

        private Vector3 ResolveFloorOffset(int floorIndex)
        {
            return _floorOffsetResolver != null ? _floorOffsetResolver(floorIndex) : Vector3.zero;
        }
    }
}
