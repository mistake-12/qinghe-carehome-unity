using UnityEngine;

namespace BattleCity
{
    // Prototype visual occlusion only. Future AI must query its own line of sight.
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class CitySight : MonoBehaviour
    {
        public CityDemoSettings settings;
        public Transform target;
        const int Rays = 512;
        Mesh mesh;
        Material material;
        Vector3[] vertices = new Vector3[(Rays + 1) * 2];
        Color[] colors = new Color[(Rays + 1) * 2];
        int[] triangles = new int[Rays * 6];
        void Awake()
        {
            mesh = new Mesh { name = "Corner occlusion" };
            GetComponent<MeshFilter>().sharedMesh = mesh;
            material = new Material(Shader.Find("Sprites/Default"));
            var renderer = GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material; renderer.sortingLayerName = "Foreground";
            for (int i=0; i<Rays; i++)
            {
                int t=i*6, v=i*2;
                triangles[t]=v; triangles[t+1]=v+1; triangles[t+2]=v+2;
                triangles[t+3]=v+1; triangles[t+4]=v+3; triangles[t+5]=v+2;
            }
        }
        void LateUpdate()
        {
            GetComponent<MeshRenderer>().enabled = settings.cornerOcclusion;
            if (!settings.cornerOcclusion || !target) return;
            Vector2 origin = target.position;
            float radius = settings.WorldSize.magnitude;
            for (int i=0; i<=Rays; i++)
            {
                float angle = i * Mathf.PI * 2 / Rays;
                Vector2 direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                var hit = Physics2D.Raycast(origin, direction, radius, 1 << 8);
                float distance = hit.collider ? hit.distance + .08f : radius;
                vertices[i*2] = origin + direction * distance;
                vertices[i*2+1] = origin + direction * radius;
                colors[i*2] = colors[i*2+1] = new Color(.025f,.035f,.065f,settings.occlusionOpacity);
            }
            mesh.vertices=vertices; mesh.colors=colors; mesh.triangles=triangles; mesh.RecalculateBounds();
        }
        void OnDestroy() { if (mesh) Destroy(mesh); if (material) Destroy(material); }
    }
}
