using UnityEngine;

namespace BattleCity
{
    [CreateAssetMenu(menuName = "Battle City/Demo Settings")]
    public sealed class CityDemoSettings : ScriptableObject
    {
        [Header("Layout (rebuild scene after editing)")]
        [Range(.65f, 1.5f)] public float layoutScale = 1;
        public Vector2 mapSize = new Vector2(112, 80);
        [Range(4, 10)] public float mainRoadWidth = 6;
        [Range(2, 5)] public float alleyWidth = 3;
        [Header("Movement / camera (live tuning)")]
        [Min(.1f)] public float moveSpeed = 2.2f;
        [Min(3)] public float cameraSize = 8;
        [Min(.01f)] public float cameraSmoothTime = .15f;
        public Vector2 cameraLookAhead = new Vector2(0, 1.5f);
        [Header("Prototype visibility")]
        public bool cornerOcclusion = false;
        [Range(0, 1)] public float occlusionOpacity = .88f;
        public Vector2 WorldSize => mapSize * layoutScale;
    }
}
