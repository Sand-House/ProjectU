using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace ProjectU.Editor
{
    // Attack-slot regression fixtures stay independent of the Soldier demo skills.
    public sealed class PlayerActionAttackProbe : PlayerAttackActionBase
    {
        public PlayerActionSlot ActionSlot { get; set; } = PlayerActionSlot.None;
        public override PlayerActionSlot Slot => ActionSlot;
    }

    // Fixture construction only: legacy test data copies identify timing presets for their actions.
    // These presets are never serialized into AttackData and are not used by runtime code.
    internal static class PlayerActionValidationUtility
    {
        private static readonly string[] timingFields = { "windupTime", "recoveryTime", "cooldown", "repeatWhileHeld" };
        private static readonly Dictionary<AttackDataBase, Dictionary<string, object>> presets = new Dictionary<AttackDataBase, Dictionary<string, object>>();

        // Older generic attack/input regressions exercise a second weapon, not ADS.
        // Replace only their unsaved Play-mode binding; the saved scene keeps ADS.
        public static void UseSecondaryAttackFixture(PlayerCombat combat)
        {
            if (!(combat.GetAction(PlayerActionSlot.SecondaryFire) is SoilderSecondaryFireAction)) return;
            bool wasEnabled = combat.enabled;
            combat.enabled = false;
            var grenade = (ProjectileAttack)combat.GetComponent<PlayerActionContainer>().GetAction<SoilderSkill1Action>().Attack;
            var attack = new ProjectileAttack { Pool = grenade.Pool };
            SetDirect(attack, "data", AssetDatabase.LoadAssetAtPath<ProjectileAttackData>("Assets/Data/Attacks/TempSecondaryFire.asset"));
            SetDirect(attack, "origin", grenade.Origin);
            var action = (PlayerActionAttackProbe)AddAction<PlayerActionAttackProbe>(combat.gameObject, attack);
            action.ActionSlot = PlayerActionSlot.SecondaryFire;
            SetDirect(action, "recoveryTime", 0.5f);
            SetDirect(action, "repeatWhileHeld", true);
            SetDirect(combat.GetBinding(PlayerActionSlot.SecondaryFire), "action", action);
            combat.enabled = wasEnabled;
        }

        internal static T AddAction<T>(GameObject actor, AttackBase attack = null) where T : ActionBase, new()
        {
            var action = new T();
            if (attack != null)
            {
                if (attack.Origin == null) SetDirect(attack, "origin", actor.transform);
                SetDirect(action, "attack", attack);
            }
            ActionContainerBase container = actor.GetComponent<ActionContainerBase>();
            if (container == null)
                container = action is EnemyActionBase ? actor.AddComponent<EnemyActionContainer>() : actor.AddComponent<PlayerActionContainer>();
            Register(container, action);
            return action;
        }

        internal static T CreateAttack<T>(GameObject actor, PlayerActionSlot slot = PlayerActionSlot.PrimaryFire)
            where T : AttackBase, new()
        {
            var attack = new T();
            AddAction<PlayerActionAttackProbe>(actor, attack).ActionSlot = slot;
            return attack;
        }

        internal static void RemoveAction(ActionBase action) => ChangeRegistration(action.Container, "RemoveAction", action);

        private static void Register(ActionContainerBase container, ActionBase action) => ChangeRegistration(container, "AddAction", action);

        private static void ChangeRegistration(ActionContainerBase container, string method, ActionBase action) =>
            typeof(ActionContainerBase).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(container, new object[] { action });

        internal static void SetReplacement(PlayerActionBinding binding, ActionReplacementAugmentation card, PlayerActionBase action)
        {
            FieldInfo replacements = FindField(typeof(PlayerActionBinding), "replacements");
            var entryType = replacements.FieldType.GetElementType();
            var entries = Array.CreateInstance(entryType, card != null ? 1 : 0);
            if (card != null)
            {
                object entry = Activator.CreateInstance(entryType);
                SetDirect(entry, "card", card);
                SetDirect(entry, "action", action);
                entries.SetValue(entry, 0);
            }
            replacements.SetValue(binding, entries);
        }

        private static IEnumerable<PlayerAttackActionBase> ActionsFor(AttackDataBase data)
            => UnityEngine.Object.FindObjectsByType<ActionContainerBase>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .SelectMany(container => container.OwnedActions).OfType<PlayerAttackActionBase>()
                .Where(action => action.Attack != null && action.Attack.Data == data);

        public static PlayerAttackActionBase For(AttackBase attack)
        {
            if (attack == null) throw new ArgumentNullException(nameof(attack));
            return attack.OwningAction as PlayerAttackActionBase ??
                throw new ArgumentException("The fixture attack must belong to a player action.", nameof(attack));
        }

        public static PlayerAttackActionBase Attach(AttackBase attack, PlayerActionSlot slot, Transform origin)
        {
            PlayerAttackActionBase action = For(attack);
            if (action is PlayerActionAttackProbe probe) probe.ActionSlot = slot;
            else if (action.Slot != slot) throw new ArgumentException("The fixture action belongs to a different slot.", nameof(slot));
            SetDirect(attack, "origin", origin);
            ApplyPreset(action, attack.Data);
            return action;
        }

        public static void CopyTiming(AttackDataBase source, AttackDataBase destination)
        {
            foreach (string field in timingFields) Set(destination, field, Timing(source, field));
        }

        private static object Timing(AttackDataBase data, string name)
        {
            if (presets.TryGetValue(data, out Dictionary<string, object> values) && values.TryGetValue(name, out object value)) return value;
            PlayerAttackActionBase action = ActionsFor(data).FirstOrDefault();
            if (action != null) return FindField(action.GetType(), name).GetValue(action);
            return name == "repeatWhileHeld" ? (object)false : 0f;
        }

        public static float TimingFloat(AttackDataBase data, string name) => Convert.ToSingle(Timing(data, name));
        public static bool Repeat(AttackDataBase data) => (bool)Timing(data, "repeatWhileHeld");

        private static void ApplyPreset(PlayerAttackActionBase action, AttackDataBase data)
        {
            if (data != null && presets.TryGetValue(data, out Dictionary<string, object> values))
                foreach (KeyValuePair<string, object> value in values) SetDirect(action, value.Key, value.Value);
        }

        public static void Set(object target, string name, object value)
        {
            if (target is AttackDataBase data && timingFields.Contains(name))
            {
                if (!presets.TryGetValue(data, out Dictionary<string, object> values))
                    presets.Add(data, values = new Dictionary<string, object>());
                values[name] = value;
                foreach (PlayerAttackActionBase action in ActionsFor(data)) SetDirect(action, name, value);
                return;
            }
            if (target is PlayerActionBinding binding && name == "attack")
            {
                var executor = (AttackBase)value;
                SetDirect(binding, "action", Attach(executor, binding.Slot, executor.Owner.transform));
                return;
            }
            if (target is PlayerActionBinding originBinding && name == "origin")
            {
                SetDirect(originBinding.Attack, "origin", value);
                return;
            }
            if (target is PlayerCombat combat && name == "actionBindings")
            {
                var bindings = new List<PlayerActionBinding>((PlayerActionBinding[])value);
                bindings.AddRange(combat.ActionBindings.Where(item =>
                    (item.Slot == PlayerActionSlot.Dash || item.Slot == PlayerActionSlot.Reload) &&
                    bindings.All(existing => existing.Slot != item.Slot)));
                SetDirect(combat.GetComponent<PlayerActionContainer>(), name, bindings.ToArray());
                return;
            }
            if (target is PlayerMotor motor && name == "dashPostDelay")
            {
                SetDirect(motor.GetComponent<PlayerActionContainer>().GetAction<SoilderDashAction>(), "recoveryTime", value);
                return;
            }
            if (target is AttackBase attack && name == "data")
            {
                var action = attack.OwningAction as PlayerAttackActionBase;
                if (attack.Data != null && !presets.ContainsKey(attack.Data) && action != null)
                {
                    var snapshot = new Dictionary<string, object>();
                    foreach (string field in timingFields) snapshot[field] = FindField(action.GetType(), field).GetValue(action);
                    presets.Add(attack.Data, snapshot);
                }
                SetDirect(target, name, value);
                if (action != null) ApplyPreset(action, (AttackDataBase)value);
                return;
            }
            SetDirect(target, name, value);
        }

        internal static object Read(object target, string name) => FindField(target.GetType(), name).GetValue(target);

        private static void SetDirect(object target, string name, object value)
            => FindField(target.GetType(), name).SetValue(target, value);

        private static FieldInfo FindField(Type type, string name)
        {
            while (type != null)
            {
                FieldInfo field = type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly);
                if (field != null) return field;
                type = type.BaseType;
            }
            throw new MissingFieldException(name);
        }
    }
}
