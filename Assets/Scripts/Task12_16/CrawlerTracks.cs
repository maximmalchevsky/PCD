using System.Collections.Generic;
using UnityEngine;

namespace Task12_16
{
    // One dynamic mesh per belt. Repeated shoes only need to travel one pitch.
    public sealed class CrawlerTracks : MonoBehaviour
    {
        private const float HalfRun = 1.65f;
        private const float Radius = 0.39f;
        private const int Links = 50;
        private const float Loop = 4f * HalfRun + 2f * Mathf.PI * Radius;
        private const float Pitch = Loop / Links;
        private readonly List<Transform> rollers = new();
        private readonly Belt[] belts = new Belt[2];
        private Vector3 previousPosition;
        private Quaternion previousRotation;

        internal sealed class Belt
        {
            private readonly Mesh mesh;
            private readonly Vector3[] vertices;
            private readonly Vector3[] shoe;
            private float phase;

            public Belt(Transform frame, string name, float offset, Material material)
            {
                // The live scene retains the mesh when script reload discards the belt cache.
                var existing = frame.Find(name);
                if (existing)
                    mesh = existing.GetComponent<MeshFilter>().sharedMesh;
                else
                {
                    var node = new GameObject(name);
                    node.transform.SetParent(frame, false);
                    node.transform.localPosition = new Vector3(0, 0.45f, offset);
                    mesh = new Mesh { name = name };
                    mesh.MarkDynamic();
                    node.AddComponent<MeshFilter>().sharedMesh = mesh;
                    node.AddComponent<MeshRenderer>().sharedMaterial = material;
                }

                var points = new List<Vector3>();
                var faces = new List<int>();
                // Each shoe has a wide plate, a raised grouser and two side links.
                void Box(Vector3 center, Vector3 size)
                {
                    void Face(Vector3 normal, Vector3 u, Vector3 v)
                    {
                        int start = points.Count;
                        foreach (var corner in new[] { -u-v, u-v, u+v, -u+v })
                            points.Add(center + Vector3.Scale(normal + corner, size) * 0.5f);
                        faces.AddRange(new[] { start, start+1, start+2, start, start+2, start+3 });
                    }
                    Vector3 x = Vector3.right, y = Vector3.up, z = Vector3.forward;
                    Face(x, y, z); Face(-x, z, y);
                    Face(y, z, x); Face(-y, x, z);
                    Face(z, x, y); Face(-z, y, x);
                }
                Box(Vector3.zero, new Vector3(Pitch * 0.94f, 0.056f, 0.61f));
                Box(Vector3.up * 0.043f, new Vector3(0.038f, 0.034f, 0.6f));
                foreach (float side in new[] { -0.212f, 0.212f })
                    Box(new Vector3(0, -0.06f, side), new Vector3(Pitch, 0.07f, 0.051f));
                shoe = points.ToArray();
                vertices = new Vector3[Links * shoe.Length];
                var triangles = new int[Links * faces.Count];
                for (int i = 0; i < Links; i++)
                    for (int j = 0; j < faces.Count; j++)
                        triangles[i * faces.Count + j] = i * shoe.Length + faces[j];
                Advance(0f);
                mesh.triangles = triangles;
                mesh.RecalculateNormals();
                mesh.bounds = new Bounds(Vector3.zero, new Vector3(4.4f, 1.1f, 0.7f));
            }

            public void Advance(float distance)
            {
                phase = Mathf.Repeat(phase + distance, Pitch);
                for (int i = 0; i < Links; i++)
                {
                    float s = i * Pitch + phase;
                    float length = 2f * HalfRun, arc = Mathf.PI * Radius;
                    float angle, x;
                    if (s < length) { angle = 0; x = s - HalfRun; }
                    else if (s < length + arc) { angle = (s - length) / Radius; x = HalfRun; }
                    else if (s < length * 2f + arc) { angle = Mathf.PI; x = HalfRun - (s - length - arc); }
                    else { angle = Mathf.PI + (s - length * 2f - arc) / Radius; x = -HalfRun; }
                    Vector3 outward = new Vector3(Mathf.Sin(angle), Mathf.Cos(angle), 0);
                    Vector3 along = new Vector3(outward.y, -outward.x, 0);
                    Vector3 center = Vector3.right * x + outward * Radius;
                    for (int j = 0; j < shoe.Length; j++)
                    {
                        Vector3 p = shoe[j];
                        vertices[i * shoe.Length + j] = center + along * p.x + outward * p.y + Vector3.forward * p.z;
                    }
                }
                mesh.vertices = vertices;
                if (mesh.subMeshCount > 0) mesh.RecalculateNormals();
            }

            public void Dispose()
            {
                if (Application.isPlaying) Object.Destroy(mesh);
                else Object.DestroyImmediate(mesh);
            }
        }

        void OnEnable()
        {
            var left = transform.Find("Left_Belt");
            if (left && belts[0] == null) Initialize(left.GetComponent<MeshRenderer>().sharedMaterial);
        }

        public void Initialize(Material trackMaterial)
        {
            rollers.Clear();
            for (int side = 0; side < 2; side++)
            {
                var original = transform.Find(side == 0 ? "TrackLeft" : "TrackRight");
                if (original != null) original.gameObject.SetActive(false);
                float offset = original != null ? original.localPosition.z : (side == 0 ? 1.1f : -1.1f);
                belts[side] = new Belt(transform, side == 0 ? "Left_Belt" : "Right_Belt", offset, trackMaterial);
            }
            foreach (Transform child in transform)
                if (child.name.StartsWith("Cylinder.")) rollers.Add(child);
            previousPosition = transform.position;
            previousRotation = transform.rotation;
        }

        void LateUpdate()
        {
            if (belts[0] == null || belts[1] == null) return;
            Vector3 delta = transform.position - previousPosition;
            Vector3 direction = previousRotation * Vector3.right;
            float travel = Vector3.Dot(delta, direction) / transform.lossyScale.x;
            float turn = Vector3.SignedAngle(direction, transform.right, transform.up) * Mathf.Deg2Rad;
            previousPosition = transform.position;
            previousRotation = transform.rotation;
            if (Mathf.Abs(travel) + Mathf.Abs(turn) < 0.00001f) return;
            float differential = turn * 1.1f * transform.lossyScale.z / transform.lossyScale.x;
            belts[0].Advance(travel + differential);
            belts[1].Advance(travel - differential);
            foreach (Transform wheel in rollers)
            {
                float distance = travel + (wheel.localPosition.z > 0 ? turn : -turn) * 1.1f;
                float radius = Mathf.Abs(wheel.localPosition.x) > 1.5f ? 0.34f :
                               wheel.localPosition.y > 0.5f ? 0.082f : 0.115f;
                wheel.rotation = Quaternion.AngleAxis(-distance * Mathf.Rad2Deg / radius, transform.forward) * wheel.rotation;
            }
        }

        void OnDestroy()
        {
            foreach (Belt belt in belts) belt?.Dispose();
        }
    }
}
