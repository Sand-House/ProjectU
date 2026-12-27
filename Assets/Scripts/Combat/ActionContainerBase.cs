using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ProjectU
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Combatant))]
    public abstract class ActionContainerBase : MonoBehaviour
    {
        private readonly List<ActionBase> ownedActions = new List<ActionBase>();
        private Combatant owner;
        private bool initialized;

        public Combatant Owner => owner != null ? owner : (owner = GetComponent<Combatant>());
        public IReadOnlyList<ActionBase> OwnedActions
        {
            get
            {
                if (!Application.IsPlaying(gameObject)) return EnumerateSerializedActions().ToArray();
                Initialize();
                return ownedActions;
            }
        }
        internal bool IsRunning { get; private set; }

        public TAction GetAction<TAction>() where TAction : ActionBase
        {
            foreach (ActionBase action in OwnedActions)
                if (action is TAction match) return match;
            return null;
        }

        protected abstract IEnumerable<ActionBase> EnumerateSerializedActions();

        internal void Initialize()
        {
            if (initialized) return;
            initialized = true;
            foreach (ActionBase action in EnumerateSerializedActions()) Register(action);
        }

        internal void AddAction(ActionBase action)
        {
            Initialize();
            Register(action);
        }

        private void Register(ActionBase action)
        {
            if (action.Container == this) return;
            if (action.Container != null) throw new InvalidOperationException("An action already belongs to another container.");
            ownedActions.Add(action);
            action.Attach(this);
            action.SetContainerActive(IsRunning);
        }

        internal void RemoveAction(ActionBase action)
        {
            if (ownedActions.Remove(action)) action.Detach();
        }

        public void CancelAll(ActionCancelReason reason)
        {
            foreach (ActionBase action in ownedActions.ToArray()) action.CancelAndClear(reason);
        }

        protected void Awake() => Initialize();

        protected void OnEnable()
        {
            Initialize();
            IsRunning = true;
            foreach (ActionBase action in ownedActions.ToArray()) action.SetContainerActive(true);
        }

        protected void Update()
        {
            foreach (ActionBase action in ownedActions)
            {
                if (!action.IsAvailable) continue;
                for (int i = 0; i < action.AttackCount; i++) action.GetAttack(i)?.Tick();
            }
        }

        protected void LateUpdate()
        {
            for (int index = 0; index < ownedActions.Count; index++)
            {
                ActionBase action = ownedActions[index];
                action.SetContainerActive(IsRunning);
                if (action.IsAvailable) action.TickLate();
            }
        }

        protected void OnDisable()
        {
            IsRunning = false;
            foreach (ActionBase action in ownedActions.ToArray()) action.SetContainerActive(false);
        }

        protected void OnDestroy()
        {
            foreach (ActionBase action in ownedActions.ToArray()) RemoveAction(action);
        }

        protected void OnValidate()
        {
            foreach (ActionBase action in EnumerateSerializedActions()) action.Validate();
        }
    }
}
