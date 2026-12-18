using System.Collections.Generic;
using UnityEngine;

namespace Task12_16
{
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class DiggableEarth : MonoBehaviour
    {
        public static DiggableEarth Instance { get; private set; }

        public int gridResolutionX = 48;
        public int gridResolutionZ = 48;
        public float sizeX = 16f;
        public float sizeZ = 16f;
        public float maxDigDepth = -5.0f;

        private MeshCollider meshCollider;
        private Mesh terrainMesh;

        private Vector3[] vertices;
        private Vector3[] normals;
        private Vector2[] uvs;
        private int[] triangles;

        private float minLocalX;
        private float maxLocalX;
        private float minLocalZ;
        private float maxLocalZ;
        private float dx;
        private float dz;

        private bool isMeshDirty = false;
        private float colliderUpdateTimer = 0f;
        private const float COLLIDER_UPDATE_INTERVAL = 0.06f;

        public const float ClodVolume = 0.025f;
        private ParticleSystem grains;
        private bool isStockpile;
        private Collider blade;
        private readonly float[] pushed = new float[23];
        private readonly RaycastHit[] surfaceHits = new RaycastHit[16];
        private List<int> pileFaces;
        private readonly List<DiggableEarth> stockpiles = new();
        private readonly Mesh[] clods = new Mesh[5];
        private Material looseSoil;

        public Material LooseSoil
        {
            get
            {
                if (looseSoil == null)
                {
                    looseSoil = new Material(matDirt);
                    looseSoil.mainTextureScale = Vector2.one;
                    looseSoil.color = new Color(0.79f, 0.55f, 0.34f);
                }
                return looseSoil;
            }
        }

        public Mesh ClodMesh(int index)
        {
            int slot = index % clods.Length;
            if (clods[slot] == null)
                clods[slot] = ConstructionMeshFactory.CreateSoilChunkMesh(135 + slot, 1f);
            return clods[slot];
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            foreach (Mesh mesh in clods)
                if (mesh != null) Destroy(mesh);
            if (looseSoil != null) Destroy(looseSoil);
            if (terrainMesh != null) Destroy(terrainMesh);
        }

        public Transform cargoRoot;
        public Material matDirt;
        public Material matRock;

        private int chunkSpawnCounter = 0;

        void OnEnable()
        {
            // Recover the existing ground and loose piles after a Play Mode script reload.
            if (isStockpile || Instance == this) return;
            Instance = this;
            stockpiles.Clear();
            foreach (var pile in FindObjectsByType<DiggableEarth>(FindObjectsInactive.Exclude))
                if (pile.isStockpile && pile.transform.parent == cargoRoot) stockpiles.Add(pile);
        }

        void Awake()
        {
            if (!isStockpile)
            {
                Instance = this;
                gridResolutionX = Mathf.Max(gridResolutionX, 84);
                gridResolutionZ = Mathf.Max(gridResolutionZ, 84);
                GetComponent<MeshRenderer>().sharedMaterial = LooseSoil;
            }
            BuildInitialTerrainGrid();
        }

        void Start()
        {
            // Runs after every Awake (CityExpander resizes the city ground in its Awake), so the ground has its final size here
            if (isStockpile) return;
            CutHoleInCityGround();
            grains = new GameObject("Soil_Grains").AddComponent<ParticleSystem>();
            grains.transform.SetParent(transform, false);
            grains.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = grains.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = 1.6f;
            main.maxParticles = 1800;
            var emission = grains.emission;
            emission.enabled = false;
            var shape = grains.shape;
            shape.enabled = false;
            var renderer = grains.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = ClodMesh(1);
            renderer.sharedMaterial = LooseSoil;
            grains.Play();
        }

        public void Scatter(Vector3 origin, Vector3 velocity, int count, float lifetime)
        {
            if (grains == null) return;
            for (int i = 0; i < count; i++)
            {
                var grain = new ParticleSystem.EmitParams
                {
                    position = origin + Random.insideUnitSphere * 0.14f,
                    velocity = velocity + Random.insideUnitSphere * 0.76f,
                    startLifetime = lifetime * Random.Range(0.72f, 1.05f),
                    startSize = Random.Range(0.035f, 0.135f),
                    rotation3D = Random.rotation.eulerAngles
                };
                grains.Emit(grain, 1);
            }
        }

        // Extend the height field on demand at actual landing points on level surfaces.
        public bool Settle(Vector3 point, float volume)
        {
            foreach (var existing in stockpiles)
            {
                Vector3 p = existing.transform.InverseTransformPoint(point);
                if (Mathf.Abs(p.y) < 0.15f && Mathf.Abs(p.x) < 3f && Mathf.Abs(p.z) < 3f)
                    return existing.Deposit(point, volume);
            }
            var go = new GameObject("Soil_Stockpile");
            go.SetActive(false);
            go.transform.SetParent(cargoRoot, false);
            go.transform.position = point - Vector3.up * 0.028f;
            var pile = go.AddComponent<DiggableEarth>();
            pile.isStockpile = true;
            pile.sizeX = pile.sizeZ = 8f;
            pile.gridResolutionX = pile.gridResolutionZ = 80;
            go.GetComponent<MeshRenderer>().sharedMaterial = LooseSoil;
            stockpiles.Add(pile);
            go.SetActive(true);
            if (blade != null) Physics.IgnoreCollision(blade, pile.meshCollider);
            return pile.Deposit(point, volume);
        }

        public void RegisterBlade(Collider collider)
        {
            blade = collider;
            // The cutting edge transfers height samples. Solid contact here would
            // stop the blade at the old mesh until the next collider refresh.
            Physics.IgnoreCollision(blade, meshCollider);
            foreach (var pile in stockpiles) Physics.IgnoreCollision(blade, pile.meshCollider);
        }

        public float PushWithBlade(Vector3 edge, Vector3 forward, Vector3 across, float step)
        {
            const float width = 3.38f;
            System.Array.Clear(pushed, 0, pushed.Length);
            Sweep(this);
            foreach (var pile in stockpiles) Sweep(pile);

            float total = 0f;
            for (int i = 0; i < pushed.Length; i++)
            {
                float amount = pushed[i];
                if (amount <= 0f) continue;
                float lateral = ((i + 0.5f) / pushed.Length - 0.5f) * width;
                Vector3 ahead = edge + across * lateral + forward * (0.56f + step);
                if (ContainsWorld(ahead))
                {
                    Deposit(ahead, amount);
                    ahead.y = GetHeightAtWorld(ahead);
                }
                else
                {
                    // Anchor the new bank to the underlying slab, never to the top of a pile.
                    int hits = Physics.RaycastNonAlloc(ahead + Vector3.up, Vector3.down, surfaceHits, 7f,
                        ~0, QueryTriggerInteraction.Ignore);
                    float ground = float.NegativeInfinity;
                    for (int h = 0; h < hits; h++)
                    {
                        var hit = surfaceHits[h];
                        if (hit.rigidbody == null && hit.normal.y > 0.9f &&
                            !hit.collider.TryGetComponent<DiggableEarth>(out _))
                            ground = Mathf.Max(ground, hit.point.y);
                    }
                    if (float.IsNegativeInfinity(ground)) ReleaseSoil(ahead, forward, amount);
                    else
                    {
                        ahead.y = ground;
                        Settle(ahead, amount);
                    }
                }
                total += amount;
                if (amount > 0.001f)
                    Scatter(edge + across * lateral + Vector3.up * 0.16f, forward * 1.7f + Vector3.up, 2, 0.25f);
            }
            return total;

            void Sweep(DiggableEarth field)
            {
                Vector3 local = field.transform.InverseTransformPoint(edge);
                int x0 = Mathf.Max(2, Mathf.FloorToInt((local.x - 2f - field.minLocalX) / field.dx));
                int x1 = Mathf.Min(field.gridResolutionX - 2, Mathf.CeilToInt((local.x + 2f - field.minLocalX) / field.dx));
                int z0 = Mathf.Max(2, Mathf.FloorToInt((local.z - 2f - field.minLocalZ) / field.dz));
                int z1 = Mathf.Min(field.gridResolutionZ - 2, Mathf.CeilToInt((local.z + 2f - field.minLocalZ) / field.dz));
                for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    int index = z * (field.gridResolutionX + 1) + x;
                    Vector3 vertex = field.vertices[index];
                    if (field.isStockpile && vertex.y <= 0f) continue;
                    Vector3 relative = field.transform.TransformPoint(vertex) - edge;
                    float depth = Vector3.Dot(relative, forward);
                    if (depth < -step - 0.12f || depth > 0.1f) continue;
                    float side = Vector3.Dot(relative, new Vector3(across.x, 0, across.z));
                    if (Mathf.Abs(side) >= width * 0.5f) continue;
                    float cut = relative.y - across.y * side;
                    if (field.isStockpile)
                    {
                        if (cut + 0.06f >= vertex.y) cut = vertex.y;
                        cut = Mathf.Min(cut, vertex.y);
                    }
                    else cut = Mathf.Min(cut, vertex.y - field.maxDigDepth);
                    if (cut <= 0f) continue;
                    int bin = Mathf.Clamp((int)((side / width + 0.5f) * pushed.Length), 0, pushed.Length - 1);
                    pushed[bin] += cut * field.dx * field.dz;
                    field.vertices[index].y -= cut;
                    field.isMeshDirty = true;
                }
            }
        }

        // The city "Ground" is one big slab whose top (y=0) sits just under the pit: anything dug deeper than ~0.4 m
        // would hit it. Replace it with four pieces around the pit footprint so the excavation can go deep.
        private void CutHoleInCityGround()
        {
            GameObject ground = GameObject.Find("Ground");
            if (ground == null) return;
            Renderer gr = ground.GetComponent<Renderer>();
            Collider gc = ground.GetComponent<Collider>();
            if (gr == null || gc == null) return;

            Bounds g = gc.bounds;
            Vector3 a = transform.TransformPoint(new Vector3(minLocalX, 0f, minLocalZ));
            Vector3 b = transform.TransformPoint(new Vector3(maxLocalX, 0f, maxLocalZ));
            float x0 = Mathf.Min(a.x, b.x), x1 = Mathf.Max(a.x, b.x), z0 = Mathf.Min(a.z, b.z), z1 = Mathf.Max(a.z, b.z);
            if (x0 <= g.min.x || x1 >= g.max.x || z0 <= g.min.z || z1 >= g.max.z) return; // pit not fully over the ground

            Material baseMat = gr.sharedMaterial;
            CreateGroundPiece(ground, baseMat, g, g.min.x, x0, g.min.z, g.max.z, "West");
            CreateGroundPiece(ground, baseMat, g, x1, g.max.x, g.min.z, g.max.z, "East");
            CreateGroundPiece(ground, baseMat, g, x0, x1, g.min.z, z0, "South");
            CreateGroundPiece(ground, baseMat, g, x0, x1, z1, g.max.z, "North");
            ground.SetActive(false);
        }

        private static void CreateGroundPiece(GameObject original, Material baseMat, Bounds g, float xa, float xb, float za, float zb, string side)
        {
            GameObject piece = GameObject.CreatePrimitive(PrimitiveType.Cube);
            piece.name = "Ground_" + side;
            piece.transform.SetParent(original.transform.parent, false);
            piece.transform.position = new Vector3((xa + xb) * 0.5f, g.center.y, (za + zb) * 0.5f);
            piece.transform.localScale = new Vector3(xb - xa, g.size.y, zb - za);
            piece.layer = original.layer;
            piece.isStatic = original.isStatic;

            Renderer r = piece.GetComponent<Renderer>();
            if (baseMat != null)
            {
                // Keep the texture density of the original slab instead of stretching it over each piece
                Material m = new Material(baseMat);
                m.mainTextureScale = Vector2.Scale(baseMat.mainTextureScale, new Vector2((xb - xa) / g.size.x, (zb - za) / g.size.z));
                m.mainTextureOffset = baseMat.mainTextureOffset + Vector2.Scale(baseMat.mainTextureScale, new Vector2((xa - g.min.x) / g.size.x, (za - g.min.z) / g.size.z));
                r.sharedMaterial = m;
            }
        }

        public void BuildInitialTerrainGrid()
        {
            meshCollider = GetComponent<MeshCollider>();
            if (meshCollider == null) meshCollider = gameObject.AddComponent<MeshCollider>();

            minLocalX = -sizeX * 0.5f;
            maxLocalX =  sizeX * 0.5f;
            minLocalZ = -sizeZ * 0.5f;
            maxLocalZ =  sizeZ * 0.5f;

            dx = sizeX / gridResolutionX;
            dz = sizeZ / gridResolutionZ;

            int numVerts = (gridResolutionX + 1) * (gridResolutionZ + 1);
            vertices = new Vector3[numVerts];
            normals = new Vector3[numVerts];
            uvs = new Vector2[numVerts];

            int vertIdx = 0;
            for (int z = 0; z <= gridResolutionZ; z++)
            {
                float pz = minLocalZ + z * dz;
                for (int x = 0; x <= gridResolutionX; x++)
                {
                    float px = minLocalX + x * dx;

                    // Initial ground contour:
                    // Natural excavation trench slope towards center-east where excavator works
                    float edgeFade = Mathf.Clamp01((sizeX * 0.5f - Mathf.Abs(px)) / 2.0f) *
                                     Mathf.Clamp01((sizeZ * 0.5f - Mathf.Abs(pz)) / 2.0f);

                    float trenchDepth = 0f;
                    // Trench depression between x: -5 to +2, z: -3 to +5
                    if (px > -5.5f && px < 2.5f && pz > -3.5f && pz < 5.5f)
                    {
                        float nx = Mathf.InverseLerp(-5.5f, 2.5f, px);
                        float nz = Mathf.InverseLerp(-3.5f, 5.5f, pz);
                        float trenchBowl = Mathf.Sin(nx * Mathf.PI) * Mathf.Sin(nz * Mathf.PI);
                        trenchDepth = -0.35f * trenchBowl;
                    }

                    // Add subtle natural earth surface texture
                    float naturalSoilWave = Mathf.Sin(px * 1.2f) * Mathf.Cos(pz * 1.2f) * 0.04f;
                    float bank = 0.94f * Mathf.Exp(-0.4f * (px - 4.1f) * (px - 4.1f) - 0.054f * pz * pz);
                    float roughness = (Mathf.PerlinNoise(px * 2f, pz * 2f) - 0.5f) * 0.1f;
                    float initialY = isStockpile ? 0f : (trenchDepth + naturalSoilWave + bank + roughness) * edgeFade;

                    vertices[vertIdx] = new Vector3(px, initialY, pz);
                    normals[vertIdx] = Vector3.up;
                    uvs[vertIdx] = new Vector2((float)x / gridResolutionX * 4f, (float)z / gridResolutionZ * 4f);
                    vertIdx++;
                }
            }

            int numQuads = gridResolutionX * gridResolutionZ;
            triangles = new int[numQuads * 6];
            int triIdx = 0;

            for (int z = 0; z < gridResolutionZ; z++)
            {
                for (int x = 0; x < gridResolutionX; x++)
                {
                    int row1 = z * (gridResolutionX + 1);
                    int row2 = (z + 1) * (gridResolutionX + 1);

                    int v0 = row1 + x;
                    int v1 = row1 + x + 1;
                    int v2 = row2 + x + 1;
                    int v3 = row2 + x;

                    triangles[triIdx++] = v0;
                    triangles[triIdx++] = v3;
                    triangles[triIdx++] = v1;

                    triangles[triIdx++] = v1;
                    triangles[triIdx++] = v3;
                    triangles[triIdx++] = v2;
                }
            }

            terrainMesh = new Mesh();
            terrainMesh.name = "Dynamic_Diggable_Earth";
            terrainMesh.vertices = vertices;
            terrainMesh.uv = uvs;
            if (isStockpile)
                pileFaces = new List<int>(triangles.Length);
            else
                terrainMesh.triangles = triangles;
            terrainMesh.RecalculateNormals();
            terrainMesh.RecalculateBounds();

            GetComponent<MeshFilter>().sharedMesh = terrainMesh;
            if (!isStockpile) meshCollider.sharedMesh = terrainMesh;
        }

        void Update()
        {
            if (isMeshDirty)
            {
                colliderUpdateTimer += Time.deltaTime;
                if (colliderUpdateTimer >= COLLIDER_UPDATE_INTERVAL)
                {
                    bool flowing = RelaxSlopes();
                    ApplyMeshDeformation();
                    isMeshDirty = flowing;
                    colliderUpdateTimer = 0f;
                }
            }
        }

        // Transfer equal volumes across each edge until the slope reaches ~34 degrees.
        private bool RelaxSlopes()
        {
            bool moved = false;
            int stride = gridResolutionX + 1;
            for (int z = 2; z <= gridResolutionZ - 2; z++)
            {
                for (int x = 2; x <= gridResolutionX - 2; x++)
                {
                    int i = z * stride + x;
                    if (x < gridResolutionX - 2) Transfer(i, i + 1, dx);
                    if (z < gridResolutionZ - 2) Transfer(i, i + stride, dz);
                }
            }
            return moved;

            void Transfer(int a, int b, float spacing)
            {
                float difference = vertices[a].y - vertices[b].y;
                float excess = Mathf.Abs(difference) - 0.68f * spacing;
                if (excess < 0.002f) return;
                float transfer = Mathf.Sign(difference) * excess * 0.32f;
                vertices[a].y -= transfer;
                vertices[b].y += transfer;
                moved = true;
            }
        }

        private void ApplyMeshDeformation()
        {
            if (terrainMesh == null || vertices == null) return;

            terrainMesh.vertices = vertices;
            if (isStockpile)
            {
                // Both rendering and collision end at the foot of the pile.
                pileFaces.Clear();
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                    if (vertices[a].y <= 0f && vertices[b].y <= 0f && vertices[c].y <= 0f) continue;
                    pileFaces.Add(a);
                    pileFaces.Add(b);
                    pileFaces.Add(c);
                }
                terrainMesh.SetTriangles(pileFaces, 0);
            }
            terrainMesh.RecalculateNormals();
            terrainMesh.RecalculateBounds();

            // Refresh physical collision mesh
            meshCollider.sharedMesh = null;
            meshCollider.sharedMesh = terrainMesh;

            isMeshDirty = false;
        }

        public float GetHeightAtLocal(float localX, float localZ)
        {
            if (vertices == null) return 0f;
            // Bilinear interpolation between the 4 surrounding grid vertices
            float fx = Mathf.Clamp((localX - minLocalX) / dx, 0f, gridResolutionX);
            float fz = Mathf.Clamp((localZ - minLocalZ) / dz, 0f, gridResolutionZ);
            int x0 = Mathf.Min(Mathf.FloorToInt(fx), gridResolutionX - 1);
            int z0 = Mathf.Min(Mathf.FloorToInt(fz), gridResolutionZ - 1);
            float tx = fx - x0;
            float tz = fz - z0;
            int row0 = z0 * (gridResolutionX + 1);
            int row1 = row0 + gridResolutionX + 1;
            float h0 = Mathf.Lerp(vertices[row0 + x0].y, vertices[row0 + x0 + 1].y, tx);
            float h1 = Mathf.Lerp(vertices[row1 + x0].y, vertices[row1 + x0 + 1].y, tx);
            return Mathf.Lerp(h0, h1, tz);
        }

        public bool ContainsWorld(Vector3 worldPoint)
        {
            Vector3 localPt = transform.InverseTransformPoint(worldPoint);
            return localPt.x >= minLocalX && localPt.x <= maxLocalX && localPt.z >= minLocalZ && localPt.z <= maxLocalZ;
        }

        public float GetHeightAtWorld(Vector3 worldPoint)
        {
            Vector3 localPt = transform.InverseTransformPoint(worldPoint);
            float h = GetHeightAtLocal(localPt.x, localPt.z);
            return transform.TransformPoint(new Vector3(localPt.x, h, localPt.z)).y;
        }

        /// <summary>
        /// Carves soil at the specified world position downwards to targetWorldY.
        /// Returns true if soil was carved, along with volume removed in m3.
        /// </summary>
        public bool DigAt(Vector3 worldPoint, float radius, float targetWorldY, out float volumeRemoved,
            float maxVolume = float.PositiveInfinity)
        {
            volumeRemoved = 0f;
            if (vertices == null || radius <= 0f || maxVolume <= 0f) return false;

            Vector3 localPt = transform.InverseTransformPoint(worldPoint);

            // Bounds check
            if (localPt.x < minLocalX - radius || localPt.x > maxLocalX + radius ||
                localPt.z < minLocalZ - radius || localPt.z > maxLocalZ + radius)
            {
                return false;
            }

            float currentLocalY = GetHeightAtLocal(localPt.x, localPt.z);
            worldPoint.y = targetWorldY;
            float targetLocalY = transform.InverseTransformPoint(worldPoint).y;
            // Never dig if target depth is above current surface
            if (targetLocalY >= currentLocalY - 0.01f)
            {
                return false;
            }
            targetLocalY = Mathf.Max(targetLocalY, maxDigDepth);

            int minX = Mathf.Clamp(Mathf.FloorToInt((localPt.x - radius - minLocalX) / dx), 0, gridResolutionX);
            int maxX = Mathf.Clamp(Mathf.CeilToInt((localPt.x + radius - minLocalX) / dx), 0, gridResolutionX);
            int minZ = Mathf.Clamp(Mathf.FloorToInt((localPt.z - radius - minLocalZ) / dz), 0, gridResolutionZ);
            int maxZ = Mathf.Clamp(Mathf.CeilToInt((localPt.z + radius - minLocalZ) / dz), 0, gridResolutionZ);

            float rSq = radius * radius;
            bool modified = false;

            for (int z = minZ; z <= maxZ; z++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    // Keep border perimeter anchored flush with site concrete/asphalt
                    if (x <= 1 || x >= gridResolutionX - 1 || z <= 1 || z >= gridResolutionZ - 1)
                    {
                        continue;
                    }

                    int idx = z * (gridResolutionX + 1) + x;
                    Vector3 v = vertices[idx];

                    float dX = v.x - localPt.x;
                    float dZ = v.z - localPt.z;
                    float distSq = dX * dX + dZ * dZ;

                    if (distSq <= rSq)
                    {
                        float dist = Mathf.Sqrt(distSq);
                        // Smooth spherical/hemispherical scoop profile
                        float falloff = Mathf.Cos((dist / radius) * Mathf.PI * 0.5f);
                        float desiredY = Mathf.Lerp(v.y, targetLocalY, falloff);

                        if (desiredY < v.y)
                        {
                            float cellArea = dx * dz;
                            float deltaY = Mathf.Min(v.y - desiredY, (maxVolume - volumeRemoved) / cellArea);
                            volumeRemoved += deltaY * cellArea;
                            v.y -= deltaY;
                            vertices[idx] = v;
                            modified = true;
                            if (volumeRemoved >= maxVolume - 0.000001f)
                            {
                                isMeshDirty = true;
                                return true;
                            }
                        }
                    }
                }
            }

            if (modified) isMeshDirty = true;

            return modified;
        }

        /// <summary>
        /// Levels or pushes soil (e.g. for bulldozer blade grading)
        /// </summary>
        public void GradeAt(Vector3 worldPoint, float radius, float targetWorldY)
        {
            if (vertices == null) return;
            Vector3 localPt = transform.InverseTransformPoint(worldPoint);
            float targetLocalY = transform.InverseTransformPoint(new Vector3(0f, targetWorldY, 0f)).y;

            int minX = Mathf.Clamp(Mathf.FloorToInt((localPt.x - radius - minLocalX) / dx), 0, gridResolutionX);
            int maxX = Mathf.Clamp(Mathf.CeilToInt((localPt.x + radius - minLocalX) / dx), 0, gridResolutionX);
            int minZ = Mathf.Clamp(Mathf.FloorToInt((localPt.z - radius - minLocalZ) / dz), 0, gridResolutionZ);
            int maxZ = Mathf.Clamp(Mathf.CeilToInt((localPt.z + radius - minLocalZ) / dz), 0, gridResolutionZ);

            float rSq = radius * radius;
            bool modified = false;

            for (int z = minZ; z <= maxZ; z++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    if (x <= 1 || x >= gridResolutionX - 1 || z <= 1 || z >= gridResolutionZ - 1) continue;

                    int idx = z * (gridResolutionX + 1) + x;
                    Vector3 v = vertices[idx];
                    float distSq = (v.x - localPt.x) * (v.x - localPt.x) + (v.z - localPt.z) * (v.z - localPt.z);
                    if (distSq <= rSq)
                    {
                        float falloff = 1f - Mathf.Sqrt(distSq) / radius;
                        v.y = Mathf.Lerp(v.y, targetLocalY, falloff * 0.25f);
                        vertices[idx] = v;
                        modified = true;
                    }
                }
            }

            if (modified) isMeshDirty = true;
        }

        // Deposit only on interior vertices so the seam against the concrete stays level.
        public bool Deposit(Vector3 point, float volume)
        {
            if (!ContainsWorld(point) || volume <= 0f) return false;
            Vector3 local = transform.InverseTransformPoint(point);
            int x = Mathf.Clamp(Mathf.RoundToInt((local.x - minLocalX) / dx), 3, gridResolutionX - 3);
            int z = Mathf.Clamp(Mathf.RoundToInt((local.z - minLocalZ) / dz), 3, gridResolutionZ - 3);
            // Separable 1:2:1 weights sum to 16. The added height integrates to the incoming volume.
            for (int j = -1; j <= 1; j++)
            {
                for (int i = -1; i <= 1; i++)
                {
                    int weight = (2 - Mathf.Abs(i)) * (2 - Mathf.Abs(j));
                    vertices[(z + j) * (gridResolutionX + 1) + x + i].y += volume * weight / (16f * dx * dz);
                }
            }
            isMeshDirty = true;
            return true;
        }

        public void ReleaseSoil(Vector3 point, Vector3 velocity, float volume)
        {
            if (volume <= 0.000001f) return;
            Scatter(point, velocity, 42, 0.46f);
            var chunk = new GameObject("Loose_Soil");
            chunk.transform.SetParent(cargoRoot, false);
            chunk.transform.SetPositionAndRotation(point, Random.rotation);
            chunk.transform.localScale = Vector3.one * Mathf.Pow(volume / ClodVolume, 1f / 3f) * 0.25f;
            var mesh = ClodMesh(++chunkSpawnCounter);
            chunk.AddComponent<MeshFilter>().sharedMesh = mesh;
            chunk.AddComponent<MeshRenderer>().sharedMaterial = LooseSoil;
            var collider = chunk.AddComponent<MeshCollider>();
            collider.sharedMesh = mesh;
            collider.convex = true;
            var body = chunk.AddComponent<Rigidbody>();
            var item = chunk.AddComponent<GranularItem>();
            item.soilVolume = volume;
            body.mass = volume * 1400f;
            body.linearVelocity = velocity;
            var pickup = chunk.AddComponent<Task8_11.PickupableItem>();
            pickup.itemName = "Ком земли";
            pickup.rb = body;
        }
    }
}
