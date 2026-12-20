using System;
using System.IO;
using QingHeCareHome.Core;
using UnityEngine;

namespace QingHeCareHome.World
{
    [DisallowMultipleComponent]
    public sealed class CinemaDirectorController : MonoBehaviour
    {
        [NonSerialized] private ICareHomeRuntimeService runtime;
        public bool IsTourActive { get; private set; }

        public bool IsPhotoModeActive { get; private set; }

        public event Action<bool> OnTourStateChanged;
        public event Action<bool> OnPhotoModeChanged;
        public event Action<string> OnPhotoCaptured;
        [NonSerialized] private Camera cam;
        [NonSerialized] private DioramaCameraController rig;
        [NonSerialized] private WardDioramaAssembler assembler;
        [NonSerialized] private DioramaLightingController lightingRig;
        [NonSerialized] private DreamscapeTheaterController theater;
        [NonSerialized] private RoleplayController roleplay;
        [NonSerialized] private InfiniteWhiteCityRenderer cityRenderer;

        private void ResolvePeers()
        {
            if (!rig) rig = FindObjectOfType<DioramaCameraController>();
            if (rig) cam = rig.ControlledCamera;
            if (!cam) cam = Camera.main;
            if (!assembler) assembler = FindObjectOfType<WardDioramaAssembler>();
            if (!lightingRig) lightingRig = FindObjectOfType<DioramaLightingController>();
            if (!theater) theater = FindObjectOfType<DreamscapeTheaterController>();
            if (!roleplay) roleplay = FindObjectOfType<RoleplayController>();
            if (!cityRenderer) cityRenderer = FindObjectOfType<InfiniteWhiteCityRenderer>();
        }
        [NonSerialized] private int shot, previousFloor, photoFrame = -1;
        [NonSerialized] private float clock;
        [NonSerialized] private FloorViewMode previousView;
        [NonSerialized] private DioramaLightingPreset previousLight;
        [NonSerialized] private float? previousMinute;
        [NonSerialized] private Vector3 savedPosition, entry, focus, suite, conservatory;
        [NonSerialized] private Quaternion savedRotation, entryRotation;
        [NonSerialized] private bool savedOrtho;
        [NonSerialized] private float savedSize, savedFov, savedNear;
        internal bool PhotoKeyConsumed => IsPhotoModeActive || photoFrame == Time.frameCount;
        public void SetTourActive(bool active)
        {
            if (IsTourActive == active)
                return;
            if (!active)
            {
                StopTour(true);
                return;
            }

            ResolvePeers();
            if (!cam || !assembler)
                return;
            if (roleplay && roleplay.IsActive)
                roleplay.ExitRoleplay();
            roleplay?.CompleteCameraReturn();
            runtime = WorldRuntimeLookup.Resolve();
            previousView = assembler.ActiveViewMode;
            previousFloor = assembler.SelectedFloorIndex;
            previousLight = lightingRig ? lightingRig.ActivePreset : DioramaLightingPreset.FollowSimulation;
            previousMinute = lightingRig && previousLight == DioramaLightingPreset.FollowSimulation && lightingRig.IsTimeOverrideActive ? lightingRig.CurrentMinuteOfDay : (float? )null;
            savedPosition = cam.transform.position;
            savedRotation = cam.transform.rotation;
            savedOrtho = cam.orthographic;
            savedSize = cam.orthographicSize;
            savedFov = cam.fieldOfView;
            savedNear = cam.nearClipPlane;
            suite = new Vector3(23, 1, -7);
            conservatory = new Vector3(0, 12, -14);
            bool foundSuite = false;
            foreach (var room in assembler.RoomLayouts.Values)
            {
                if (!foundSuite && room.FloorIndex == 0 && room.HasBedsideLamp)
                {
                    suite = room.BedsideLampAnchor;
                    suite.y = 1.1f;
                    foundSuite = true;
                }

                if (room.FloorIndex == 3 && (room.RoomId=="F4_living_room" || room.RoomId.IndexOf("conservatory", StringComparison.OrdinalIgnoreCase) >= 0 || (room.RoomType ?? "").IndexOf("conservatory", StringComparison.OrdinalIgnoreCase) >= 0))
                    conservatory = room.Bounds.CenterOnFloor(11.6f);
            }

            foreach (var room in assembler.CurrentManifest?.rooms ?? Array.Empty<RoomDefinitionDto>())
            {
                if (room.floor_index != 0 || !room.room_id.StartsWith("R", StringComparison.OrdinalIgnoreCase))
                    continue;
                FurnitureAnchorDto card = null;
                if (room.anchors != null)
                {
                    foreach (FurnitureAnchorDto candidate in room.anchors)
                    {
                        if (candidate?.pos?.Length >= 3 && (candidate.asset_key ?? "").IndexOf("card_stand", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            card = candidate;
                            break;
                        }
                    }
                }
                if (card == null)
                    continue;
                suite = new Vector3((float)card.pos[0], (float)card.pos[1] + .3f, (float)card.pos[2]);
                break;
            }

            IsTourActive = true;
            if (runtime != null)
            {
                runtime.Events.ExperienceModeChanged += HandleMode;
                runtime.Events.RaiseExperienceModeChanged(ExperienceMode.CinemaTour);
            }

            rig?.SetExternalCameraControl(true);
            cam.orthographic = false;
            cam.fieldOfView = 46;
            cam.nearClipPlane = .1f;
            BeginShot(0);
            OnTourStateChanged?.Invoke(true);
        }

        private void HandleMode(ExperienceMode mode)
        {
            if (mode != ExperienceMode.CinemaTour)
                StopTour(false);
        }

        private void StopTour(bool publish)
        {
            if (!IsTourActive)
                return;
            IsTourActive = false;
            if (runtime != null)
                runtime.Events.ExperienceModeChanged -= HandleMode;
            theater?.SetCinematicAtmosphere(false);
            assembler.SetViewMode(previousView, previousFloor);
            lightingRig?.SetLightingPreset(previousLight);
            if (previousMinute.HasValue)
                lightingRig?.SetManualTimeOfDayOverride(previousMinute);
            cam.transform.SetPositionAndRotation(savedPosition, savedRotation);
            cam.orthographic = savedOrtho;
            cam.orthographicSize = savedSize;
            cam.fieldOfView = savedFov;
            cam.nearClipPlane = savedNear;
            rig?.SetExternalCameraControl(false);
            if (publish)
                runtime?.Events.RaiseExperienceModeChanged(ExperienceMode.Diorama);
            OnTourStateChanged?.Invoke(false);
        }

        private void BeginShot(int index)
        {
            shot = index;
            clock = 0;
            entry = cam.transform.position;
            entryRotation = cam.transform.rotation;
            focus = shot == 1 ? new Vector3(0, 1.4f, 11) : shot == 3 ? suite : shot == 4 ? conservatory : new Vector3(0, 5, 0);
            assembler.SetViewMode(shot == 2 || shot == 3 ? FloorViewMode.StackedCutaway : FloorViewMode.FullBuilding, 0);
            lightingRig?.SetLightingPreset(shot == 5 ? DioramaLightingPreset.WarmNight : shot == 0 ? DioramaLightingPreset.GoldenDusk : DioramaLightingPreset.Morning);
            theater?.SetCinematicAtmosphere(shot == 5);
        }

        private static readonly Vector3[] ShotOffsets = {new Vector3(130, 100, 170), new Vector3(9, 8, 15), new Vector3(-42, 37, 48), new Vector3(1.7f, 1.1f, 2), new Vector3(10, 6, 12), new Vector3(35, 28, 48)};
        private void LateUpdate()
        {
            if (IsPhotoModeActive && photoFrame != Time.frameCount && (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.H)))
            {
                SetPhotoMode(false);
                return;
            }

            if (!IsTourActive)
                return;
            if (!PhotoKeyConsumed && (Input.GetKeyDown(KeyCode.Escape) || Input.GetMouseButtonDown(1)))
            {
                SetTourActive(false);
                return;
            }

            clock += Time.unscaledDeltaTime;
            const float duration = 8;
            float t = Mathf.Clamp01(clock / duration);
            if (shot == 2)
            {
                int section = Mathf.Min(assembler.FloorCount - 1, Mathf.FloorToInt(t * 4));
                if (section != assembler.SelectedFloorIndex)
                    assembler.SetViewMode(FloorViewMode.StackedCutaway, section);
                focus.y = Mathf.Lerp(0, 9.6f, t);
            }

            var offset = ShotOffsets[shot];
            Vector3 end = focus + offset;
            Vector3 a = Vector3.Lerp(entry, end, .42f) + Vector3.up * Mathf.Min(14, Vector3.Distance(entry, end) * .15f);
            Vector3 b = focus + Quaternion.Euler(0, -14, 0) * offset * 1.14f;
            float u = Mathf.SmoothStep(0, 1, t), v = 1 - u;
            Vector3 p = v * v * v * entry + 3 * v * v * u * a + 3 * v * u * u * b + u * u * u * end;
            var look = Quaternion.LookRotation(focus - p);
            cam.transform.SetPositionAndRotation(p, Quaternion.Slerp(entryRotation, look, Mathf.SmoothStep(0, 1, t * 3)));
            if (t >= 1)
                BeginShot((shot + 1) % ShotOffsets.Length);
        }

        public void SetPhotoMode(bool active)
        {
            if (IsPhotoModeActive == active)
                return;
            runtime ??= WorldRuntimeLookup.Resolve();
            IsPhotoModeActive = active;
            photoFrame = Time.frameCount;
            runtime?.Events.RaisePhotoModeChanged(active);
            OnPhotoModeChanged?.Invoke(active);
        }

        private void OnDisable()
        {
            SetTourActive(false);
            SetPhotoMode(false);
            runtime = null;
        }

        public string CapturePhotoPng(int width = 1920, int height = 1080, string outputPath = null)
        {
            ResolvePeers();
            var camera = cam;
            if (camera == null || width <= 0 || height <= 0 || width > SystemInfo.maxTextureSize || height > SystemInfo.maxTextureSize)
                return null;
            var oldTarget = camera.targetTexture;
            var oldActive = RenderTexture.active;
            bool hdr = camera.allowHDR;
            int mask = camera.cullingMask;
            RenderTexture resolved = null;
            RenderTexture target = null;
            Texture2D pixels = null;
            string path;
            try
            {
                path = Path.GetFullPath(outputPath ?? Path.Combine(Application.persistentDataPath, "QingHePhotos", "qinghe_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fffffff") + ".png"));
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.DefaultHDR);
                camera.allowHDR = true;
                int ui = LayerMask.NameToLayer("UI");
                if (ui >= 0)
                    camera.cullingMask &= ~(1 << ui);
                camera.targetTexture = target;
                // A HUD capture may run before LateUpdate submits the architectural instances.
                cityRenderer?.SubmitForCurrentFrame();
                assembler?.SubmitInstancedBatchesForCurrentFrame();
                camera.Render();
                resolved = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                Graphics.Blit(target, resolved);
                RenderTexture.active = resolved;
                pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
                pixels.Apply(false, false);
                File.WriteAllBytes(path, pixels.EncodeToPNG());
            }
            catch (Exception ex)when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is UnityException || ex is NotSupportedException || ex is System.Security.SecurityException)
            {
                Debug.LogWarning("Photo capture failed: " + ex.Message);
                return null;
            }
            finally
            {
                camera.allowHDR = hdr;
                camera.cullingMask = mask;
                camera.targetTexture = oldTarget;
                RenderTexture.active = oldActive;
                if (target != null)
                    RenderTexture.ReleaseTemporary(target);
                if (resolved != null)
                    RenderTexture.ReleaseTemporary(resolved);
                if (pixels != null)
                    Destroy(pixels);
            }

            OnPhotoCaptured?.Invoke(path);
            return path;
        }
    }
}
