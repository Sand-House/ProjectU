using UnityEngine;

namespace ProjectU
{
    [DisallowMultipleComponent]
    public sealed class UnitDataContainer : MonoBehaviour
    {
        [SerializeField] private EnemyUnitData unitData;

        public EnemyUnitData UnitData => unitData;
    }
}
