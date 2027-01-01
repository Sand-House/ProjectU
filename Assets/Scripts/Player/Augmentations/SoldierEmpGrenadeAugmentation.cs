using UnityEngine;

namespace ProjectU
{
    [CreateAssetMenu(menuName = "ProjectU/Augmentation/Soldier EMP Grenade Card")]
    public sealed class SoldierEmpGrenadeAugmentation : ActionAugmentationBase
    {
        [SerializeField] private ProjectileAttackData empAttack;

        public override bool CanApply(GameObject player)
        {
            var action = FindAction<SoldierSkill1Action>(player);
            return action != null && action.UsesGrenadeProjectile &&
                empAttack != null && empAttack.ProjectilePrefab is ProjectileGrenade &&
                empAttack.CrowdControl.Type == CrowdControlType.Stun && empAttack.CrowdControl.Duration > 0f &&
                empAttack.Damage < action.Attack.Data.Damage;
        }

        public override void Apply(GameObject player) =>
            FindAction<SoldierSkill1Action>(player).ApplyGrenadeChange(empAttack);
    }
}
