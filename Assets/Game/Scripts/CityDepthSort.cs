using UnityEngine;
using UnityEngine.Rendering;

namespace BattleCity
{
    // Buildings, people and tall props MUST share World sorting layer.
    [ExecuteAlways, RequireComponent(typeof(SortingGroup))]
    public sealed class CityDepthSort : MonoBehaviour
    {
        SortingGroup group;
        int lastOrder=int.MinValue;
        void OnEnable() { group = GetComponent<SortingGroup>();if(group)group.sortingLayerName="World";lastOrder=int.MinValue;Apply(); }
        void LateUpdate() { Apply(); }
        void Apply()
        {
            if (!group) return;
            int order=Mathf.RoundToInt(-transform.position.y * 100);
            if(order!=lastOrder){group.sortingOrder=order;lastOrder=order;}
        }
    }
}
