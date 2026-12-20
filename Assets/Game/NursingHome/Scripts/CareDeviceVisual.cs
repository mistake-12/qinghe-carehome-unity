using UnityEngine;

namespace CareHome
{
    // Rendering only. The sensor state still comes from the simulation's device entity.
    public sealed class CareDeviceVisual : MonoBehaviour
    {
        public string deviceId;
        public SpriteRenderer shell,indicator;
        public void Show(CareDevice device,bool enabled,bool needsVerification)
        {
            if(shell)
            {
                var shellColor=enabled&&device!=null&&device.state!="inactive"?Color.white:new Color(.65f,.68f,.66f);
                if(shell.color!=shellColor)shell.color=shellColor;
            }
            if(!indicator)return;
            var lightColor=!enabled||device==null||device.state=="inactive"?new Color(.5f,.55f,.53f):device.state=="offline"?new Color(.48f,.51f,.54f):
                needsVerification?new Color(.79f,.42f,.36f):new Color(.32f,.59f,.46f);
            if(indicator.color!=lightColor)indicator.color=lightColor;
        }
    }
}
