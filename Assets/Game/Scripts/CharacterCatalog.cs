using System;
using UnityEngine;

namespace BattleCity
{
    [Serializable]
    public sealed class CharacterLook
    {
        public int characterIndex;
        public string displayName;
        public int skinIndex;
        public bool requiresCleanup;
        public Sprite down, up, left, right, ready1, ready2, ready3;
        public bool IsComplete => down && up && left && right && ready1 && ready2 && ready3;
    }
    [CreateAssetMenu(menuName="Battle City/Character Catalog")]
    public sealed class CharacterCatalog : ScriptableObject
    {
        public CharacterLook[] looks;
        public CharacterLook Find(int characterIndex,int skinIndex)
        {
            if(looks==null) return null;
            foreach(var look in looks) if(look.characterIndex==characterIndex && look.skinIndex==skinIndex) return look;
            return null;
        }
    }
}
