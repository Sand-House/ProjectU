using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectU
{
    public sealed class ProjectilePool : MonoBehaviour
    {
        [Serializable]
        public sealed class Entry
        {
            public ProjectileBase prefab;
            [Min(0)] public int prewarmCount = 16;
            [Min(1)] public int capacity = 64;
        }

        [SerializeField] private Entry[] entries = Array.Empty<Entry>();
        private sealed class Bucket
        {
            public Entry settings;
            public readonly Queue<ProjectileBase> available = new Queue<ProjectileBase>();
            public readonly List<ParticleSystem> impacts = new List<ParticleSystem>();
            public int count;
        }
        private readonly Dictionary<ProjectileBase, Bucket> buckets = new Dictionary<ProjectileBase, Bucket>();
        private readonly Dictionary<ProjectileBase, Bucket> instances = new Dictionary<ProjectileBase, Bucket>();
        private readonly HashSet<ProjectileBase> rented = new HashSet<ProjectileBase>();
        private Transform inactiveRoot;
        public int ActiveCount => rented.Count;
        public int TotalCount => instances.Count;

        private void Awake()
        {
            var root = new GameObject("Inactive Projectiles");
            root.transform.SetParent(transform, false);
            root.SetActive(false);
            inactiveRoot = root.transform;
            foreach (Entry entry in entries) Register(entry);
        }

        internal void Register(ProjectileBase prefab)
        {
            if (!buckets.ContainsKey(prefab)) Register(new Entry { prefab = prefab });
        }

        private void Register(Entry entry)
        {
            if (entry.prefab == null || buckets.ContainsKey(entry.prefab)) return;
            entry.capacity = Mathf.Max(1, entry.capacity);
            var bucket = new Bucket { settings = entry };
            buckets.Add(entry.prefab, bucket);
            for (int i = 0; i < Mathf.Clamp(entry.prewarmCount, 0, entry.capacity); i++)
                bucket.available.Enqueue(Create(bucket));
        }

        private ProjectileBase Create(Bucket bucket)
        {
            ProjectileBase instance = Instantiate(bucket.settings.prefab, inactiveRoot);
            instance.gameObject.SetActive(false);
            instance.AttachPool(this);
            if (instance.ImpactEffect != null) instance.OnImpacted += PlayImpact;
            instances.Add(instance, bucket);
            bucket.count++;
            return instance;
        }

        private void PlayImpact(ProjectileBase shot, Vector3 point, Vector3 normal)
        {
            // Impacts outlive their shot. The root particle system disables itself after the burst.
            List<ParticleSystem> impacts = instances[shot].impacts;
            ParticleSystem effect = impacts.Find(item => !item.gameObject.activeSelf);
            if (effect == null)
            {
                effect = Instantiate(shot.ImpactEffect, transform);
                impacts.Add(effect);
            }
            effect.transform.SetPositionAndRotation(point, Quaternion.LookRotation(normal));
            effect.gameObject.SetActive(true);
            effect.Play(true);
        }

        public ProjectileBase Spawn(ProjectileBase prefab, GameObject owner, Vector3 position, Vector3 direction, float speed, float lifetime)
            => Spawn(prefab, owner, position, direction, new ProjectileLaunchData(default, false, speed, lifetime));

        public ProjectileBase Spawn(ProjectileBase prefab, GameObject owner, Vector3 position, Vector3 direction, in ProjectileLaunchData attackInfo)
        {
            if (!isActiveAndEnabled || prefab == null || !attackInfo.HasFlightData || !buckets.TryGetValue(prefab, out Bucket bucket)) return null;
            ProjectileBase instance;
            if (bucket.available.Count > 0) instance = bucket.available.Dequeue();
            else if (bucket.count < bucket.settings.capacity) instance = Create(bucket);
            else return null;
            rented.Add(instance);
            instance.transform.SetParent(transform, true);
            instance.Launch(owner, position, direction, attackInfo);
            return instance;
        }

        internal void Return(ProjectileBase instance)
        {
            if (!rented.Remove(instance)) return;
            instance.gameObject.SetActive(false);
            // Unity forbids reparenting children while their parent is being disabled.
            if (gameObject.activeInHierarchy) instance.transform.SetParent(inactiveRoot, true);
            instances[instance].available.Enqueue(instance);
        }

        public void ReturnAll()
        {
            foreach (ProjectileBase instance in new List<ProjectileBase>(rented)) Return(instance);
            foreach (Bucket bucket in buckets.Values)
            {
                foreach (ParticleSystem impact in bucket.impacts)
                {
                    if (!impact.gameObject.activeSelf) continue;
                    impact.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    impact.gameObject.SetActive(false);
                }
            }
        }

        private void OnDisable() => ReturnAll();
    }
}
