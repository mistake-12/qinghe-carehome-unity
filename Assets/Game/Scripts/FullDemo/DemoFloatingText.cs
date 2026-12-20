using UnityEngine;

namespace BattleCity
{
    public sealed class DemoFloatingText : MonoBehaviour
    {
        public float life=.7f;
        float age;
        TextMesh label;
        void Awake(){label=GetComponent<TextMesh>();}
        void Update(){age+=Time.deltaTime;transform.position+=Vector3.up*Time.deltaTime*.7f;if(label)label.color=new Color(label.color.r,label.color.g,label.color.b,1-age/Mathf.Max(.01f,life));if(age>=life)Destroy(gameObject);}
    }
}
