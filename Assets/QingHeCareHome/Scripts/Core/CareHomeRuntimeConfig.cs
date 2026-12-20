using UnityEngine;

namespace QingHeCareHome.Core
{
    [CreateAssetMenu(menuName = "QingHe/Runtime Config")]
    public sealed class CareHomeRuntimeConfig : ScriptableObject
    {
        public string httpUrl = "http://127.0.0.1:8765";
        public string wsUrl = "ws://127.0.0.1:8765/ws";
        public DataSourceMode mode = DataSourceMode.Auto;
        public string defaultArm = ArmId.DirectionA_Full;
        public string defaultRegime = RegimeId.regime_1_scarcity;
        public float defaultSpeed = 1f;
        public string replayDirectory;
        public string dreamsDirectory;

        public static CareHomeRuntimeConfig CreateRuntimeDefaults() => CreateInstance<CareHomeRuntimeConfig>();
    }
}
