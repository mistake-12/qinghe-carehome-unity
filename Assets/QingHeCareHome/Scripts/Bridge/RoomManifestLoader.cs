using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using QingHeCareHome.Core;
using QingHeCareHome.Simulation;

namespace QingHeCareHome.Bridge
{
    public static class RoomManifestLoader
    {
        internal static bool Accepts(string version) => version is "1.0.0" or "2.0.0" or "2.1.0" or "3.0.0";

        internal static string LoadedSha256 { get; private set; }

        public static RoomManifestDto Load()
        {
            LoadedSha256 = null;
            var paths = new List<string>();
    #if UNITY_EDITOR
            paths.Add(Path.Combine(Application.dataPath, "QingHeCareHome", "Art", "RoomManifest.json"));
    #endif
            paths.Add(Path.Combine(Application.streamingAssetsPath, "QingHeCareHome", "RoomManifest.json"));
            foreach (var path in paths)
            {
                if (!File.Exists(path)) continue;
                try
                {
                    byte[] bytes = File.ReadAllBytes(path);
                    var manifest = RoomManifestJsonMapper.ReadBytes(bytes);
                    if (manifest?.IsMultiFloorLayout == true)
                    {
                        if (manifest.floors?.Length != 4 || manifest.rooms == null || manifest.rooms.Length < 40 ||
                            manifest.elevators?.Length != 2 || manifest.corridor_graph?.nodes == null ||
                            manifest.corridor_graph.edges == null || manifest.courtyard_restricted_bounds == null)
                            throw new FormatException("Incomplete V2 floor plan at " + path);
                        if (manifest.schema_version == "3.0.0")
                            using (var sha = System.Security.Cryptography.SHA256.Create())
                                LoadedSha256 = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
                        return manifest;
                    }
                    if (manifest?.schema_version == "1.0.0" && manifest.rooms?.Length >= 27 && manifest.floors?.Length > 0 &&
                        manifest.architecture != null && Array.TrueForAll(manifest.rooms, r => r?.bounds != null && r.center?.Length == 2 &&
                            r.doors?.Length > 0 && r.doors[0]?.pos?.Length == 2 && r.anchors != null)) return manifest;
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is FormatException)
                {
                    Debug.LogWarning("Unable to load ward manifest: " + ex.GetType().Name);
                }
            }
            return OfflineWardTopology.BuildDefaultRoomManifest();
        }
    }
}
