using System.Collections.Generic;
using UnityEngine;

namespace ProjectU
{
    public sealed class SoilderPulseRifleEffect : MeshEffectBase
    {
        [SerializeField, Min(0f)] private float flashIntensity = 0.85f;
        [SerializeField, Min(0.01f)] private float flashRange = 1.35f;

        private static readonly int Progress = Shader.PropertyToID("_Progress");
        private static readonly int Phase = Shader.PropertyToID("_Phase");
        private const int QuadCount = 4;
        private readonly Vector3[] vertices = new Vector3[QuadCount * 4];
        private Mesh pulse;
        private Light flash;
        private Transform muzzle;
        private Vector3 origin;
        private Quaternion rotation;
        private float distance;
        private float phase;

        internal override bool TryBegin(Component source)
        {
            if (!(source is HitscanAttack rifle) || rifle.LastShotDirection == Vector3.zero) return false;

            origin = rifle.LastAttackPosition;
            distance = Vector3.Distance(origin, rifle.LastShotEndPoint);
            rotation = Quaternion.LookRotation(rifle.LastShotDirection);
            // Vary the plasma without consuming the random sequence used for spread.
            phase = Mathf.Repeat(phase + 2.4f, 2f * Mathf.PI);
            // A retracted shot must never place the flash on the far side of cover.
            muzzle = rifle.Origin != null && (rifle.Origin.position - origin).sqrMagnitude < 0.000001f
                ? rifle.Origin : null;
            return true;
        }

        protected override void InitializeVisual()
        {
            base.InitializeVisual();
            flash = new GameObject("Muzzle Light").AddComponent<Light>();
            flash.transform.SetParent(transform, false);
            flash.type = LightType.Point;
            flash.shadows = LightShadows.None;
            flash.color = new Color(0.12f, 0.85f, 1f);
            flash.range = flashRange;
        }

        protected override void UpdateVisual(float progress)
        {
            Place(origin, 1f);
            transform.rotation = rotation;
            Vector3 tip = muzzle != null ? transform.InverseTransformPoint(muzzle.position) : Vector3.zero;
            float ignition = 1f - Mathf.SmoothStep(0f, 1f, progress / 0.45f);
            flash.enabled = ignition > 0f;
            flash.transform.localPosition = tip;
            flash.intensity = ignition * flashIntensity;

            // Give even the first frame a visible streak. Keep a longer wake on distant shots.
            float travel = Mathf.Lerp(0.35f, 0.68f, Mathf.Clamp01(distance / 35f));
            float initial = Mathf.Min(1.6f, distance * 0.22f);
            float head = Mathf.Lerp(initial, distance, progress / travel);
            float tail = distance * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(travel * 0.55f, 1f, progress));
            Vector3 front = Vector3.forward * head;

            // Only the flash and jet follow the weapon. The tracer stays on the resolved world ray.
            Vector3 flare = tip + Vector3.forward * Mathf.Min(0.10f, distance * 0.4f);
            SetQuad(0, flare, flare);
            SetQuad(1, tip, tip + Vector3.forward * Mathf.Min(distance, 0.55f * ignition));
            SetQuad(2, Vector3.forward * tail, front);
            SetQuad(3, front, front);
            pulse.SetVertices(vertices);
            Bounds bounds = new Bounds(tip, Vector3.zero);
            bounds.Encapsulate(Vector3.zero);
            bounds.Encapsulate(front);
            bounds.Expand(1.5f);
            pulse.bounds = bounds;
            if (progress == 0f) SetFloat(Phase, phase);
            SetFloat(Progress, progress);
        }

        private void SetQuad(int index, Vector3 start, Vector3 end)
        {
            int first = index * 4;
            vertices[first] = vertices[first + 1] = start;
            vertices[first + 2] = vertices[first + 3] = end;
        }

        protected override Mesh CreateMesh()
        {
            // The shader expands each pair of vertices across the view, including at steep aim angles.
            var uv = new List<Vector3>(vertices.Length);
            var indices = new int[QuadCount * 6];
            for (int i = 0; i < QuadCount; i++)
            {
                uv.Add(new Vector3(-1, -1, i));
                uv.Add(new Vector3(-1, 1, i));
                uv.Add(new Vector3(1, 1, i));
                uv.Add(new Vector3(1, -1, i));
                int v = i * 4;
                int t = i * 6;
                indices[t] = indices[t + 3] = v;
                indices[t + 1] = v + 1;
                indices[t + 2] = indices[t + 4] = v + 2;
                indices[t + 5] = v + 3;
            }
            pulse = new Mesh { name = "Pulse Rifle Mesh" };
            pulse.MarkDynamic();
            pulse.SetVertices(vertices);
            pulse.SetUVs(0, uv);
            pulse.SetTriangles(indices, 0);
            return pulse;
        }
    }
}
