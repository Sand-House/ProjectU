using AYellowpaper.SerializedCollections;
using UnityEngine;

namespace ProjectU
{
    public enum EffectType
    {
        LandingPlasma = 0,
        StunStars = 1,
        PulseRifle = 2,
        SlayerImpact = 3,
        SlayerCharge = 4,
        VanguardBeam = 5,
        VanguardSpinSlash = 6,
        VanguardForwardSlash = 7,
        VanguardGroundSlam = 8
    }

    [CreateAssetMenu(menuName = "ProjectU/Effects/Catalog")]
    public sealed class EffectCatalog : ScriptableObject
    {
        [SerializeField, SerializedDictionary("Effect Type", "Effect Prefab")]
        private SerializedDictionary<EffectType, EffectBase> prefabs = new SerializedDictionary<EffectType, EffectBase>();

        public bool TryGetPrefab(EffectType type, out EffectBase prefab)
        {
            prefab = null;
            return prefabs != null && prefabs.TryGetValue(type, out prefab) && prefab != null;
        }
    }
}
