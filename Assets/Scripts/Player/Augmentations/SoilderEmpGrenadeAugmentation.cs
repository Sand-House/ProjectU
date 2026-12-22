using UnityEngine;

namespace ProjectU
{
    [CreateAssetMenu(menuName = "ProjectU/Augmentation/Soilder EMP Grenade Card")]
    public sealed class SoilderEmpGrenadeAugmentation : ActionAugmentationBase
    {
        [SerializeField] private ProjectileAttackData empAttack;

        public override bool CanApply(GameObject player)
        {
            var action = FindAction<SoilderSkill1Action>(player);
            return action != null && action.UsesGrenadeProjectile &&
                empAttack != null && empAttack.ProjectilePrefab is ProjectileGrenade &&
                empAttack.CrowdControl.Type == CrowdControlType.Stun && empAttack.CrowdControl.Duration > 0f &&
                empAttack.Damage < action.Attack.Data.Damage;
        }

        public override void Apply(GameObject player) =>
            FindAction<SoilderSkill1Action>(player).ApplyGrenadeChange(empAttack);
    }
}
