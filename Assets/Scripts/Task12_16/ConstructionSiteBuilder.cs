using System.Collections.Generic;
using UnityEngine;
using Task8_11;

namespace Task12_16
{
    public class ConstructionSiteBuilder : MonoBehaviour
    {
#if UNITY_EDITOR
        [UnityEditor.MenuItem("City/Build Construction Site")]
        public static void BuildSiteInEditor()
        {
            if (Application.isPlaying) return;
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            const string siteName = "--- CONSTRUCTION SITE (TASKS 12-16) ---";
            GameObject previous = System.Array.Find(scene.GetRootGameObjects(), obj => obj.name == siteName);
            var engine = previous != null ? previous.GetComponent<ConstructionSiteBuilder>()?.enginePrefab : null;
            if (previous != null) UnityEditor.Undo.DestroyObjectImmediate(previous);

            GameObject site = new GameObject(siteName);
            site.transform.position = new Vector3(-50f, 0.20f, 20f);
            var builder = site.AddComponent<ConstructionSiteBuilder>();
            builder.enginePrefab = engine ?? UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ServiceModule/RearDiesel.prefab");
            builder.LoadAssetsAndMaterials();
            builder.BuildGroundSlab(site.transform);
            builder.BuildRoadAccessApron(site.transform);
            var perimeter = new GameObject("Perimeter");
            perimeter.transform.SetParent(site.transform, false);
            builder.BuildPerimeterEnclosure(perimeter.transform);
            builder.BuildExcavationPit(site.transform);
            builder.BuildFoundationUnderConstruction(site.transform);
            builder.BuildSitePropsAndDumpsters(site.transform);
            builder.BuildTowerCrane(site.transform);

            UnityEditor.Undo.RegisterCreatedObjectUndo(site, "Build construction site");
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
        }
#endif

        private Material matDirt;
        private Material matConcrete;
        private Material matConcreteBlock;
        private Material matYellow;
        private Material matOrange;
        private Material matDarkMetal;
        private Material matRock;
        private Material matBrick;
        private Material matWood;
        private Material matGlass;
        private Material matVehicles;
        private Material matEnvironment;

        [Tooltip("Optional engine, centred at its mounting feet. Local +Z faces the service hatch.")]
        public GameObject enginePrefab;
        private GameObject prefabFence;
        private GameObject prefabBarrier;
        private GameObject prefabCone;
        private GameObject prefabLight;
        private GameObject prefabDumpster;
        private GameObject prefabDebrisBolt;
        private GameObject prefabDebrisPlate;
        private Mesh sharedClayBrickMesh;
        private Mesh sharedConcreteBlockMesh;
        private Task4_5.CameraController cameras;
        private ExcavatorController excavator;
        private DumpTruckController hauler;
        private BulldozerController dozerDriver;
        private Renderer gateSign;

        void Start()
        {
            // The site and pit already exist. Spawn loose cargo after DiggableEarth.Awake.
            LoadAssetsAndMaterials();
            SpawnGranularCargo(transform);
            BuildBulldozer(transform);
            BuildDumpTruck(transform);
            BuildExcavator(transform);
            IgnoreChassisCollisionsWithCargo(transform);
            cameras = Object.FindAnyObjectByType<Task4_5.CameraController>();
            excavator = GetComponentInChildren<ExcavatorController>();
            hauler = GetComponentInChildren<DumpTruckController>();
            dozerDriver = GetComponentInChildren<BulldozerController>();
            gateSign = GetComponentInChildren<TextMesh>()?.GetComponent<Renderer>();
        }

        void LateUpdate()
        {
            if (DieselInspection.InputBlocked) return;
            // The default TextMesh shader draws through objects even from behind the sign.
            if (gateSign == null || gateSign.name != "Gate_Sign") return;
            VehicleBase driver = VehicleBase.GetActiveVehicle();
            Camera view = driver != null ? driver.vehicleCamera : Camera.main;
            if (view != null)
                gateSign.enabled = Vector3.Dot(view.transform.position - gateSign.transform.position, gateSign.transform.forward) < 0f;
        }

        void OnGUI()
        {
            if (DieselInspection.InputBlocked) return;
            if (cameras == null || cameras.GetActiveIndex() != 4 || VehicleBase.GetActiveVehicle() != null) return;
            float x = Screen.width * 0.5f;
            float y = Screen.height - 155f;
            var style = new GUIStyle(GUI.skin.button) { fontSize = 17, fontStyle = FontStyle.Bold };
            float w = Mathf.Min(206f, (Screen.width - 30f) / 3f);
            if (excavator != null && GUI.Button(new Rect(x - 1.5f * w - 6, y, w, 44), "Экскаватор", style))
                excavator.EnterVehicle();
            if (hauler != null && GUI.Button(new Rect(x - 0.5f * w, y, w, 44), "Самосвал", style))
                hauler.EnterVehicle();
            if (dozerDriver != null && GUI.Button(new Rect(x + 0.5f * w + 6, y, w, 44), "Бульдозер", style))
                dozerDriver.EnterVehicle();
            if (excavator)
            {
                if (GUI.Button(new Rect(x - 235, y + 50, 228, 38), "Двигатель в разрезе  [B]", style))
                    excavator.Inspection.Open();
                if (GUI.Button(new Rect(x + 7, y + 50, 228, 38), excavator.IgnitionLabel, style))
                    excavator.ToggleIgnition();
            }
        }

        private static void RemoveCollider(Collider collider)
        {
            if (collider == null) return;
            if (Application.isPlaying) Destroy(collider);
            else DestroyImmediate(collider);
        }

        private void LoadAssetsAndMaterials()
        {
            Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

            Texture2D dirtColorTex = Resources.Load<Texture2D>("dirt_color");
            Texture2D dirtNormTex = Resources.Load<Texture2D>("dirt_normal");

            matDirt = CreateMat("Mat_Site_Dirt", litShader, Color.white, 0.08f, 0f);
            if (dirtColorTex != null)
            {
                matDirt.mainTexture = dirtColorTex;
                if (matDirt.HasProperty("_BaseMap")) matDirt.SetTexture("_BaseMap", dirtColorTex);
                matDirt.mainTextureScale = new Vector2(10f, 10f);
            }
            if (dirtNormTex != null && matDirt.HasProperty("_BumpMap"))
            {
                matDirt.SetTexture("_BumpMap", dirtNormTex);
                matDirt.EnableKeyword("_NORMALMAP");
            }

            Texture2D brickColorTex = Resources.Load<Texture2D>("brick_color");
            Texture2D brickNormTex = Resources.Load<Texture2D>("brick_normal");

            matBrick = CreateMat("Mat_Site_Brick", litShader, new Color(0.92f, 0.40f, 0.28f), 0.12f, 0f);
            if (brickColorTex != null)
            {
                matBrick.mainTexture = brickColorTex;
                if (matBrick.HasProperty("_BaseMap")) matBrick.SetTexture("_BaseMap", brickColorTex);
                matBrick.mainTextureScale = new Vector2(1.5f, 1.5f);
            }
            if (brickNormTex != null && matBrick.HasProperty("_BumpMap"))
            {
                matBrick.SetTexture("_BumpMap", brickNormTex);
                matBrick.EnableKeyword("_NORMALMAP");
            }

            Texture2D concreteColorTex = Resources.Load<Texture2D>("concrete_block_color");
            Texture2D concreteNormTex = Resources.Load<Texture2D>("concrete_block_normal");

            matConcrete = CreateMat("Mat_Site_Concrete", litShader, new Color(0.70f, 0.70f, 0.72f), 0.15f, 0.02f);
            matConcreteBlock = CreateMat("Mat_Site_ConcreteBlock", litShader, new Color(0.78f, 0.78f, 0.80f), 0.15f, 0.02f);
            if (concreteColorTex != null)
            {
                matConcreteBlock.mainTexture = concreteColorTex;
                if (matConcreteBlock.HasProperty("_BaseMap")) matConcreteBlock.SetTexture("_BaseMap", concreteColorTex);
                matConcreteBlock.mainTextureScale = new Vector2(1.2f, 1.2f);
            }
            if (concreteNormTex != null && matConcreteBlock.HasProperty("_BumpMap"))
            {
                matConcreteBlock.SetTexture("_BumpMap", concreteNormTex);
                matConcreteBlock.EnableKeyword("_NORMALMAP");
            }

            matYellow = CreateMat("Mat_Site_Yellow", litShader, new Color(0.96f, 0.65f, 0.04f), 0.18f, 0.05f);
            matOrange = CreateMat("Mat_Site_Orange", litShader, new Color(0.95f, 0.45f, 0.05f), 0.20f, 0.05f);
            matDarkMetal = CreateMat("Mat_Site_DarkMetal", litShader, new Color(0.18f, 0.19f, 0.21f), 0.25f, 0.65f);
            matRock = CreateMat("Mat_Site_Rock", litShader, new Color(0.48f, 0.49f, 0.51f), 0.12f, 0f);
            matWood = CreateMat("Mat_Site_Wood", litShader, new Color(0.58f, 0.42f, 0.26f), 0.15f, 0f);

            matGlass = CreateMat("Mat_Site_Glass", litShader, new Color(0.45f, 0.70f, 0.85f, 0.35f), 0.95f, 0.05f);
            matGlass.SetFloat("_Surface", 1); // 1 = Transparent
            matGlass.SetFloat("_Blend", 0);
            matGlass.SetOverrideTag("RenderType", "Transparent");
            matGlass.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            matGlass.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            matGlass.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            matGlass.SetInt("_ZWrite", 0);
            matGlass.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");

            matVehicles = Resources.Load<Material>("Mat_Vehicles");
            matEnvironment = Resources.Load<Material>("Mat_Environment");

            if (matVehicles == null) matVehicles = matYellow;
            if (matEnvironment == null) matEnvironment = matDarkMetal;

            prefabFence = Resources.Load<GameObject>("construction-fence");
            prefabBarrier = Resources.Load<GameObject>("construction-barrier");
            prefabCone = Resources.Load<GameObject>("construction-cone");
            prefabLight = Resources.Load<GameObject>("construction-light");
            prefabDumpster = Resources.Load<GameObject>("dumpster");
            prefabDebrisBolt = Resources.Load<GameObject>("debris-bolt");
            prefabDebrisPlate = Resources.Load<GameObject>("debris-plate-a");
        }

        private Material CreateMat(string name, Shader shader, Color color, float smoothness, float metallic)
        {
            Material m = new Material(shader);
            m.name = name;
            m.color = color;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f); // 0 = Off (Two-Sided)
            m.doubleSidedGI = true;
            return m;
        }

        private void ApplyMaterialRecursively(GameObject target, Material mat)
        {
            if (target == null || mat == null) return;
            Renderer[] rends = target.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rends.Length; i++)
            {
                if (rends[i] != null) rends[i].sharedMaterial = mat;
            }
        }

        private static Transform FindChildDeep(Transform parent, string name)
        {
            if (parent == null) return null;
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform child = parent.GetChild(i);
                if (child.name.Equals(name, System.StringComparison.OrdinalIgnoreCase)) return child;
                Transform deep = FindChildDeep(child, name);
                if (deep != null) return deep;
            }
            return null;
        }

        private static void StripColliders(GameObject target)
        {
            if (target == null) return;
            Collider[] cols = target.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++)
            {
                if (cols[i] != null) Object.Destroy(cols[i]);
            }
        }

        private void BuildGroundSlab(Transform root)
        {
            GameObject groundRoot = new GameObject("Site_Ground_Assembly");
            groundRoot.transform.SetParent(root, false);

            // 4 Ground slabs with central cutout for the deformable excavation pit:
            CreateGroundSection("Slab_East", groundRoot.transform, new Vector3(11.25f, 0f, 0f), new Vector3(15.5f, 0.40f, 42f));
            CreateGroundSection("Slab_West", groundRoot.transform, new Vector3(-14.75f, 0f, 0f), new Vector3(8.5f, 0.40f, 42f));
            CreateGroundSection("Slab_South", groundRoot.transform, new Vector3(-3.5f, 0f, -11.25f), new Vector3(14f, 0.40f, 19.5f));
            CreateGroundSection("Slab_North", groundRoot.transform, new Vector3(-3.5f, 0f, 16.75f), new Vector3(14f, 0.40f, 8.5f));

            CreateWall("Curb_North", root, new Vector3(0f, 0.32f, 21f), new Vector3(38f, 0.65f, 0.8f), matConcrete);
            CreateWall("Curb_South", root, new Vector3(0f, 0.32f, -21f), new Vector3(38f, 0.65f, 0.8f), matConcrete);
            CreateWall("Curb_West", root, new Vector3(-19f, 0.32f, 0f), new Vector3(0.8f, 0.65f, 42f), matConcrete);

            CreateWall("Curb_East_1", root, new Vector3(19f, 0.32f, 13.5f), new Vector3(0.8f, 0.65f, 15f), matConcrete);
            CreateWall("Curb_East_2", root, new Vector3(19f, 0.32f, -13.5f), new Vector3(0.8f, 0.65f, 15f), matConcrete);
        }

        private void CreateGroundSection(string name, Transform parent, Vector3 localPos, Vector3 localScale)
        {
            GameObject slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            slab.name = name;
            slab.transform.SetParent(parent, false);
            slab.transform.localPosition = localPos;
            slab.transform.localScale = localScale;
            slab.GetComponent<Renderer>().sharedMaterial = matDirt;
        }

        private void BuildRoadAccessApron(Transform root)
        {
            GameObject apron = GameObject.CreatePrimitive(PrimitiveType.Cube);
            apron.name = "Road_Access_Apron";
            apron.transform.SetParent(root, false);
            // Slab edge at local x=19, street edge at x=26. Match the top surface at both ends.
            const float run = 7f;
            const float drop = 0.38f;
            const float thickness = 0.24f;
            apron.transform.localRotation = Quaternion.Euler(0f, 0f, -Mathf.Atan2(drop, run) * Mathf.Rad2Deg);
            apron.transform.localPosition = new Vector3(22.5f, 0.01f, 0f) - apron.transform.up * (thickness / 2f);
            apron.transform.localScale = new Vector3(Mathf.Sqrt(run * run + drop * drop), thickness, 7.5f);
            apron.GetComponent<Renderer>().sharedMaterial = matConcrete;

            GameObject rampStripe = GameObject.CreatePrimitive(PrimitiveType.Cube);
            rampStripe.name = "Yellow_Access_Stripe";
            rampStripe.transform.SetParent(apron.transform, false);
            rampStripe.transform.localPosition = new Vector3(0.45f, 0.525f, 0f);
            rampStripe.transform.localScale = new Vector3(0.08f, 0.05f, 0.95f);
            rampStripe.GetComponent<Renderer>().sharedMaterial = matYellow;
            RemoveCollider(rampStripe.GetComponent<Collider>());

            CreateWall("Gate_Sidewalk_North", root, new Vector3(24.2f, -0.12f, 14.875f),
                new Vector3(3.6f, 0.16f, 22.25f), matConcrete);
            CreateWall("Gate_Sidewalk_South", root, new Vector3(24.2f, -0.12f, -4.875f),
                new Vector3(3.6f, 0.16f, 2.25f), matConcrete);
        }

        private GameObject CreateWall(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = name;
            wall.transform.SetParent(parent, false);
            wall.transform.localPosition = pos;
            wall.transform.localScale = scale;
            wall.GetComponent<Renderer>().sharedMaterial = mat;
            return wall;
        }

        private void BuildPerimeterEnclosure(Transform root)
        {
            BuildFenceAlongLine(root, new Vector3(-18.5f, 0.20f, 20.5f), new Vector3(18.5f, 0.20f, 20.5f));
            BuildFenceAlongLine(root, new Vector3(-18.5f, 0.20f, -20.5f), new Vector3(18.5f, 0.20f, -20.5f));
            BuildFenceAlongLine(root, new Vector3(-18.5f, 0.20f, -20.5f), new Vector3(-18.5f, 0.20f, 20.5f));
            BuildFenceAlongLine(root, new Vector3(18.5f, 0.20f, 5.0f), new Vector3(18.5f, 0.20f, 20.5f));
            BuildFenceAlongLine(root, new Vector3(18.5f, 0.20f, -20.5f), new Vector3(18.5f, 0.20f, -5.0f));

            BuildGateWarningBarriers(root);
            BuildBillboard(root);
            BuildFloodlights(root);
        }

        private void BuildFenceAlongLine(Transform root, Vector3 start, Vector3 end)
        {
            float dist = Vector3.Distance(start, end);
            int count = Mathf.Max(1, Mathf.RoundToInt(dist / 2.2f));
            Vector3 dir = (end - start).normalized;
            Quaternion rot = Quaternion.LookRotation(dir);

            for (int i = 0; i < count; i++)
            {
                Vector3 p = Vector3.Lerp(start, end, (i + 0.5f) / count);

                if (prefabFence != null)
                {
                    GameObject fence = Instantiate(prefabFence, root);
                    fence.name = "Construction_Fence";
                    fence.transform.localPosition = p;
                    fence.transform.localRotation = rot;
                    ApplyMaterialRecursively(fence, matEnvironment);

                    // Kenney fence is ~0.38 x 0.18 m: stretch one panel to span the gap (length along local Z) and 2 m high
                    Bounds fb = GetRendererBounds(fence.GetComponentsInChildren<Renderer>());
                    float panelLen = Mathf.Max(Mathf.Abs(Vector3.Dot(fb.size, dir)), 0.01f);
                    float lenScale = (dist / count) / panelLen;
                    float heightScale = 2.0f / Mathf.Max(fb.size.y, 0.01f);
                    fence.transform.localScale = new Vector3(lenScale, heightScale, lenScale);
                    SnapToGround(fence, 0.20f);

                    BoxCollider col = fence.GetComponent<BoxCollider>();
                    if (col == null) col = fence.AddComponent<BoxCollider>();
                    FitBoxColliderToRenderers(fence);
                }
                else
                {
                    GameObject panel = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    panel.name = "Fence_Panel";
                    panel.transform.SetParent(root, false);
                    panel.transform.localPosition = p + Vector3.up * 1f;
                    panel.transform.localRotation = rot;
                    panel.transform.localScale = new Vector3(0.04f, 1.8f, 2.2f);
                    panel.GetComponent<Renderer>().sharedMaterial = matDarkMetal;
                }
            }
        }

        // targetBottomY is in the parent's local space (site root sits at y=0.20, so slab top is local 0.20)
        private void SnapToGround(GameObject obj, float targetBottomY = 0.20f)
        {
            if (obj == null) return;
            Renderer[] rends = obj.GetComponentsInChildren<Renderer>();
            if (rends != null && rends.Length > 0)
            {
                Bounds b = GetRendererBounds(rends);
                float worldTargetY = obj.transform.parent != null
                    ? obj.transform.parent.TransformPoint(0f, targetBottomY, 0f).y
                    : targetBottomY;
                obj.transform.position += Vector3.up * (worldTargetY - b.min.y);
            }
        }

        private static Bounds GetRendererBounds(Renderer[] rends)
        {
            Bounds b = rends[0].bounds;
            for (int r = 1; r < rends.Length; r++) b.Encapsulate(rends[r].bounds);
            return b;
        }

        // Uniformly rescales a (tiny) Kenney prop so its visual height matches a real-world size in metres
        private static void FitToHeight(GameObject obj, float targetHeight)
        {
            Renderer[] rends = obj.GetComponentsInChildren<Renderer>();
            if (rends == null || rends.Length == 0) return;
            float h = GetRendererBounds(rends).size.y;
            if (h < 0.0001f) return;
            obj.transform.localScale *= targetHeight / h;
        }

        // Resizes the root BoxCollider to wrap the visual meshes (in the object's local space)
        private static void FitBoxColliderToRenderers(GameObject obj)
        {
            BoxCollider col = obj.GetComponent<BoxCollider>();
            Renderer[] rends = obj.GetComponentsInChildren<Renderer>();
            if (col == null || rends == null || rends.Length == 0) return;
            Bounds wb = GetRendererBounds(rends);
            Bounds lb = new Bounds(obj.transform.InverseTransformPoint(wb.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = new Vector3(
                    (i & 1) == 0 ? wb.min.x : wb.max.x,
                    (i & 2) == 0 ? wb.min.y : wb.max.y,
                    (i & 4) == 0 ? wb.min.z : wb.max.z);
                lb.Encapsulate(obj.transform.InverseTransformPoint(corner));
            }
            col.center = lb.center;
            col.size = lb.size;
        }

        private void BuildGateWarningBarriers(Transform root)
        {
            Vector3[] barrierPositions = new Vector3[]
            {
                new Vector3(18.2f, 0.20f, 4.6f),
                new Vector3(18.2f, 0.20f, -4.6f),
                new Vector3(16.0f, 0.20f, 4.6f),
                new Vector3(16.0f, 0.20f, -4.6f)
            };

            for (int i = 0; i < barrierPositions.Length; i++)
            {
                GameObject bar = null;
                if (prefabBarrier != null)
                {
                    bar = Instantiate(prefabBarrier, root);
                    bar.name = "Construction_Barrier_" + i;
                    bar.transform.localPosition = barrierPositions[i];
                    bar.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                    FitToHeight(bar, 1.0f);
                    ApplyMaterialRecursively(bar, matEnvironment);

                    MeshFilter mf = bar.GetComponentInChildren<MeshFilter>();
                    if (mf != null && mf.sharedMesh != null)
                    {
                        MeshCollider mc = mf.gameObject.GetComponent<MeshCollider>();
                        if (mc == null) mc = mf.gameObject.AddComponent<MeshCollider>();
                    }
                    else if (bar.GetComponent<Collider>() == null)
                    {
                        bar.AddComponent<BoxCollider>();
                    }

                    SnapToGround(bar, 0.20f);
                }
                else
                {
                    bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    bar.name = "Warning_Barrier_" + i;
                    bar.transform.SetParent(root, false);
                    bar.transform.localPosition = barrierPositions[i] + Vector3.up * 0.55f;
                    bar.transform.localScale = new Vector3(0.55f, 1.1f, 2.4f);
                    bar.GetComponent<Renderer>().sharedMaterial = matOrange;
                    SnapToGround(bar, 0.20f);
                }
            }

            Vector3[] conePositions = new Vector3[]
            {
                new Vector3(18.4f, 0.20f, 3.6f),
                new Vector3(18.4f, 0.20f, -3.6f),
                new Vector3(15.8f, 0.20f, 3.6f),
                new Vector3(15.8f, 0.20f, -3.6f)
            };

            for (int i = 0; i < conePositions.Length; i++)
            {
                if (prefabCone != null)
                {
                    GameObject cone = Instantiate(prefabCone, root);
                    cone.name = "Traffic_Cone_" + i;
                    cone.transform.localPosition = conePositions[i];
                    FitToHeight(cone, 0.75f);
                    ApplyMaterialRecursively(cone, matEnvironment);
                    if (cone.GetComponent<Collider>() == null) cone.AddComponent<BoxCollider>();
                    FitBoxColliderToRenderers(cone);
                    SnapToGround(cone, 0.20f);
                }
                else
                {
                    GameObject cone = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    cone.name = "Traffic_Cone_" + i;
                    cone.transform.SetParent(root, false);
                    cone.transform.localPosition = conePositions[i] + Vector3.up * 0.45f;
                    cone.transform.localScale = new Vector3(0.65f, 0.95f, 0.65f);
                    cone.GetComponent<Renderer>().sharedMaterial = matOrange;
                    SnapToGround(cone, 0.20f);
                }
            }
        }

        private void BuildBillboard(Transform root)
        {
            GameObject board = new GameObject("Site_Information_Board");
            board.transform.SetParent(root, false);
            board.transform.localPosition = new Vector3(19.65f, -0.20f, 8.5f);
            board.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);

            GameObject postL = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            postL.transform.SetParent(board.transform, false);
            postL.transform.localPosition = new Vector3(-1.6f, 1.8f, 0f);
            postL.transform.localScale = new Vector3(0.1f, 1.8f, 0.1f);
            postL.GetComponent<Renderer>().sharedMaterial = matDarkMetal;

            GameObject postR = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            postR.transform.SetParent(board.transform, false);
            postR.transform.localPosition = new Vector3(1.6f, 1.8f, 0f);
            postR.transform.localScale = new Vector3(0.1f, 1.8f, 0.1f);
            postR.GetComponent<Renderer>().sharedMaterial = matDarkMetal;

            GameObject panel = GameObject.CreatePrimitive(PrimitiveType.Cube);
            panel.transform.SetParent(board.transform, false);
            panel.transform.localPosition = new Vector3(0f, 2.4f, 0f);
            panel.transform.localScale = new Vector3(3.6f, 1.8f, 0.08f);
            panel.GetComponent<Renderer>().sharedMaterial = matYellow;

            GameObject textPlate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            textPlate.transform.SetParent(board.transform, false);
            textPlate.transform.localPosition = new Vector3(0f, 2.4f, -0.05f);
            textPlate.transform.localScale = new Vector3(3.3f, 1.5f, 0.02f);
            textPlate.GetComponent<Renderer>().sharedMaterial = matDarkMetal;
            RemoveCollider(textPlate.GetComponent<Collider>());

            var lettering = new GameObject("Gate_Sign").AddComponent<TextMesh>();
            lettering.transform.SetParent(board.transform, false);
            lettering.transform.localPosition = new Vector3(0f, 2.4f, -0.07f);
            lettering.anchor = TextAnchor.MiddleCenter;
            lettering.alignment = TextAlignment.Center;
            lettering.fontSize = 84;
            lettering.characterSize = 0.037f;
            lettering.fontStyle = FontStyle.Bold;
            lettering.color = Color.white;
            lettering.text = "СТРОЙПЛОЩАДКА\n←  ВЪЕЗД";
        }

        private void BuildFloodlights(Transform root)
        {
            Vector3[] floodlightPos = new Vector3[]
            {
                new Vector3(-17.5f, 0.20f, 19.5f),
                new Vector3(17.5f, 0.20f, 19.5f),
                new Vector3(-17.5f, 0.20f, -19.5f)
            };

            for (int i = 0; i < floodlightPos.Length; i++)
            {
                GameObject pole = null;
                if (prefabLight != null)
                {
                    pole = Instantiate(prefabLight, root);
                    pole.name = "Construction_Light_Tower_" + i;
                    pole.transform.localPosition = floodlightPos[i];
                    FitToHeight(pole, 1.1f); // Kenney "construction-light" is a warning-lamp barrel, not a mast
                    SnapToGround(pole, 0.20f);
                    ApplyMaterialRecursively(pole, matEnvironment);
                }
                else
                {
                    pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    pole.name = "Floodlight_Pole_" + i;
                    pole.transform.SetParent(root, false);
                    pole.transform.localPosition = floodlightPos[i] + Vector3.up * 4.8f;
                    pole.transform.localScale = new Vector3(0.16f, 4.8f, 0.16f);
                    pole.GetComponent<Renderer>().sharedMaterial = matDarkMetal;
                }

                GameObject lightObj = new GameObject("Light_Source");
                lightObj.transform.SetParent(pole.transform, false);
                // Floodlight at least 5 m above the slab (or at the top of a taller procedural pole), independent of prefab scale
                Bounds poleBounds = GetRendererBounds(pole.GetComponentsInChildren<Renderer>());
                lightObj.transform.position = new Vector3(pole.transform.position.x,
                    Mathf.Max(poleBounds.max.y - 0.2f, poleBounds.min.y + 5f), pole.transform.position.z);
                Light l = lightObj.AddComponent<Light>();
                l.type = LightType.Spot;
                l.range = 38f;
                l.spotAngle = 78f;
                l.intensity = 2.6f;
                l.color = new Color(1f, 0.96f, 0.88f);
                lightObj.transform.localRotation = Quaternion.Euler(65f, 0f, 0f);
            }
        }

        private void BuildSitePropsAndDumpsters(Transform root)
        {
            if (prefabDumpster != null)
            {
                GameObject dump1 = Instantiate(prefabDumpster, root);
                dump1.name = "Site_Dumpster_1";
                dump1.transform.localPosition = new Vector3(13.5f, 0.20f, 15.0f);
                dump1.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
                FitToHeight(dump1, 1.4f);
                SnapToGround(dump1, 0.20f);
                ApplyMaterialRecursively(dump1, matEnvironment);
                if (dump1.GetComponent<Collider>() == null) dump1.AddComponent<BoxCollider>();
                FitBoxColliderToRenderers(dump1);

                GameObject dump2 = Instantiate(prefabDumpster, root);
                dump2.name = "Site_Dumpster_2";
                dump2.transform.localPosition = new Vector3(13.5f, 0.20f, 12.0f);
                dump2.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
                FitToHeight(dump2, 1.4f);
                SnapToGround(dump2, 0.20f);
                ApplyMaterialRecursively(dump2, matEnvironment);
                if (dump2.GetComponent<Collider>() == null) dump2.AddComponent<BoxCollider>();
                FitBoxColliderToRenderers(dump2);
            }

            Vector3[] debrisSpots = new Vector3[]
            {
                new Vector3(11.5f, 0.22f, 8.5f),
                new Vector3(12.5f, 0.22f, -14.5f),
                new Vector3(-12.5f, 0.22f, 12.5f)
            };

            for (int i = 0; i < debrisSpots.Length; i++)
            {
                if (prefabDebrisPlate != null)
                {
                    GameObject dp = Instantiate(prefabDebrisPlate, root);
                    dp.name = "Debris_Plate_" + i;
                    dp.transform.localPosition = debrisSpots[i];
                    dp.transform.localScale = Vector3.one * 1.5f;
                    ApplyMaterialRecursively(dp, matVehicles);
                    RemoveCollider(dp.GetComponent<Collider>());
                }
                if (prefabDebrisBolt != null)
                {
                    GameObject db = Instantiate(prefabDebrisBolt, root);
                    db.name = "Debris_Bolt_" + i;
                    db.transform.localPosition = debrisSpots[i] + new Vector3(0.4f, 0f, 0.3f);
                    db.transform.localScale = Vector3.one * 1.5f;
                    ApplyMaterialRecursively(db, matVehicles);
                    RemoveCollider(db.GetComponent<Collider>());
                }
            }
        }

        private void BuildExcavationPit(Transform root)
        {
            GameObject pit = new GameObject("Excavation_Pit");
            pit.transform.SetParent(root, false);
            pit.transform.localPosition = new Vector3(-3.5f, 0.20f, 5.5f);

            // Perimeter safety retaining walls (West and North only, East and South open for vehicle access)
            CreateWall("Pit_Wall_N", pit.transform, new Vector3(0f, 0.45f, 7.0f), new Vector3(14f, 0.9f, 0.5f), matConcrete);
            CreateWall("Pit_Wall_W", pit.transform, new Vector3(-7.0f, 0.45f, 0f), new Vector3(0.5f, 0.9f, 14f), matConcrete);

            // Real-time diggable deformable earth zone
            DiggableEarth de = pit.AddComponent<DiggableEarth>();
            de.sizeX = 14f;
            de.sizeZ = 14f;
            de.matDirt = matDirt;
            de.matRock = matRock;
            pit.GetComponent<MeshRenderer>().sharedMaterial = matDirt;
            de.BuildInitialTerrainGrid();
        }

        private void BuildFoundationUnderConstruction(Transform root)
        {
            GameObject fnd = new GameObject("Foundation_Zone");
            fnd.transform.SetParent(root, false);
            fnd.transform.localPosition = new Vector3(-6f, 0.20f, -10f);

            CreateWall("Footing_Base", fnd.transform, new Vector3(0f, 0.15f, 0f), new Vector3(15f, 0.35f, 13f), matConcrete);

            Vector3[] colPositions = new Vector3[]
            {
                new Vector3(-5.5f, 1.6f, -4.5f),
                new Vector3(0f, 1.6f, -4.5f),
                new Vector3(5.5f, 1.6f, -4.5f),
                new Vector3(-5.5f, 1.6f, 4.5f),
                new Vector3(0f, 1.6f, 4.5f),
                new Vector3(5.5f, 1.6f, 4.5f)
            };

            for (int i = 0; i < colPositions.Length; i++)
            {
                GameObject col = GameObject.CreatePrimitive(PrimitiveType.Cube);
                col.name = "Concrete_Column_" + i;
                col.transform.SetParent(fnd.transform, false);
                col.transform.localPosition = colPositions[i];
                col.transform.localScale = new Vector3(1.1f, 3.0f, 1.1f);
                col.GetComponent<Renderer>().sharedMaterial = matConcrete;

                for (int r = 0; r < 4; r++)
                {
                    GameObject rebar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    rebar.name = "Rebar_" + r;
                    rebar.transform.SetParent(col.transform, false);
                    float rx = (r % 2 == 0) ? -0.35f : 0.35f;
                    float rz = (r < 2) ? -0.35f : 0.35f;
                    rebar.transform.localPosition = new Vector3(rx, 0.72f, rz);
                    rebar.transform.localScale = new Vector3(0.06f, 0.38f, 0.06f);
                    rebar.GetComponent<Renderer>().sharedMaterial = matDarkMetal;
                    RemoveCollider(rebar.GetComponent<Collider>());
                }
            }
        }

        private GameObject CreateClayBrick(string name, Transform parent, Vector3 localPos, Quaternion localRot)
        {
            GameObject brick = new GameObject(name);
            brick.transform.SetParent(parent, false);
            brick.transform.localPosition = localPos;
            brick.transform.localRotation = localRot;

            MeshFilter mf = brick.AddComponent<MeshFilter>();
            if (sharedClayBrickMesh == null)
            {
                sharedClayBrickMesh = ConstructionMeshFactory.CreateClayBrickMesh();
            }
            mf.sharedMesh = sharedClayBrickMesh;

            MeshRenderer mr = brick.AddComponent<MeshRenderer>();
            mr.sharedMaterial = matBrick;

            BoxCollider bc = brick.AddComponent<BoxCollider>();
            bc.size = new Vector3(0.48f, 0.22f, 0.28f);

            PhysicsMaterial physMat = new PhysicsMaterial("BrickPhysMat")
            {
                dynamicFriction = 0.82f,
                staticFriction = 0.92f,
                bounciness = 0.0f
            };
            bc.sharedMaterial = physMat;

            Rigidbody rb = brick.AddComponent<Rigidbody>();
            rb.mass = 3.8f;
            rb.linearDamping = 1.2f;
            rb.angularDamping = 2.4f;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.interpolation = RigidbodyInterpolation.Interpolate;

            GranularItem gi = brick.AddComponent<GranularItem>();
            gi.itemType = GranularItem.GranularType.Brick;

            PickupableItem pi = brick.AddComponent<PickupableItem>();
            pi.itemName = "Красный кирпич с пустотами";
            pi.rb = rb;

            return brick;
        }

        private GameObject CreateConcreteBlockFBS(string name, Transform parent, Vector3 localPos, Quaternion localRot)
        {
            GameObject block = new GameObject(name);
            block.transform.SetParent(parent, false);
            block.transform.localPosition = localPos;
            block.transform.localRotation = localRot;

            MeshFilter mf = block.AddComponent<MeshFilter>();
            if (sharedConcreteBlockMesh == null)
            {
                sharedConcreteBlockMesh = ConstructionMeshFactory.CreateConcreteBlockFBSMesh();
            }
            mf.sharedMesh = sharedConcreteBlockMesh;

            MeshRenderer mr = block.AddComponent<MeshRenderer>();
            mr.sharedMaterial = matConcreteBlock;

            BoxCollider bc = block.AddComponent<BoxCollider>();
            bc.size = new Vector3(0.78f, 0.38f, 0.38f);

            PhysicsMaterial physMat = new PhysicsMaterial("ConcreteBlockPhysMat")
            {
                dynamicFriction = 0.88f,
                staticFriction = 0.95f,
                bounciness = 0.0f
            };
            bc.sharedMaterial = physMat;

            Rigidbody rb = block.AddComponent<Rigidbody>();
            rb.mass = 65f;
            rb.linearDamping = 1.4f;
            rb.angularDamping = 2.6f;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.interpolation = RigidbodyInterpolation.Interpolate;

            GranularItem gi = block.AddComponent<GranularItem>();
            gi.itemType = GranularItem.GranularType.Brick;

            PickupableItem pi = block.AddComponent<PickupableItem>();
            pi.itemName = "Фундаментный блок ФБС";
            pi.rb = rb;

            return block;
        }

        private static readonly string[] stoneModelNames = new string[]
        {
            "rock_smallA", "rock_smallB", "rock_smallC", "stone_smallA", "stone_smallB", "rock_largeA", "stone_largeA"
        };

        private GameObject CreateSoilChunk(string name, Transform parent, Vector3 localPos, Quaternion localRot, int seed, float size = 0.46f)
        {
            var chunk = new GameObject(name);
            chunk.transform.SetParent(parent, false);
            chunk.transform.localPosition = localPos;
            chunk.transform.localRotation = localRot;
            var mesh = ConstructionMeshFactory.CreateSoilChunkMesh(seed, size);
            chunk.AddComponent<MeshFilter>().sharedMesh = mesh;
            chunk.AddComponent<MeshRenderer>().sharedMaterial = matDirt;
            MeshCollider mc = chunk.AddComponent<MeshCollider>();
            mc.sharedMesh = mesh;
            mc.convex = true;

            PhysicsMaterial physMat = new PhysicsMaterial("SoilChunkPhysMat")
            {
                dynamicFriction = 0.90f,
                staticFriction = 0.98f,
                bounciness = 0.0f
            };
            mc.sharedMaterial = physMat;

            Rigidbody rb = chunk.GetComponent<Rigidbody>();
            if (rb == null) rb = chunk.AddComponent<Rigidbody>();
            rb.mass = 2.2f;
            rb.linearDamping = 1.3f;
            rb.angularDamping = 2.5f;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.interpolation = RigidbodyInterpolation.Interpolate;

            GranularItem gi = chunk.GetComponent<GranularItem>();
            if (gi == null) gi = chunk.AddComponent<GranularItem>();
            gi.itemType = GranularItem.GranularType.Sand;

            PickupableItem pi = chunk.GetComponent<PickupableItem>();
            if (pi == null) pi = chunk.AddComponent<PickupableItem>();
            pi.itemName = "Ком природного грунта";
            pi.rb = rb;

            return chunk;
        }

        private GameObject CreateQuarryStone(string name, Transform parent, Vector3 localPos, Quaternion localRot, int seed, float size = 0.62f)
        {
            GameObject stone = null;
            string modelName = stoneModelNames[Mathf.Abs(seed + 3) % stoneModelNames.Length];
            GameObject prefab = Resources.Load<GameObject>(modelName);

            if (prefab != null)
            {
                stone = Instantiate(prefab, parent);
                stone.name = name;
                stone.transform.localPosition = localPos;
                stone.transform.localRotation = localRot;
                stone.transform.localScale = Vector3.one * (size * 2.2f);
                StripColliders(stone);
                ApplyMaterialRecursively(stone, matRock);
            }
            else
            {
                stone = new GameObject(name);
                stone.transform.SetParent(parent, false);
                stone.transform.localPosition = localPos;
                stone.transform.localRotation = localRot;

                MeshFilter mf = stone.AddComponent<MeshFilter>();
                mf.sharedMesh = ConstructionMeshFactory.CreateQuarryStoneMesh(seed, size);

                MeshRenderer mr = stone.AddComponent<MeshRenderer>();
                mr.sharedMaterial = matRock;
            }

            // Imported rock meshes are non-readable in standalone builds.
            var rockMesh = stone.GetComponentInChildren<MeshFilter>();
            var mc = rockMesh.gameObject.AddComponent<BoxCollider>();
            mc.center = rockMesh.sharedMesh.bounds.center;
            mc.size = rockMesh.sharedMesh.bounds.size * 0.9f;

            PhysicsMaterial physMat = new PhysicsMaterial("QuarryStonePhysMat")
            {
                dynamicFriction = 0.85f,
                staticFriction = 0.92f,
                bounciness = 0.0f
            };
            mc.sharedMaterial = physMat;

            Rigidbody rb = stone.GetComponent<Rigidbody>();
            if (rb == null) rb = stone.AddComponent<Rigidbody>();
            rb.mass = 5.2f;
            rb.linearDamping = 1.2f;
            rb.angularDamping = 2.2f;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.interpolation = RigidbodyInterpolation.Interpolate;

            GranularItem gi = stone.GetComponent<GranularItem>();
            if (gi == null) gi = stone.AddComponent<GranularItem>();
            gi.itemType = GranularItem.GranularType.Rock;

            PickupableItem pi = stone.GetComponent<PickupableItem>();
            if (pi == null) pi = stone.AddComponent<PickupableItem>();
            pi.itemName = "Дробленый скальный камень";
            pi.rb = rb;

            return stone;
        }

        private void SpawnGranularCargo(Transform root)
        {
            GameObject cargoRoot = new GameObject("Granular_Piles");
            cargoRoot.transform.SetParent(root, false);

            if (DiggableEarth.Instance != null)
            {
                DiggableEarth.Instance.cargoRoot = cargoRoot.transform;
            }

            // Stockpile beside the foundation. Keep the deformable pit clear for the bucket.
            for (int i = 0; i < 22; i++)
            {
                float rx = Random.Range(5f, 8.2f);
                float rz = Random.Range(-13f, -9.8f);
                float ry = Random.Range(0.24f, 0.44f);
                CreateSoilChunk("Soil_Chunk_" + i, cargoRoot.transform, new Vector3(rx, ry, rz), Random.rotation, i + 1, Random.Range(0.40f, 0.55f));
            }

            for (int i = 0; i < 14; i++)
            {
                float rx = Random.Range(5f, 8.2f);
                float rz = Random.Range(-13f, -9.8f);
                float ry = Random.Range(0.28f, 0.52f);
                CreateQuarryStone("Quarry_Stone_" + i, cargoRoot.transform, new Vector3(rx, ry, rz), Random.rotation, i + 1, Random.Range(0.50f, 0.72f));
            }

            for (int i = 0; i < 12; i++)
            {
                float bx = Random.Range(5.2f, 8f);
                float bz = Random.Range(-12.8f, -10.2f);
                float by = 0.22f + (i % 3) * 0.24f;
                CreateClayBrick("Brick_" + i, cargoRoot.transform, new Vector3(bx, by, bz), Quaternion.Euler(0f, (i % 2) * 90f, 0f));
            }

            for (int i = 0; i < 4; i++)
            {
                float fx = 6.2f + (i % 2) * 1.1f;
                float fz = -12.2f + (i / 2) * 0.95f;
                CreateConcreteBlockFBS("Block_FBS_" + i, cargoRoot.transform, new Vector3(fx, 0.24f, fz), Quaternion.identity);
            }

            // 2. BULLDOZER EARTHMOVING ZONE (northern trench in front of bulldozer blade!)
            for (int i = 22; i < 38; i++)
            {
                float rx = Random.Range(1.8f, 4.4f);
                float rz = Random.Range(11.5f, 15.5f);
                float ry = Random.Range(0.24f, 0.44f);
                CreateSoilChunk("Soil_Chunk_" + i, cargoRoot.transform, new Vector3(rx, ry, rz), Random.rotation, i + 50, Random.Range(0.40f, 0.55f));
            }

            for (int i = 14; i < 24; i++)
            {
                float rx = Random.Range(1.8f, 4.4f);
                float rz = Random.Range(11.5f, 15.5f);
                float ry = Random.Range(0.28f, 0.52f);
                CreateQuarryStone("Quarry_Stone_" + i, cargoRoot.transform, new Vector3(rx, ry, rz), Random.rotation, i + 50, Random.Range(0.50f, 0.72f));
            }

            for (int i = 4; i < 8; i++)
            {
                float fx = 2.2f + (i % 2) * 1.2f;
                float fz = 13.0f + ((i - 4) / 2) * 1.1f;
                CreateConcreteBlockFBS("Block_FBS_" + i, cargoRoot.transform, new Vector3(fx, 0.24f, fz), Quaternion.identity);
            }

            // 3. HAUL ROAD & LOADING ZONE (neatly stacked bricks & blocks near dump truck)
            for (int i = 12; i < 28; i++)
            {
                float bx = Random.Range(1.6f, 3.6f);
                float bz = Random.Range(-8.0f, -5.0f);
                float by = 0.22f + ((i - 12) % 4) * 0.24f;
                CreateClayBrick("Brick_" + i, cargoRoot.transform, new Vector3(bx, by, bz), Quaternion.Euler(0f, (i % 2) * 90f, 0f));
            }

            for (int i = 8; i < 14; i++)
            {
                float fx = 2.6f + ((i - 8) % 2) * 1.1f;
                float fz = -7.5f + ((i - 8) / 2) * 1.0f;
                CreateConcreteBlockFBS("Block_FBS_" + i, cargoRoot.transform, new Vector3(fx, 0.24f, fz), Quaternion.identity);
            }

            SpawnCraneContainers(cargoRoot.transform);
        }

        private void SpawnCraneContainers(Transform cargoRoot)
        {
            // Cargo 1: Heavy Industrial Blue Site Container
            CreateSiteContainer("Cargo_Site_Container_Blue", cargoRoot, new Vector3(-12f, 0.22f, -8f), matDarkMetal, new Color(0.18f, 0.42f, 0.72f), 450f);

            // Cargo 2: Heavy Industrial Red Equipment Container
            CreateSiteContainer("Cargo_Site_Container_Red", cargoRoot, new Vector3(-11f, 0.22f, 0f), matDarkMetal, new Color(0.85f, 0.22f, 0.18f), 450f);

            // Cargo 3: Stacked Precast Reinforced Concrete Slabs
            CreateConcreteSlabBundle("Cargo_Concrete_Slabs", cargoRoot, new Vector3(-8f, 0.22f, -4f), 380f);

            // Cargo 4: Timber Euro-Pallet with Stacked Red Bricks
            CreateBrickPalletBundle("Cargo_Brick_Pallet", cargoRoot, new Vector3(-7f, 0.22f, 4f), 240f);
        }

        private GameObject CreateSiteContainer(string name, Transform parent, Vector3 localPos, Material trimMat, Color bodyColor, float mass)
        {
            GameObject container = new GameObject(name);
            container.transform.SetParent(parent, false);
            container.transform.localPosition = localPos;

            Material bodyMat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
            bodyMat.color = bodyColor;

            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.name = "Container_Shell";
            body.transform.SetParent(container.transform, false);
            body.transform.localPosition = new Vector3(0f, 1.15f, 0f);
            body.transform.localScale = new Vector3(2.4f, 2.3f, 4.8f);
            body.GetComponent<Renderer>().sharedMaterial = bodyMat;
            Object.Destroy(body.GetComponent<Collider>());

            Vector3[] postPositions = new Vector3[]
            {
                new Vector3(-1.18f, 1.15f, -2.38f),
                new Vector3(1.18f, 1.15f, -2.38f),
                new Vector3(-1.18f, 1.15f, 2.38f),
                new Vector3(1.18f, 1.15f, 2.38f)
            };
            for (int i = 0; i < postPositions.Length; i++)
            {
                GameObject post = GameObject.CreatePrimitive(PrimitiveType.Cube);
                post.name = "Corner_Post_" + i;
                post.transform.SetParent(container.transform, false);
                post.transform.localPosition = postPositions[i];
                post.transform.localScale = new Vector3(0.14f, 2.34f, 0.14f);
                post.GetComponent<Renderer>().sharedMaterial = trimMat;
                Object.Destroy(post.GetComponent<Collider>());
            }

            BoxCollider bc = container.AddComponent<BoxCollider>();
            bc.size = new Vector3(2.45f, 2.3f, 4.85f);
            bc.center = new Vector3(0f, 1.15f, 0f);

            Rigidbody rb = container.AddComponent<Rigidbody>();
            rb.mass = mass;
            rb.linearDamping = 1.2f;
            rb.angularDamping = 2.5f;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            rb.isKinematic = true;

            GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "Hoist_Ring";
            ring.transform.SetParent(container.transform, false);
            ring.transform.localPosition = new Vector3(0f, 2.45f, 0f);
            ring.transform.localScale = new Vector3(0.35f, 0.22f, 0.35f);
            ring.GetComponent<Renderer>().sharedMaterial = trimMat;
            Object.Destroy(ring.GetComponent<Collider>());

            return container;
        }

        private GameObject CreateConcreteSlabBundle(string name, Transform parent, Vector3 localPos, float mass)
        {
            GameObject bundle = new GameObject(name);
            bundle.transform.SetParent(parent, false);
            bundle.transform.localPosition = localPos;

            for (int i = 0; i < 3; i++)
            {
                GameObject slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
                slab.name = "Concrete_Slab_" + i;
                slab.transform.SetParent(bundle.transform, false);
                slab.transform.localPosition = new Vector3(0f, 0.18f + i * 0.34f, 0f);
                slab.transform.localScale = new Vector3(2.2f, 0.26f, 3.6f);
                slab.GetComponent<Renderer>().sharedMaterial = matConcrete;
                Object.Destroy(slab.GetComponent<Collider>());
            }

            BoxCollider bc = bundle.AddComponent<BoxCollider>();
            bc.size = new Vector3(2.25f, 1.05f, 3.65f);
            bc.center = new Vector3(0f, 0.52f, 0f);

            Rigidbody rb = bundle.AddComponent<Rigidbody>();
            rb.mass = mass;
            rb.linearDamping = 1.2f;
            rb.angularDamping = 2.5f;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            rb.isKinematic = true;

            GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "Hoist_Ring";
            ring.transform.SetParent(bundle.transform, false);
            ring.transform.localPosition = new Vector3(0f, 1.20f, 0f);
            ring.transform.localScale = new Vector3(0.35f, 0.20f, 0.35f);
            ring.GetComponent<Renderer>().sharedMaterial = matDarkMetal;
            Object.Destroy(ring.GetComponent<Collider>());

            return bundle;
        }

        private GameObject CreateBrickPalletBundle(string name, Transform parent, Vector3 localPos, float mass)
        {
            GameObject pallet = new GameObject(name);
            pallet.transform.SetParent(parent, false);
            pallet.transform.localPosition = localPos;

            GameObject basePallet = GameObject.CreatePrimitive(PrimitiveType.Cube);
            basePallet.name = "Wood_Pallet_Base";
            basePallet.transform.SetParent(pallet.transform, false);
            basePallet.transform.localPosition = new Vector3(0f, 0.10f, 0f);
            basePallet.transform.localScale = new Vector3(1.8f, 0.18f, 1.8f);
            basePallet.GetComponent<Renderer>().sharedMaterial = matWood;
            Object.Destroy(basePallet.GetComponent<Collider>());

            GameObject brickStack = GameObject.CreatePrimitive(PrimitiveType.Cube);
            brickStack.name = "Brick_Stack_Block";
            brickStack.transform.SetParent(pallet.transform, false);
            brickStack.transform.localPosition = new Vector3(0f, 0.65f, 0f);
            brickStack.transform.localScale = new Vector3(1.6f, 0.90f, 1.6f);
            brickStack.GetComponent<Renderer>().sharedMaterial = matBrick;
            Object.Destroy(brickStack.GetComponent<Collider>());

            BoxCollider bc = pallet.AddComponent<BoxCollider>();
            bc.size = new Vector3(1.8f, 1.15f, 1.8f);
            bc.center = new Vector3(0f, 0.58f, 0f);

            Rigidbody rb = pallet.AddComponent<Rigidbody>();
            rb.mass = mass;
            rb.linearDamping = 1.2f;
            rb.angularDamping = 2.5f;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            rb.isKinematic = true;

            GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "Hoist_Ring";
            ring.transform.SetParent(pallet.transform, false);
            ring.transform.localPosition = new Vector3(0f, 1.28f, 0f);
            ring.transform.localScale = new Vector3(0.32f, 0.18f, 0.32f);
            ring.GetComponent<Renderer>().sharedMaterial = matDarkMetal;
            Object.Destroy(ring.GetComponent<Collider>());

            return pallet;
        }

        private void BuildBulldozer(Transform root)
        {
            var dozer = new GameObject("Bulldozer");
            dozer.transform.SetParent(root, false);
            var model = Instantiate(Resources.Load<GameObject>("SiteBulldozer"), dozer.transform, false);
            model.name = "Model";
            dozer.transform.localPosition = new Vector3(7.2f, 0.2f, 13.5f);
            dozer.transform.localRotation = Quaternion.Euler(0, -90, 0);
            var body = dozer.AddComponent<BoxCollider>();
            body.center = new Vector3(0, 0.75f, -0.12f);
            body.size = new Vector3(2.83f, 0.96f, 4.25f);

            var tracks = new GameObject("Undercarriage").transform;
            tracks.SetParent(dozer.transform, false);
            tracks.localRotation = Quaternion.Euler(0, -90, 0);
            tracks.localPosition = Vector3.forward * 0.15f;
            tracks.localScale = new Vector3(0.82f, 1, 1);
            tracks.gameObject.AddComponent<CrawlerTracks>().Initialize(matDarkMetal);

            var blade = model.transform.Find("bulldozer_blade");
            var edge = new GameObject("Cutting_Edge").transform;
            edge.SetParent(dozer.transform, false);
            edge.localPosition = new Vector3(0, 0.028f, 2.77f);
            edge.SetParent(blade, true);
            var push = edge.gameObject.AddComponent<BoxCollider>();
            push.center = new Vector3(0, 0.67f, -0.17f);
            push.size = new Vector3(3.38f, 1.22f, 0.26f);

            var cam = new GameObject("Bulldozer_Camera").AddComponent<Camera>();
            cam.transform.SetParent(dozer.transform, false);
            cam.transform.localPosition = new Vector3(4.5f, 6.4f, -6.4f);
            cam.transform.LookAt(dozer.transform.TransformPoint(0, 0.65f, 1.45f));
            cam.enabled = false;
            var exit = new GameObject("Exit_Point").transform;
            exit.SetParent(dozer.transform, false);
            exit.localPosition = new Vector3(2.35f, 0, -0.7f);
            var driver = dozer.AddComponent<BulldozerController>();
            driver.bladeTransform = blade;
            driver.edge = edge;
            driver.vehicleCamera = cam;
            driver.exitTransform = exit;
        }

        private void BuildDumpTruck(Transform root)
        {
            var truck = Instantiate(Resources.Load<GameObject>("Hauler/DumpTruck"), root);
            truck.name = "Dump_Truck";
            var chassis = truck.transform;
            chassis.localPosition = new Vector3(8.15f, 0.23f, -0.55f);
            chassis.localRotation = Quaternion.Euler(0, 90, 0);
            var bed = chassis.Find("bed");

            void AddBox(Transform parent, Vector3 center, Vector3 size)
            {
                var box = parent.gameObject.AddComponent<BoxCollider>();
                box.center = center;
                box.size = size;
            }

            AddBox(chassis, new Vector3(0, 0.72f, -0.1f), new Vector3(2.62f, 0.85f, 7.3f));
            AddBox(chassis, new Vector3(0, 1.95f, 3.13f), new Vector3(2.6f, 2.5f, 3.1f));
            AddBox(bed, new Vector3(0, 0, 2.72f), new Vector3(2.82f, 0.2f, 4.9f));
            AddBox(bed, new Vector3(0, 0.9f, 5.2f), new Vector3(2.85f, 1.65f, 0.18f));
            foreach (float side in new[] { -1.44f, 1.44f })
                AddBox(bed, new Vector3(side, 0.8f, 2.5f), new Vector3(0.14f, 1.52f, 5.55f));
            var lip = new GameObject("Rear_Lip").transform;
            lip.SetParent(bed, false);
            lip.localPosition = new Vector3(0, 0.28f, -0.1f);
            lip.localRotation = Quaternion.Euler(29, 0, 0);
            AddBox(lip, Vector3.zero, new Vector3(2.82f, 0.14f, 1.12f));

            var camera = new GameObject("Truck_Camera").AddComponent<Camera>();
            camera.transform.SetParent(chassis, false);
            camera.transform.localPosition = new Vector3(0, 6.8f, -12);
            camera.transform.localRotation = Quaternion.Euler(23, 0, 0);
            camera.enabled = false;
            var exit = new GameObject("Exit_Point").transform;
            exit.SetParent(chassis, false);
            exit.localPosition = new Vector3(-2.2f, 0, 1.9f);
            var driver = truck.AddComponent<DumpTruckController>();
            driver.dumpBed = bed;
            driver.frontWheels = new[] { chassis.Find("front_frame/wheel_FL"), chassis.Find("front_frame/wheel_FR") };
            driver.rearWheels = new[] { chassis.Find("wheel_ML"), chassis.Find("wheel_MR"),
                                       chassis.Find("wheel_RL"), chassis.Find("wheel_RR") };
            driver.vehicleCamera = camera;
            driver.exitTransform = exit;
            driver.interactRadius = 4.5f;
        }

        private void BuildEngineBay(Transform turret, ExcavatorController controller)
        {
            foreach (var part in new[] { "Engine", "Cube.026", "Cube.027", "Vert.010" })
            {
                Transform cover = turret.Find(part);
                if (cover != null) cover.gameObject.SetActive(false);
            }
            // The matching housing and hatch are split from the original TurnAxis/Cube.
            var housing = turret.Find("Cube").GetComponent<MeshFilter>();
            housing.sharedMesh = Resources.Load<Mesh>("ExcavatorHousing");
            foreach (string part in new[] { "CameraBodyCenter", "CameraMountCenter", "CameraLegCenter", "CameraEnclosureCenter", "LensCenter" })
            {
                var cameraPart = turret.Find(part);
                if (cameraPart != null) cameraPart.localPosition += Vector3.up * 0.1f;
            }
            var bay = new GameObject("Engine_Bay").transform;
            bay.SetParent(turret, false);
            bay.localPosition = new Vector3(-2.07f, 0.13f, -0.04f);
            bay.localRotation = Quaternion.Euler(0, -90, 0);
            void Panel(Transform parent, string name, Vector3 center, Vector3 size, Material material)
            {
                GameObject panel = CreateWall(name, parent, center, size, material);
                RemoveCollider(panel.GetComponent<Collider>());
            }
            Panel(bay, "Tray", new Vector3(0, -0.012f, 0), new Vector3(1.95f, 0.042f, 1.31f), matDarkMetal);
            Panel(bay, "Ceiling", new Vector3(0, 0.84f, 0), new Vector3(1.95f, 0.042f, 1.31f), matDarkMetal);
            Panel(bay, "Firewall", new Vector3(0, 0.415f, -0.63f), new Vector3(1.95f, 0.84f, 0.052f), matDarkMetal);
            foreach (int side in new[] { -1, 1 })
            {
                Panel(bay, "Side", new Vector3(side * 0.957f, 0.415f, -0.012f), new Vector3(0.04f, 0.83f, 1.25f), matDarkMetal);
                Panel(bay, "Rail", new Vector3(0, 0.043f, 0.31f * side), new Vector3(1.77f, 0.064f, 0.102f), matConcrete);
                Panel(bay, "Hinge", new Vector3(0.5f * side, 0.83f, 0.73f), new Vector3(0.2f, 0.052f, 0.07f), matDarkMetal);
                foreach (int end in new[] { -1, 1 })
                    Panel(bay, "Mount_Pad", new Vector3(0.63f * end, 0.084f, 0.31f * side), new Vector3(0.18f, 0.018f, 0.14f), matDarkMetal);
            }
            var mount = new GameObject("Engine_Mount").transform;
            mount.SetParent(bay, false);
            mount.localPosition = Vector3.up * 0.093f;
            if (enginePrefab != null) Instantiate(enginePrefab, mount, false);

            var hinge = new GameObject("Hood_Hinge").transform;
            hinge.SetParent(bay, false);
            hinge.localPosition = new Vector3(0, 0.83f, 0.745f);
            controller.hood = hinge;
            hinge.gameObject.AddComponent<MeshFilter>().sharedMesh = Resources.Load<Mesh>("ExcavatorHatch");
            hinge.gameObject.AddComponent<MeshRenderer>().sharedMaterial = matYellow;
            Panel(hinge, "Liner", new Vector3(0, -0.411f, -0.127f), new Vector3(1.806f, 0.79f, 0.04f), matDarkMetal);
            foreach (int side in new[] { -1, 1 })
            {
                Panel(hinge, "Rib", new Vector3(side * 0.78f, -0.404f, -0.158f), new Vector3(0.041f, 0.71f, 0.025f), matYellow);
                Panel(hinge, "Hatch_Edge", new Vector3(side * 0.939f, -0.414f, -0.108f),
                    new Vector3(0.032f, 0.824f, 0.065f), matDarkMetal);
            }
            Panel(hinge, "Grille", new Vector3(0, -0.367f, -0.016f), new Vector3(1.38f, 0.49f, 0.062f), matDarkMetal);
            for (int i = 0; i < 6; i++)
                Panel(hinge, "Louvre", new Vector3(0, -0.172f - 0.078f * i, 0.018f), new Vector3(1.35f, 0.025f, 0.046f), matYellow);
            Panel(hinge, "Handle", new Vector3(0, -0.717f, 0.004f), new Vector3(0.33f, 0.054f, 0.068f), matDarkMetal);
        }

        private void BuildExcavator(Transform root)
        {
            GameObject prefabReal = Resources.Load<GameObject>("real-excavator");
            if (prefabReal != null)
            {
                GameObject excReal = Instantiate(prefabReal, root);
                excReal.name = "Excavator";
                // Keep the imported cab viewpoint as a transform for the driving camera.
                foreach (Camera importedCamera in excReal.GetComponentsInChildren<Camera>(true))
                    importedCamera.enabled = false;
                // On the east slab with the boom (machine +X) facing west into the diggable pit
                excReal.transform.localPosition = new Vector3(6.8f, 0.20f, 5.5f);
                excReal.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                excReal.transform.localScale = Vector3.one * 0.95f;

                StripColliders(excReal);

                // Apply realistic Caterpillar industrial PBR materials
                Renderer[] rends = excReal.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < rends.Length; i++)
                {
                    Renderer r = rends[i];
                    if (r == null) continue;
                    Material[] mats = r.sharedMaterials;
                    for (int m = 0; m < mats.Length; m++)
                    {
                        string matName = mats[m] != null ? mats[m].name.ToLowerInvariant() : "";
                        string objName = r.gameObject.name.ToLowerInvariant();
                        if (matName.Contains("glass") || objName.Contains("glass") || objName.Contains("window") || (objName.Contains("cab.001") && matName.Contains("glass")))
                        {
                            mats[m] = matGlass;
                        }
                        else if (matName.Contains("body") || matName.Contains("engine") || matName.Contains("yellow") || objName.Contains("cab") || objName.Contains("engine") || objName.Contains("boom") || objName.Contains("arm"))
                        {
                            mats[m] = matYellow;
                        }
                        else
                        {
                            mats[m] = matDarkMetal;
                        }
                    }
                    r.sharedMaterials = mats;
                }

                BoxCollider underColReal = excReal.AddComponent<BoxCollider>();
                underColReal.size = new Vector3(3.92f, 0.53f, 2.7f);
                underColReal.center = new Vector3(0f, 0.57f, 0f);
                excReal.AddComponent<CrawlerTracks>().Initialize(matDarkMetal);

                Transform turret = FindChildDeep(excReal.transform, "TurnAxis");
                Transform boom = FindChildDeep(excReal.transform, "BoomAxis");
                Transform stick = FindChildDeep(excReal.transform, "ArmAxis");
                Transform bucket = FindChildDeep(excReal.transform, "BucketAxis");

                Rigidbody scoopBody = null;
                if (bucket != null)
                {
                    GameObject scoopColliderObj = new GameObject("BucketScoopCollider");
                    scoopColliderObj.transform.SetParent(bucket, false);
                    scoopColliderObj.transform.localPosition = Vector3.zero;
                    scoopColliderObj.transform.localRotation = Quaternion.identity;

                    // Kinematic Rigidbody isolates scoop walls from the excavator vehicle body
                    // so touching ground/terrain never causes vehicle catapulting or sinking!
                    Rigidbody scoopRb = scoopColliderObj.AddComponent<Rigidbody>();
                    scoopRb.isKinematic = true;
                    scoopRb.useGravity = false;

                    PhysicsMaterial bucketMat = new PhysicsMaterial("BucketPhysMat")
                    {
                        dynamicFriction = 0.8f,
                        staticFriction = 0.9f,
                        bounciness = 0.0f
                    };

                    // Scoop shell matching the FBX bucket: a C-shaped arc from the pin (origin) round the back (+Z) to the teeth (+Y),
                    // closed by two side cheeks. The open face points to local -Z, so curled-in soil rests on the arc.
                    var scoopCols = new List<Collider>();
                    const int arcSegments = 6;
                    float halfLip = ExcavatorController.FBX_BUCKET_LIP_Y * 0.5f;
                    float backZ = ExcavatorController.FBX_BUCKET_BACK_Z;
                    float halfW = ExcavatorController.FBX_BUCKET_HALF_WIDTH;
                    for (int s = 0; s < arcSegments; s++)
                    {
                        float t0 = Mathf.Lerp(-90f, 90f, (float)s / arcSegments) * Mathf.Deg2Rad;
                        float t1 = Mathf.Lerp(-90f, 90f, (float)(s + 1) / arcSegments) * Mathf.Deg2Rad;
                        Vector3 p0 = new Vector3(0f, halfLip + halfLip * Mathf.Sin(t0), backZ * Mathf.Cos(t0));
                        Vector3 p1 = new Vector3(0f, halfLip + halfLip * Mathf.Sin(t1), backZ * Mathf.Cos(t1));
                        Vector3 seg = p1 - p0;
                        Vector3 mid = (p0 + p1) * 0.5f;
                        Vector3 outward = (mid - new Vector3(0f, halfLip, 0f)).normalized;

                        GameObject plate = new GameObject("Scoop_Arc_" + s);
                        plate.transform.SetParent(scoopColliderObj.transform, false);
                        plate.transform.localPosition = mid + outward * 0.04f;
                        plate.transform.localRotation = Quaternion.Euler(Mathf.Atan2(seg.z, seg.y) * Mathf.Rad2Deg, 0f, 0f);
                        BoxCollider pc = plate.AddComponent<BoxCollider>();
                        pc.size = new Vector3(halfW * 2f + 0.08f, seg.magnitude + 0.06f, 0.08f);
                        pc.sharedMaterial = bucketMat;
                        scoopCols.Add(pc);
                    }
                    for (int side = -1; side <= 1; side += 2)
                    {
                        BoxCollider cheek = scoopColliderObj.AddComponent<BoxCollider>();
                        cheek.center = new Vector3(side * (halfW + 0.04f), halfLip, backZ * 0.5f);
                        cheek.size = new Vector3(0.06f, halfLip * 2f, backZ);
                        cheek.sharedMaterial = bucketMat;
                        scoopCols.Add(cheek);
                    }

                    // Ignore chassis collider and site terrain & ground slab colliders (ExcavatorController handles ground contact)
                    Collider[] sceneCols = root.GetComponentsInChildren<Collider>(true);
                    for (int sc = 0; sc < scoopCols.Count; sc++)
                    {
                        Physics.IgnoreCollision(scoopCols[sc], underColReal, true);
                        for (int c = 0; c < sceneCols.Length; c++)
                        {
                            if (sceneCols[c] == null || sceneCols[c].GetComponent<GranularItem>() != null) continue;
                            Physics.IgnoreCollision(scoopCols[sc], sceneCols[c], true);
                        }
                    }

                    // Detach from the arm hierarchy: ExcavatorController drives it with MovePosition/MoveRotation in FixedUpdate,
                    // so PhysX knows the scoop's real velocity instead of teleporting it through the soil chunks every frame
                    scoopColliderObj.transform.SetParent(root, true);
                    scoopRb.interpolation = RigidbodyInterpolation.Interpolate;
                    scoopBody = scoopRb;
                }

                GameObject camObj = new GameObject("Excavator_Camera");
                camObj.transform.SetParent(excReal.transform, false);
                camObj.transform.localPosition = new Vector3(-1.8f, 2.6f, -3.8f);
                camObj.transform.localRotation = Quaternion.Euler(18f, 15f, 0f);
                Camera cam = camObj.AddComponent<Camera>();
                cam.enabled = false;

                GameObject exitObj = new GameObject("Exit_Point");
                exitObj.transform.SetParent(excReal.transform, false);
                exitObj.transform.localPosition = new Vector3(-2.2f, 0f, 0.2f);

                ExcavatorController ec = excReal.AddComponent<ExcavatorController>();
                ec.isFbxRig = true;
                BuildEngineBay(turret, ec);
                ec.turret = turret;
                ec.boom = boom;
                ec.stick = stick;
                ec.bucket = bucket;
                ec.bucketScoop = scoopBody;
                ec.chassisCollider = underColReal;
                ec.vehicleCamera = cam;
                ec.exitTransform = exitObj.transform;

                ec.currentTurretYaw = 0f;
                // Travel pose: boom raised, bucket well clear of the ground (positive boom angle = up on this rig)
                ec.currentBoomAngle = 25f;
                ec.currentStickAngle = 10f;
                ec.currentBucketAngle = 10f;

                ec.InitializeJoints();
                return;
            }

            BuildProceduralExcavator(root);
        }

        private void BuildProceduralExcavator(Transform root)
        {
            GameObject exc = new GameObject("Excavator");
            exc.transform.SetParent(root, false);
            // Stationed on level ground east of the excavation trench, facing west toward the pit
            exc.transform.localPosition = new Vector3(5.2f, 0.22f, 5.0f);
            exc.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);

            // ==========================================
            // 1. CRAWLER UNDERCARRIAGE MESH
            // ==========================================
            GameObject undercarriage = new GameObject("Undercarriage");
            undercarriage.transform.SetParent(exc.transform, false);
            undercarriage.transform.localPosition = Vector3.zero;

            MeshFilter underMf = undercarriage.AddComponent<MeshFilter>();
            underMf.sharedMesh = ConstructionMeshFactory.CreateExcavatorUndercarriageMesh();
            MeshRenderer underMr = undercarriage.AddComponent<MeshRenderer>();
            underMr.sharedMaterial = matDarkMetal;

            // Undercarriage base collider
            BoxCollider underCol = exc.AddComponent<BoxCollider>();
            underCol.size = new Vector3(3.5f, 0.78f, 4.8f);
            underCol.center = new Vector3(0f, 0.42f, 0f);

            // ==========================================
            // 2. SLEWING TURRET DECK & CABIN
            // ==========================================
            GameObject turret = new GameObject("Turret");
            turret.transform.SetParent(exc.transform, false);
            turret.transform.localPosition = new Vector3(0f, 0.82f, 0f);

            GameObject turretBody = new GameObject("Turret_Body");
            turretBody.transform.SetParent(turret.transform, false);
            MeshFilter turretMf = turretBody.AddComponent<MeshFilter>();
            turretMf.sharedMesh = ConstructionMeshFactory.CreateExcavatorCabMesh();
            MeshRenderer turretMr = turretBody.AddComponent<MeshRenderer>();
            turretMr.sharedMaterial = matYellow;

            // Cabin panoramic windows (tinted glass)
            GameObject cabGlass = new GameObject("Cab_Windows");
            cabGlass.transform.SetParent(turret.transform, false);
            cabGlass.transform.localPosition = new Vector3(-0.96f, 1.35f, 0.70f);

            GameObject frontGlass = GameObject.CreatePrimitive(PrimitiveType.Cube);
            frontGlass.name = "Front_Glass";
            frontGlass.transform.SetParent(cabGlass.transform, false);
            frontGlass.transform.localPosition = new Vector3(0f, 0f, 0.88f);
            frontGlass.transform.localScale = new Vector3(0.96f, 1.45f, 0.04f);
            frontGlass.GetComponent<Renderer>().sharedMaterial = matGlass;
            StripColliders(frontGlass);

            GameObject leftGlass = GameObject.CreatePrimitive(PrimitiveType.Cube);
            leftGlass.name = "Left_Glass";
            leftGlass.transform.SetParent(cabGlass.transform, false);
            leftGlass.transform.localPosition = new Vector3(-0.56f, 0f, 0.05f);
            leftGlass.transform.localScale = new Vector3(0.04f, 1.35f, 1.35f);
            leftGlass.GetComponent<Renderer>().sharedMaterial = matGlass;
            StripColliders(leftGlass);

            GameObject rightGlass = GameObject.CreatePrimitive(PrimitiveType.Cube);
            rightGlass.name = "Right_Glass";
            rightGlass.transform.SetParent(cabGlass.transform, false);
            rightGlass.transform.localPosition = new Vector3(0.56f, 0f, 0.05f);
            rightGlass.transform.localScale = new Vector3(0.04f, 1.35f, 1.35f);
            rightGlass.GetComponent<Renderer>().sharedMaterial = matGlass;
            StripColliders(rightGlass);

            // ==========================================
            // 3. ARTICULATED BOOM, STICK & HOLLOW BUCKET
            // ==========================================
            GameObject boomPivot = new GameObject("Boom_Pivot");
            boomPivot.transform.SetParent(turret.transform, false);
            boomPivot.transform.localPosition = new Vector3(0.35f, 0.95f, 0.85f);

            GameObject boomObj = new GameObject("Boom_Arm");
            boomObj.transform.SetParent(boomPivot.transform, false);
            MeshFilter boomMf = boomObj.AddComponent<MeshFilter>();
            boomMf.sharedMesh = ConstructionMeshFactory.CreateExcavatorBoomMesh();
            MeshRenderer boomMr = boomObj.AddComponent<MeshRenderer>();
            boomMr.sharedMaterial = matYellow;

            // Stick hinge placed exactly at the boom tip pin boss
            GameObject stickPivot = new GameObject("Stick_Pivot");
            stickPivot.transform.SetParent(boomPivot.transform, false);
            stickPivot.transform.localPosition = new Vector3(0f, 2.6f, 3.2f);

            GameObject stickObj = new GameObject("Stick_Arm");
            stickObj.transform.SetParent(stickPivot.transform, false);
            MeshFilter stickMf = stickObj.AddComponent<MeshFilter>();
            stickMf.sharedMesh = ConstructionMeshFactory.CreateExcavatorStickMesh();
            MeshRenderer stickMr = stickObj.AddComponent<MeshRenderer>();
            stickMr.sharedMaterial = matYellow;

            // Bucket hinge placed exactly at the dipper stick bottom pin boss
            GameObject bucketPivot = new GameObject("Bucket_Pivot");
            bucketPivot.transform.SetParent(stickPivot.transform, false);
            bucketPivot.transform.localPosition = new Vector3(0f, -2.4f, 1.8f);

            GameObject bucketObj = new GameObject("Bucket_Scoop");
            bucketObj.transform.SetParent(bucketPivot.transform, false);
            MeshFilter bucketMf = bucketObj.AddComponent<MeshFilter>();
            bucketMf.sharedMesh = ConstructionMeshFactory.CreateExcavatorBucketMesh();
            MeshRenderer bucketMr = bucketObj.AddComponent<MeshRenderer>();
            bucketMr.sharedMaterial = matDarkMetal;

            // Hollow Bucket Enclosure Physics Colliders matching curved shell
            PhysicsMaterial bucketPhysMat = new PhysicsMaterial("BucketScoopPhysMat")
            {
                dynamicFriction = 0.15f,
                staticFriction = 0.25f,
                bounciness = 0.0f
            };

            // Bottom floor plate
            BoxCollider btmCol = bucketPivot.AddComponent<BoxCollider>();
            btmCol.center = new Vector3(0f, -0.58f, 0.35f);
            btmCol.size = new Vector3(1.6f, 0.12f, 0.85f);
            btmCol.sharedMaterial = bucketPhysMat;

            // Back shell plate
            BoxCollider backCol = bucketPivot.AddComponent<BoxCollider>();
            backCol.center = new Vector3(0f, -0.15f, -0.28f);
            backCol.size = new Vector3(1.6f, 0.65f, 0.14f);
            backCol.sharedMaterial = bucketPhysMat;

            // Left cheek plate
            BoxCollider leftCol = bucketPivot.AddComponent<BoxCollider>();
            leftCol.center = new Vector3(-0.80f, -0.25f, 0.30f);
            leftCol.size = new Vector3(0.10f, 0.70f, 1.15f);
            leftCol.sharedMaterial = bucketPhysMat;

            // Right cheek plate
            BoxCollider rightCol = bucketPivot.AddComponent<BoxCollider>();
            rightCol.center = new Vector3(0.80f, -0.25f, 0.30f);
            rightCol.size = new Vector3(0.10f, 0.70f, 1.15f);
            rightCol.sharedMaterial = bucketPhysMat;

            // Front lip cutter plate
            BoxCollider lipCol = bucketPivot.AddComponent<BoxCollider>();
            lipCol.center = new Vector3(0f, -0.44f, 0.85f);
            lipCol.size = new Vector3(1.6f, 0.12f, 0.28f);
            lipCol.sharedMaterial = bucketPhysMat;

            // ==========================================
            // 4. CAMERA & CONTROLLER
            // ==========================================
            GameObject camObj = new GameObject("Excavator_Camera");
            camObj.transform.SetParent(exc.transform, false);
            camObj.transform.localPosition = new Vector3(-2.4f, 3.8f, -4.6f);
            camObj.transform.localRotation = Quaternion.Euler(18f, 15f, 0f);
            Camera cam = camObj.AddComponent<Camera>();
            cam.enabled = false;

            GameObject exitObj = new GameObject("Exit_Point");
            exitObj.transform.SetParent(exc.transform, false);
            exitObj.transform.localPosition = new Vector3(-2.8f, 0f, 0.5f);

            ExcavatorController ec = exc.AddComponent<ExcavatorController>();
            ec.turret = turret.transform;
            ec.boom = boomPivot.transform;
            ec.stick = stickPivot.transform;
            ec.bucket = bucketPivot.transform;
            ec.chassisCollider = underCol;
            ec.vehicleCamera = cam;
            ec.exitTransform = exitObj.transform;

            ec.currentTurretYaw = 0f;
            ec.currentBoomAngle = -15f;
            ec.currentStickAngle = 25f;
            ec.currentBucketAngle = 10f;
        }

        private void BuildTowerCrane(Transform root)
        {
            GameObject crane = new GameObject("Tower_Crane");
            crane.transform.SetParent(root, false);
            crane.transform.localPosition = new Vector3(-13.5f, 0.20f, -6f);

            GameObject basePlate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            basePlate.name = "Crane_Base";
            basePlate.transform.SetParent(crane.transform, false);
            basePlate.transform.localPosition = new Vector3(0f, 0.45f, 0f);
            basePlate.transform.localScale = new Vector3(4.5f, 0.9f, 4.5f);
            basePlate.GetComponent<Renderer>().sharedMaterial = matConcrete;

            GameObject mastRoot = new GameObject("Lattice_Mast");
            mastRoot.transform.SetParent(crane.transform, false);
            mastRoot.transform.localPosition = Vector3.zero;

            Vector3[] chordOffsets = new Vector3[]
            {
                new Vector3(-0.85f, 12f, -0.85f),
                new Vector3(0.85f, 12f, -0.85f),
                new Vector3(-0.85f, 12f, 0.85f),
                new Vector3(0.85f, 12f, 0.85f)
            };

            for (int i = 0; i < chordOffsets.Length; i++)
            {
                GameObject chord = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                chord.name = "Mast_Chord_" + i;
                chord.transform.SetParent(mastRoot.transform, false);
                chord.transform.localPosition = chordOffsets[i];
                chord.transform.localScale = new Vector3(0.22f, 12f, 0.22f);
                chord.GetComponent<Renderer>().sharedMaterial = matYellow;
            }

            for (int level = 1; level <= 8; level++)
            {
                float ly = level * 2.8f;
                GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cube);
                ring.name = "Mast_Tie_" + level;
                ring.transform.SetParent(mastRoot.transform, false);
                ring.transform.localPosition = new Vector3(0f, ly, 0f);
                ring.transform.localScale = new Vector3(1.85f, 0.16f, 1.85f);
                ring.GetComponent<Renderer>().sharedMaterial = matYellow;
            }

            BoxCollider mastCol = mastRoot.AddComponent<BoxCollider>();
            mastCol.size = new Vector3(1.9f, 24f, 1.9f);
            mastCol.center = new Vector3(0f, 12f, 0f);

            GameObject ladder = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ladder.name = "Mast_Ladder";
            ladder.transform.SetParent(crane.transform, false);
            ladder.transform.localPosition = new Vector3(0.95f, 12f, 0f);
            ladder.transform.localScale = new Vector3(0.12f, 23f, 0.45f);
            ladder.GetComponent<Renderer>().sharedMaterial = matDarkMetal;
            RemoveCollider(ladder.GetComponent<Collider>());

            GameObject slewingUnit = new GameObject("Slewing_Jib_Unit");
            slewingUnit.transform.SetParent(crane.transform, false);
            slewingUnit.transform.localPosition = new Vector3(0f, 24f, 0f);
            CreateWall("Slewing_Platform", slewingUnit.transform, new Vector3(0f, 0.25f, 0f),
                new Vector3(2.2f, 0.7f, 2.2f), matYellow);

            GameObject cab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cab.name = "Operator_Cabin";
            cab.transform.SetParent(slewingUnit.transform, false);
            cab.transform.localPosition = new Vector3(1.3f, 0.6f, 0.9f);
            cab.transform.localScale = new Vector3(1.2f, 1.7f, 1.5f);
            cab.GetComponent<Renderer>().sharedMaterial = matYellow;

            GameObject cabGlass = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cabGlass.name = "Cab_Glass";
            cabGlass.transform.SetParent(cab.transform, false);
            cabGlass.transform.localPosition = new Vector3(0f, 0.15f, 0.52f);
            cabGlass.transform.localScale = new Vector3(0.9f, 0.75f, 0.05f);
            cabGlass.GetComponent<Renderer>().sharedMaterial = matGlass;
            RemoveCollider(cabGlass.GetComponent<Collider>());

            var jib = new GameObject("Working_Jib");
            jib.transform.SetParent(slewingUnit.transform, false);
            jib.AddComponent<MeshFilter>().sharedMesh = ConstructionMeshFactory.CreateCraneJib();
            jib.AddComponent<MeshRenderer>().sharedMaterial = matYellow;
            BoxCollider jibCollider = jib.AddComponent<BoxCollider>();
            jibCollider.center = new Vector3(0f, 1.2f, 8f);
            jibCollider.size = new Vector3(1.1f, 1.2f, 34f);

            GameObject counterWeight = GameObject.CreatePrimitive(PrimitiveType.Cube);
            counterWeight.name = "Counter_Weight";
            counterWeight.transform.SetParent(slewingUnit.transform, false);
            counterWeight.transform.localPosition = new Vector3(0f, 0.9f, -8.2f);
            counterWeight.transform.localScale = new Vector3(2.4f, 1.6f, 2.2f);
            counterWeight.GetComponent<Renderer>().sharedMaterial = matConcrete;

            GameObject topApex = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            topApex.name = "Tower_Top_Spire";
            topApex.transform.SetParent(slewingUnit.transform, false);
            topApex.transform.localPosition = new Vector3(0f, 3.8f, 0f);
            topApex.transform.localScale = new Vector3(0.18f, 2.2f, 0.18f);
            topApex.GetComponent<Renderer>().sharedMaterial = matDarkMetal;
            RemoveCollider(topApex.GetComponent<Collider>());

            GameObject beaconObj = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            beaconObj.name = "Crane_Top_Beacon";
            beaconObj.transform.SetParent(slewingUnit.transform, false);
            beaconObj.transform.localPosition = new Vector3(0f, 6.1f, 0f);
            beaconObj.transform.localScale = new Vector3(0.25f, 0.18f, 0.25f);
            beaconObj.GetComponent<Renderer>().sharedMaterial = matOrange;
            RemoveCollider(beaconObj.GetComponent<Collider>());

            GameObject beaconLight = new GameObject("Beacon_Light");
            beaconLight.transform.SetParent(beaconObj.transform, false);
            Light bl = beaconLight.AddComponent<Light>();
            bl.type = LightType.Point;
            bl.range = 22f;

            WarningBeacon wb = beaconObj.AddComponent<WarningBeacon>();
            wb.beaconLight = bl;
            wb.lensRenderer = beaconObj.GetComponent<Renderer>();
            wb.flashFrequency = 1.2f;

            GameObject trolley = GameObject.CreatePrimitive(PrimitiveType.Cube);
            trolley.name = "Trolley";
            trolley.transform.SetParent(slewingUnit.transform, false);
            trolley.transform.localPosition = new Vector3(0f, 0.5f, 8f);
            trolley.transform.localScale = new Vector3(0.95f, 0.35f, 1.1f);
            trolley.GetComponent<Renderer>().sharedMaterial = matDarkMetal;
            RemoveCollider(trolley.GetComponent<Collider>());

            GameObject hook = GameObject.CreatePrimitive(PrimitiveType.Cube);
            hook.name = "Hook_Block";
            hook.transform.SetParent(slewingUnit.transform, false);
            hook.transform.localPosition = new Vector3(0f, -11.5f, 8f);
            hook.transform.localScale = new Vector3(0.55f, 0.65f, 0.55f);
            hook.GetComponent<Renderer>().sharedMaterial = matYellow;

            GameObject hookGrab = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            hookGrab.name = "Hook_Latch";
            hookGrab.transform.SetParent(hook.transform, false);
            hookGrab.transform.localPosition = new Vector3(0f, -0.6f, 0f);
            hookGrab.transform.localScale = new Vector3(0.35f, 0.25f, 0.35f);
            hookGrab.GetComponent<Renderer>().sharedMaterial = matDarkMetal;

            GameObject cabinCamObj = new GameObject("Crane_Camera");
            cabinCamObj.transform.SetParent(slewingUnit.transform, false);
            cabinCamObj.transform.localPosition = new Vector3(0f, 10f, -18f);
            cabinCamObj.transform.localRotation = Quaternion.Euler(35f, 0f, 0f);
            Camera cabinCam = cabinCamObj.AddComponent<Camera>();
            cabinCam.fieldOfView = 60f;
            cabinCam.nearClipPlane = 0.3f;
            cabinCam.farClipPlane = 400f;
            cabinCam.enabled = false;

            GameObject hookCamObj = new GameObject("Crane_Hook_Camera");
            hookCamObj.transform.SetParent(trolley.transform, false);
            hookCamObj.transform.localPosition = new Vector3(0f, 2.5f, 0f);
            hookCamObj.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Camera hookCam = hookCamObj.AddComponent<Camera>();
            hookCam.enabled = false;

            GameObject exitObj = new GameObject("Exit_Point");
            exitObj.transform.SetParent(crane.transform, false);
            exitObj.transform.localPosition = new Vector3(2.4f, 0.1f, 0f);

            TowerCraneController tcc = crane.AddComponent<TowerCraneController>();
            tcc.jib = slewingUnit.transform;
            tcc.trolley = trolley.transform;
            tcc.hook = hook.transform;
            tcc.cableRenderer = trolley.AddComponent<LineRenderer>();
            tcc.cableRenderer.sharedMaterial = matDarkMetal;
            tcc.cableRenderer.widthMultiplier = 0.05f;
            tcc.cableRenderer.SetPositions(new[] { trolley.transform.position, hook.transform.position });
            tcc.vehicleCamera = cabinCam;
            tcc.hookCamera = hookCam;
            tcc.exitTransform = exitObj.transform;
            tcc.minTrolleyDist = 3.5f;
            tcc.maxTrolleyDist = 23f;
            tcc.minCableLength = 2.5f;
            tcc.maxCableLength = 22f;
        }

        private void IgnoreChassisCollisionsWithCargo(Transform root)
        {
            List<Collider> chassisCols = new List<Collider>();

            // Find all chassis / track colliders on Excavator (except bucket scoop)
            Transform exc = root.Find("Excavator");
            if (exc != null)
            {
                Collider[] cols = exc.GetComponentsInChildren<Collider>();
                Transform bucket = exc.Find("Turret/Boom_Pivot/Stick_Pivot/Bucket_Pivot");
                if (bucket == null) bucket = FindChildDeep(exc, "BucketAxis"); // FBX rig
                for (int i = 0; i < cols.Length; i++)
                {
                    if (cols[i] == null) continue;
                    if (bucket != null && cols[i].transform.IsChildOf(bucket)) continue;
                    chassisCols.Add(cols[i]);
                }
            }

            // Find chassis colliders on Bulldozer (except blade so blade pushes cargo)
            Transform dozer = root.Find("Bulldozer");
            if (dozer != null)
            {
                Collider[] cols = dozer.GetComponentsInChildren<Collider>();
                Transform blade = dozer.Find("Model/bulldozer_blade");
                for (int i = 0; i < cols.Length; i++)
                {
                    if (cols[i] == null) continue;
                    if (blade != null && cols[i].transform.IsChildOf(blade)) continue;
                    chassisCols.Add(cols[i]);
                }
            }

            // Find chassis colliders on Dump Truck (except bed colliders so bed carries cargo)
            Transform truck = root.Find("Dump_Truck");
            if (truck != null)
            {
                Collider[] cols = truck.GetComponentsInChildren<Collider>();
                Transform bed = truck.Find("bed");
                for (int i = 0; i < cols.Length; i++)
                {
                    if (cols[i] == null) continue;
                    if (bed != null && cols[i].transform.IsChildOf(bed)) continue;
                    chassisCols.Add(cols[i]);
                }
            }

            GranularItem[] items = root.GetComponentsInChildren<GranularItem>();
            for (int i = 0; i < items.Length; i++)
            {
                Collider itemCol = items[i].GetComponent<Collider>();
                if (itemCol == null) continue;

                for (int c = 0; c < chassisCols.Count; c++)
                {
                    Physics.IgnoreCollision(itemCol, chassisCols[c], true);
                }
            }
        }
    }
}
