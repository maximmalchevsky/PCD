using UnityEngine;

namespace Task12_16
{
    [RequireComponent(typeof(Rigidbody))]
    public class ExcavatorController : VehicleBase
    {
        public Transform turret;
        public Transform boom;
        public Transform stick;
        public Transform bucket;
        public Collider chassisCollider;
        public Rigidbody bucketScoop; // kinematic scoop colliders, kept outside the arm hierarchy and moved physically

        public float turretSpeed = 38f;
        public float boomSpeed = 28f;
        public float stickSpeed = 32f;
        public float bucketSpeed = 42f;
        public float driveSpeed = 5.5f;
        public float steerSpeed = 44f;

        public float currentTurretYaw = 0f;
        public float currentBoomAngle = 25f;
        public float currentStickAngle = 10f;
        public float currentBucketAngle = 10f;

        // Smooth Mouse Orbit Camera & Cab View
        public float cameraDistance = 7.5f;
        public float minCameraDistance = 3.5f;
        public float maxCameraDistance = 16f;
        public float cameraYaw = 35f;
        public float cameraPitch = 22f;
        public float mouseSensitivity = 2.8f;
        public bool isCabView = false;

        private Rigidbody rb;
        public const float BucketCapacity = 0.6f;
        public float BucketVolume { get; private set; }
        private enum Stroke { Idle, Raise, Swing, Lower, Cut, Lift, Tip, Pour, Return }
        private Stroke stroke;
        private bool loadingTruck;
        private bool dumpingGround;
        private float dumpReach = 70f;
        private float tipReach;
        private float tipCurl;
        private float targetYaw;
        private float diggingYaw;
        private float elapsed;
        private float pourTimer;
        private float cuttingTime;
        private Transform bucketSoil;
        private Mesh bucketFill;
        public Transform hood;
        private bool hoodOpen;
        public bool NearHood => hood != null && GetActiveVehicle() == null && playerObj != null &&
            playerCamera != null && playerCamera.isActiveAndEnabled &&
            Vector3.Distance(playerObj.transform.position, hood.position) < 3.2f &&
            Vector3.Dot(playerObj.transform.position - hood.position, hood.parent.forward) > -0.25f;
        private DumpTruckController truck;
        private string feedback;
        private float feedbackUntil;
        private float ignoreCollisionTimer = 0f;

        // Bucket tooth probe points in local bucket space
        private readonly float[] toothXOffsets = new float[] { -0.60f, -0.30f, 0f, 0.30f, 0.60f };
        private const float TOOTH_LOCAL_Y = -0.44f;
        private const float TOOTH_LOCAL_Z = 0.95f;

        public bool isFbxRig = false;
        private Quaternion turretStartRelRot = Quaternion.identity;
        private Quaternion boomInitialRot = Quaternion.identity;
        private Quaternion stickInitialRot = Quaternion.identity;
        private Quaternion bucketInitialRot = Quaternion.identity;
        private Transform fbxCabEye;

        public Transform boomCylinderLeft;
        public Transform boomCylinderRight;
        public Transform boomCylinderLeftTarget;
        public Transform boomCylinderRightTarget;
        public Transform armCylinder;
        public Transform armCylinderTarget;
        public Transform bucketCylinder;
        public Transform bucketCylinderTarget;

        public DieselInspection Inspection { get; private set; }
        public bool EngineRunning { get; private set; }
        public float EngineRpm { get; internal set; }
        public float ThrottleRpm { get; internal set; } = 985f;
        public string IgnitionLabel => EngineRunning ? "[I] Заглушить дизель" : "[I] Завести дизель";
        private bool ignitionSet;

        protected override void OnEnable()
        {
            base.OnEnable();
            // The builder only runs once. Reattach controls to an already spawned
            // excavator as well when the editor reloads scripts during play.
            if (!TryGetComponent<DieselInspection>(out var inspection))
                inspection = gameObject.AddComponent<DieselInspection>();
            Inspection = inspection;
        }

        public void ToggleIgnition()
        {
            ignitionSet = true;
            EngineRunning = !EngineRunning;
        }

        internal void StartOnFirstUse()
        {
            // Keep the original automatic first start until the driver chooses otherwise.
            if (!ignitionSet) ToggleIgnition();
        }

        protected override void Start()
        {
            vehicleName = "Гусеничный экскаватор";
            base.Start();

            rb = GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.mass = 22000f;
                rb.linearDamping = 1.8f;
                rb.angularDamping = 3.5f;
                rb.centerOfMass = new Vector3(0f, -0.4f, 0f);
                // Keep upright (prevent tipping/flipping), but allow Y motion with gravity!
                rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
                rb.isKinematic = true;
            }

            InitializeJoints();
            truck = Object.FindAnyObjectByType<DumpTruckController>();
            if (bucket != null && DiggableEarth.Instance != null)
            {
                bucketSoil = new GameObject("Bucket_Soil").transform;
                bucketSoil.SetParent(bucket, false);
                bucketSoil.localPosition = isFbxRig ? FBX_BUCKET_CAVITY : Vector3.zero;
                bucketFill = ConstructionMeshFactory.CreateBucketFill();
                bucketSoil.gameObject.AddComponent<MeshFilter>().sharedMesh = bucketFill;
                bucketSoil.gameObject.AddComponent<MeshRenderer>().sharedMaterial = DiggableEarth.Instance.LooseSoil;
                bucketSoil.gameObject.SetActive(false);
            }

            if (chassisCollider == null) chassisCollider = GetComponent<Collider>();
            IgnoreCargoCollisions();

            if (DiggableEarth.Instance != null)
            {
                Collider earthCol = DiggableEarth.Instance.GetComponent<Collider>();
                if (earthCol != null)
                {
                    Collider[] allCols = GetComponentsInChildren<Collider>(true);
                    for (int i = 0; i < allCols.Length; i++)
                    {
                        if (allCols[i] != chassisCollider)
                        {
                            Physics.IgnoreCollision(allCols[i], earthCol, true);
                        }
                    }
                }
            }
        }

        public void InitializeJoints()
        {
            if (turret != null && turretStartRelRot == Quaternion.identity)
            {
                turretStartRelRot = Quaternion.Inverse(transform.rotation) * turret.rotation;
            }
            if (boom != null && boomInitialRot == Quaternion.identity)
            {
                boomInitialRot = boom.localRotation;
            }
            if (stick != null && stickInitialRot == Quaternion.identity)
            {
                stickInitialRot = stick.localRotation;
            }
            if (bucket != null && bucketInitialRot == Quaternion.identity)
            {
                bucketInitialRot = bucket.localRotation;
            }

            if (isFbxRig && turret != null && fbxCabEye == null)
            {
                fbxCabEye = FindDeep(turret, "Camera");
            }

            UpdateJointRotations();
        }

        private Vector3 MachineForward()
        {
            // In FBX rig the boom (machine front) points along +X; in procedural rig, along +Z
            return isFbxRig ? transform.right : transform.forward;
        }

        private static Transform FindDeep(Transform parent, string name)
        {
            if (parent == null) return null;
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform child = parent.GetChild(i);
                if (child.name.Equals(name, System.StringComparison.OrdinalIgnoreCase)) return child;
                Transform deep = FindDeep(child, name);
                if (deep != null) return deep;
            }
            return null;
        }

        private void UpdateJointRotations()
        {
            if (isFbxRig)
            {
                if (turret != null) turret.rotation = transform.rotation * Quaternion.Euler(0f, currentTurretYaw, 0f) * turretStartRelRot;
                if (boom != null) boom.localRotation = boomInitialRot * Quaternion.Euler(currentBoomAngle, 0f, 0f);
                if (stick != null) stick.localRotation = stickInitialRot * Quaternion.Euler(-currentStickAngle, 0f, 0f);
                if (bucket != null) bucket.localRotation = bucketInitialRot * Quaternion.Euler(currentBucketAngle, 0f, 0f);
            }
            else
            {
                if (turret != null) turret.localRotation = Quaternion.Euler(0f, currentTurretYaw, 0f);
                if (boom != null) boom.localRotation = Quaternion.Euler(currentBoomAngle, 0f, 0f);
                if (stick != null) stick.localRotation = Quaternion.Euler(currentStickAngle, 0f, 0f);
                if (bucket != null) bucket.localRotation = Quaternion.Euler(currentBucketAngle, 0f, 0f);
            }
        }

        public override void EnterVehicle()
        {
            base.EnterVehicle();
            if (!isPlayerInside) return;
            StartOnFirstUse();

            // Keep the initial aim aligned with the boom.
            Vector3 f = MachineForward();
            cameraYaw = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg + currentTurretYaw;
            cameraPitch = 28f;
            cameraDistance = 11.5f;
            isCabView = false;

            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;

            IgnoreCargoCollisions();
        }

        public override void ExitVehicle()
        {
            stroke = Stroke.Idle;
            base.ExitVehicle();
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        public void IgnoreCargoCollisions()
        {
            Collider[] vehicleCols = GetComponentsInChildren<Collider>();
            var items = Object.FindObjectsByType<GranularItem>(FindObjectsInactive.Exclude);

            for (int i = 0; i < items.Length; i++)
            {
                if (items[i] == null) continue;
                Collider itemCol = items[i].GetComponent<Collider>();
                if (itemCol == null) continue;

                for (int v = 0; v < vehicleCols.Length; v++)
                {
                    Collider vc = vehicleCols[v];
                    if (vc == null) continue;
                    // Keep bucket colliders active so bucket can scoop cargo!
                    if (bucket != null && vc.transform.IsChildOf(bucket)) continue;

                    Physics.IgnoreCollision(vc, itemCol, true);
                }
            }
        }

        protected override void Update()
        {
            if (DieselInspection.InputBlocked) return;
            base.Update();
            EngineRpm = Mathf.MoveTowards(EngineRpm, EngineRunning ? ThrottleRpm : 0f, 1550f * Time.deltaTime);
            if (NearHood && Input.GetKeyDown(KeyCode.H)) hoodOpen = !hoodOpen;
            if (hood != null)
                hood.localRotation = Quaternion.RotateTowards(hood.localRotation,
                    Quaternion.Euler(hoodOpen ? -106f : 0f, 0, 0), 85f * Time.deltaTime);

            if (!isPlayerInside) return;

            // Periodically ignore collision with newly excavated or dropped cargo
            ignoreCollisionTimer += Time.deltaTime;
            if (ignoreCollisionTimer > 1.2f)
            {
                ignoreCollisionTimer = 0f;
                IgnoreCargoCollisions();
            }

            // View toggle (V key): Third-person orbit <-> First-person cabin view
            if (Input.GetKeyDown(KeyCode.V))
            {
                isCabView = !isCabView;
            }
            if (!EngineRunning) return;

            if (isFbxRig && bucket != null && DiggableEarth.Instance != null)
            {
                if (stroke == Stroke.Idle)
                {
                    if (Input.GetMouseButtonDown(0))
                    {
                        if (BucketVolume > 0f) StartGroundDump();
                        else StartDig();
                    }
                    else if (Input.GetMouseButtonDown(1)) StartLoading();
                }
                if (stroke != Stroke.Idle)
                {
                    AdvanceStroke();
                    return;
                }
            }

            // Existing keyboard controls remain available for fine positioning.
            float prevYaw = currentTurretYaw, prevBoom = currentBoomAngle, prevStick = currentStickAngle, prevBucket = currentBucketAngle;

            // 1. Turret rotation (Q / E or Left / Right Arrows)
            float yawInput = 0f;
            if (Input.GetKey(KeyCode.Q) || Input.GetKey(KeyCode.LeftArrow)) yawInput -= 1f;
            if (Input.GetKey(KeyCode.E) || Input.GetKey(KeyCode.RightArrow)) yawInput += 1f;
            currentTurretYaw += yawInput * turretSpeed * Time.deltaTime;

            // 2. Boom elevation: R / UpArrow = Lift Boom UP (+angle), F / DownArrow = Lower Boom DOWN
            float boomInput = 0f;
            if (Input.GetKey(KeyCode.R) || Input.GetKey(KeyCode.UpArrow)) boomInput += 1f;
            if (Input.GetKey(KeyCode.F) || Input.GetKey(KeyCode.DownArrow)) boomInput -= 1f;
            currentBoomAngle = Mathf.Clamp(currentBoomAngle + boomInput * boomSpeed * Time.deltaTime, -45f, 80f);

            // 3. Stick arm: T = reach out, G / K = pull in.
            float stickInput = 0f;
            if (Input.GetKey(KeyCode.T)) stickInput += 1f;
            if (Input.GetKey(KeyCode.G) || Input.GetKey(KeyCode.K)) stickInput -= 1f;
            currentStickAngle = Mathf.Clamp(currentStickAngle + stickInput * stickSpeed * Time.deltaTime, -40f, 70f);

            // 4. Bucket tilt: Space / J = Curl IN (Scoop), C / L = Tilt OUT (Dump)
            float bucketInput = 0f;
            if (Input.GetKey(KeyCode.Space) || Input.GetKey(KeyCode.J)) bucketInput += 1f; // Scoop / curl
            if (Input.GetKey(KeyCode.C) || Input.GetKey(KeyCode.L)) bucketInput -= 1f;     // Dump / empty
            // On the imported rig increasing the joint angle opens the teeth.
            currentBucketAngle = isFbxRig
                ? Mathf.Clamp(currentBucketAngle - bucketInput * bucketSpeed * Time.deltaTime, -10f, 120f)
                : Mathf.Clamp(currentBucketAngle + bucketInput * bucketSpeed * Time.deltaTime, -55f, 75f);

            // Digging motion: curling bucket or pulling stick in
            // (lowering the boom only presses the bucket onto the soil, it does not cut)
            bool isDiggingMotion = bucketInput > 0.05f || stickInput < -0.05f;

            if (isDiggingMotion) ApplyDigAssist();

            // Bucket never passes through the ground: soft soil is carved away, hard ground blocks the arm
            ApplyJointsWithGroundContact(prevYaw, prevBoom, prevStick, prevBucket, isDiggingMotion);

            if (bucketInput < 0f && (!isFbxRig || currentBucketAngle >= 90f))
                PourSoil();
        }

        protected virtual void LateUpdate()
        {
            if (DieselInspection.InputBlocked) return;
            if (!isPlayerInside || vehicleCamera == null) return;

            float mouseX = Input.GetAxis("Mouse X");
            float mouseY = Input.GetAxis("Mouse Y");
            float scroll = Input.GetAxis("Mouse ScrollWheel");

            if (BucketVolume > 0f && stroke == Stroke.Idle)
            {
                dumpReach = Mathf.Clamp(dumpReach + scroll * 55f, 20f, 70f);
                scroll = 0f;
            }

            if (isCabView)
            {
                // First-Person Operator Cabin View (Inside Cab at eye level)
                Vector3 cabEyePos = fbxCabEye != null ? fbxCabEye.position
                    : (turret != null)
                    ? turret.TransformPoint(new Vector3(-0.96f, 1.45f, 0.70f))
                    : transform.TransformPoint(new Vector3(-0.96f, 2.25f, 0.70f));

                cameraYaw += mouseX * mouseSensitivity * 40f * Time.deltaTime;
                cameraPitch -= mouseY * mouseSensitivity * 40f * Time.deltaTime;
                cameraPitch = Mathf.Clamp(cameraPitch, -35f, 50f);

                vehicleCamera.transform.position = cabEyePos;
                float turretBaseYaw = (turret != null) ? turret.eulerAngles.y : transform.eulerAngles.y;
                vehicleCamera.transform.rotation = Quaternion.Euler(cameraPitch, cameraYaw, 0f);
            }
            else
            {
                // Third-Person Smooth Mouse Orbit Camera
                cameraYaw += mouseX * mouseSensitivity * 45f * Time.deltaTime;
                cameraPitch -= mouseY * mouseSensitivity * 45f * Time.deltaTime;
                cameraPitch = Mathf.Clamp(cameraPitch, -2f, 75f);

                if (Mathf.Abs(scroll) > 0.001f)
                {
                    cameraDistance = Mathf.Clamp(cameraDistance - scroll * 5.0f, minCameraDistance, maxCameraDistance);
                }

                Vector3 focusPoint = turret != null ? turret.position + Vector3.up * 1.5f : transform.position + Vector3.up * 2.2f;
                focusPoint += Quaternion.Euler(0f, cameraYaw, 0f) * Vector3.forward * 2.6f;
                // An oblique view keeps the cutting edge visible past the boom.
                Quaternion camRot = Quaternion.Euler(cameraPitch, cameraYaw - 43f, 0f);
                Vector3 targetCamPos = focusPoint - camRot * Vector3.forward * cameraDistance;

                // Ground clamp so camera never clips into dirt or trenches
                if (targetCamPos.y < 0.65f) targetCamPos.y = 0.65f;

                vehicleCamera.transform.position = Vector3.Lerp(vehicleCamera.transform.position, targetCamPos, Time.deltaTime * 20f);
                vehicleCamera.transform.rotation = Quaternion.LookRotation(focusPoint - vehicleCamera.transform.position);
            }
        }

        // FBX bucket geometry in BucketAxis space: pin at origin, teeth at +Y, curved back bulging to +Z, opening faces -Z
        public const float FBX_BUCKET_HALF_WIDTH = 0.48f;
        public const float FBX_BUCKET_LIP_Y = 1.36f;
        public const float FBX_BUCKET_BACK_Z = 0.9f;
        private static readonly Vector3 FBX_BUCKET_CAVITY = new Vector3(0f, 0.68f, 0.35f);

        private const float GROUND_TOLERANCE = 0.06f;  // how far the shell may visibly bite into the surface
        private const float DIG_ASSIST_BOOM_SPEED = 10f; // deg/s the boom sinks while cutting
        // Unity may restore an uninitialized array as an empty one on a Play Mode reload.
        // Recreate both contact caches from the current rig instead of saving them.
        [System.NonSerialized] private Vector3[] bucketProbes;

        // Points along the outer shell of the bucket (heel, back, lip, teeth) used for ground contact
        private Vector3[] GetBucketProbes()
        {
            if (bucketProbes != null && bucketProbes.Length > 0) return bucketProbes;
            var list = new System.Collections.Generic.List<Vector3>();
            if (isFbxRig)
            {
                float cy = FBX_BUCKET_LIP_Y * 0.5f;
                for (int i = 0; i <= 8; i++)
                {
                    float t = Mathf.Lerp(-90f, 90f, i / 8f) * Mathf.Deg2Rad;
                    float y = cy + cy * Mathf.Sin(t);
                    float z = FBX_BUCKET_BACK_Z * Mathf.Cos(t);
                    list.Add(new Vector3(-FBX_BUCKET_HALF_WIDTH, y, z));
                    list.Add(new Vector3(0f, y, z));
                    list.Add(new Vector3(FBX_BUCKET_HALF_WIDTH, y, z));
                }
            }
            else
            {
                for (int t = 0; t < toothXOffsets.Length; t++) list.Add(new Vector3(toothXOffsets[t], TOOTH_LOCAL_Y, TOOTH_LOCAL_Z));
            }
            bucketProbes = list.ToArray();
            return bucketProbes;
        }

        private Vector3 BucketCavityWorld()
        {
            return isFbxRig ? bucket.TransformPoint(FBX_BUCKET_CAVITY) : bucket.position + Vector3.up * 0.2f;
        }

        // Surface height under a point: deformable soil inside the pit, otherwise the first static collider below
        private float GroundHeightAt(Vector3 p)
        {
            DiggableEarth earth = DiggableEarth.Instance;
            if (earth != null && earth.ContainsWorld(p)) return earth.GetHeightAtWorld(p);

            float best = float.NegativeInfinity;
            RaycastHit[] hits = Physics.RaycastAll(new Vector3(p.x, p.y + 3f, p.z), Vector3.down, 8f, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i].collider.attachedRigidbody != null) continue; // vehicles, cargo, bucket itself
                if (hits[i].point.y > best) best = hits[i].point.y;
            }
            return best;
        }

        private float MaxBucketPenetration()
        {
            Vector3[] probes = GetBucketProbes();
            float maxPen = float.NegativeInfinity;
            for (int i = 0; i < probes.Length; i++)
            {
                Vector3 p = bucket.TransformPoint(probes[i]);
                float pen = GroundHeightAt(p) - p.y;
                if (pen > maxPen) maxPen = pen;
            }
            return Mathf.Max(maxPen, MaxObstaclePenetration());
        }

        [System.NonSerialized] private Collider[] scoopColliders;
        private readonly Collider[] overlapBuffer = new Collider[32];

        // Penetration of the bucket shell (at the current joint pose) into solid objects: trucks, dozer, fences, containers...
        // The soft pit soil is excluded (it is carved), as are this excavator, soil chunks and triggers.
        private float MaxObstaclePenetration()
        {
            if (bucketScoop == null || !isFbxRig) return float.NegativeInfinity;
            if (scoopColliders == null || scoopColliders.Length == 0)
                scoopColliders = bucketScoop.GetComponentsInChildren<Collider>(true);

            Collider earthCol = DiggableEarth.Instance != null ? DiggableEarth.Instance.GetComponent<Collider>() : null;
            Vector3 boxCenter = bucket.TransformPoint(new Vector3(0f, FBX_BUCKET_LIP_Y * 0.5f, FBX_BUCKET_BACK_Z * 0.5f));
            Vector3 boxHalf = Vector3.Scale(new Vector3(FBX_BUCKET_HALF_WIDTH + 0.15f, FBX_BUCKET_LIP_Y * 0.5f + 0.15f, FBX_BUCKET_BACK_Z * 0.5f + 0.6f), bucket.lossyScale);
            int count = Physics.OverlapBoxNonAlloc(boxCenter, boxHalf, overlapBuffer, bucket.rotation, ~0, QueryTriggerInteraction.Ignore);

            float maxPen = float.NegativeInfinity;
            Transform scoopRoot = bucketScoop.transform;
            for (int i = 0; i < count; i++)
            {
                Collider other = overlapBuffer[i];
                if (other == null || other == earthCol) continue;
                if (other.attachedRigidbody == bucketScoop || other.attachedRigidbody == rb) continue;
                if (other.transform.IsChildOf(transform)) continue;
                if (other.GetComponentInParent<GranularItem>() != null) continue;

                for (int c = 0; c < scoopColliders.Length; c++)
                {
                    Collider sc = scoopColliders[c];
                    if (sc == null) continue;
                    // Pose the scoop collider where the bucket is NOW (the scoop body itself catches up in FixedUpdate)
                    Vector3 local = scoopRoot.InverseTransformPoint(sc.transform.position);
                    Quaternion localRot = Quaternion.Inverse(scoopRoot.rotation) * sc.transform.rotation;
                    if (Physics.ComputePenetration(sc, bucket.TransformPoint(local), bucket.rotation * localRot,
                                                   other, other.transform.position, other.transform.rotation,
                                                   out Vector3 _, out float dist))
                    {
                        if (dist > maxPen) maxPen = dist;
                    }
                }
            }
            return maxPen;
        }

        // A real bucket bites into the soil while it is dragged or curled: when it touches diggable ground during a
        // digging stroke, let the boom sink a little so the teeth cut in instead of skimming over the surface
        private void ApplyDigAssist()
        {
            DiggableEarth earth = DiggableEarth.Instance;
            if (bucket == null || earth == null || !earth.ContainsWorld(BucketCavityWorld())) return;
            if (MaxBucketPenetration() < -0.05f) return;
            currentBoomAngle = Mathf.Clamp(currentBoomAngle - DIG_ASSIST_BOOM_SPEED * Time.deltaTime, -45f, 80f);
        }

        private void ApplyJointsWithGroundContact(float prevYaw, float prevBoom, float prevStick, float prevBucket, bool isDiggingMotion)
        {
            if (bucket == null)
            {
                UpdateJointRotations();
                return;
            }

            // Move each joint separately so one blocked joint (e.g. stick pulled into a pit wall) does not freeze the others,
            // in sub-steps of at most 1 degree so a thin wall (truck side, fence) cannot be skipped over in a single frame
            float targetYaw = currentTurretYaw, targetBoom = currentBoomAngle, targetStick = currentStickAngle, targetBucket = currentBucketAngle;
            currentTurretYaw = prevYaw; currentBoomAngle = prevBoom; currentStickAngle = prevStick; currentBucketAngle = prevBucket;
            UpdateJointRotations();
            float pen = MaxBucketPenetration();

            int subSteps = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(
                Mathf.Max(Mathf.Abs(targetYaw - prevYaw), Mathf.Abs(targetBoom - prevBoom)),
                Mathf.Max(Mathf.Abs(targetStick - prevStick), Mathf.Abs(targetBucket - prevBucket)))), 1, 12);
            bool[] blocked = new bool[4];

            for (int step = 1; step <= subSteps; step++)
            {
                float f = (float)step / subSteps;
                for (int j = 0; j < 4; j++)
                {
                    if (blocked[j]) continue;
                    float before, goal;
                    switch (j)
                    {
                        case 0: before = currentBoomAngle; goal = Mathf.Lerp(prevBoom, targetBoom, f); if (before == goal) continue; currentBoomAngle = goal; break;
                        case 1: before = currentStickAngle; goal = Mathf.Lerp(prevStick, targetStick, f); if (before == goal) continue; currentStickAngle = goal; break;
                        case 2: before = currentBucketAngle; goal = Mathf.Lerp(prevBucket, targetBucket, f); if (before == goal) continue; currentBucketAngle = goal; break;
                        default: before = currentTurretYaw; goal = Mathf.Lerp(prevYaw, targetYaw, f); if (before == goal) continue; currentTurretYaw = goal; break;
                    }
                    UpdateJointRotations();
                    float newPen = MaxBucketPenetration();
                    if (newPen > GROUND_TOLERANCE && DiggableEarth.Instance != null && isDiggingMotion
                        && BucketVolume < BucketCapacity && MaxObstaclePenetration() <= GROUND_TOLERANCE)
                    {
                        // Soil only gives way to a cutting stroke; otherwise it is as solid as the slab
                        CarveUnderBucket();
                        newPen = MaxBucketPenetration();
                    }

                    // Allowed: staying within the contact tolerance, or clearly backing out of an existing overlap.
                    // Anything else (pushing into a slab, truck, fence, pit wall or the max dig depth) is refused.
                    bool ok = newPen <= GROUND_TOLERANCE || (pen > GROUND_TOLERANCE && newPen < pen - 0.0005f);
                    if (!ok)
                    {
                        switch (j)
                        {
                            case 0: currentBoomAngle = before; break;
                            case 1: currentStickAngle = before; break;
                            case 2: currentBucketAngle = before; break;
                            default: currentTurretYaw = before; break;
                        }
                        UpdateJointRotations();
                        blocked[j] = true;
                    }
                    else
                    {
                        pen = newPen;
                    }
                }
            }
        }

        private void CarveUnderBucket()
        {
            DiggableEarth earth = DiggableEarth.Instance;
            foreach (Vector3 probe in GetBucketProbes())
            {
                if (BucketVolume >= BucketCapacity) break;
                Vector3 point = bucket.TransformPoint(probe);
                if (!earth.ContainsWorld(point)) continue;
                if (earth.DigAt(point, 0.35f, point.y - 0.035f, out float removed, BucketCapacity - BucketVolume))
                {
                    BucketVolume += removed;
                    earth.Scatter(point, Vector3.up * 1.15f, Mathf.RoundToInt(removed * 650f), 0.19f);
                }
            }
            ShowBucketLoad();
        }

        void OnDestroy()
        {
            if (bucketFill != null) Destroy(bucketFill);
        }

        private void ShowBucketLoad()
        {
            if (bucketSoil == null) return;
            bucketSoil.gameObject.SetActive(BucketVolume > 0f);
            float scale = Mathf.Sqrt(BucketVolume / BucketCapacity);
            bucketSoil.localScale = new Vector3(1f, scale, scale);
            if (isFbxRig)
                bucketSoil.localPosition = new Vector3(0f, 1.25f - 0.59f * scale, 0.13f + 0.09f * (1f - scale));
        }

        private void PourSoil()
        {
            if (BucketVolume <= 0f || DiggableEarth.Instance == null) return;
            pourTimer -= Time.deltaTime;
            if (pourTimer > 0f) return;
            pourTimer = 0.04f;
            float amount = Mathf.Min(BucketVolume, DiggableEarth.ClodVolume);
            Vector3 lip = isFbxRig
                ? bucket.TransformPoint(Random.Range(-0.37f, 0.37f), FBX_BUCKET_LIP_Y, -0.3f)
                : BucketCavityWorld() + Vector3.down * 0.45f;
            DiggableEarth.Instance.ReleaseSoil(lip, Vector3.down * 1.7f, amount);
            BucketVolume -= amount;
            if (BucketVolume < 0.000001f) BucketVolume = 0f;
            ShowBucketLoad();
        }

        private float YawTowards(Vector3 direction)
        {
            return Vector3.SignedAngle(MachineForward(), Vector3.ProjectOnPlane(direction, Vector3.up), Vector3.up);
        }

        private Vector3 AimPoint()
        {
            // At ground level the teeth sweep an arc about six metres from the turntable.
            Vector3 direction = Quaternion.Euler(0f, cameraYaw, 0f) * Vector3.forward;
            if (BucketVolume > 0f)
            {
                // Calibrated to the lip for a 65 degree boom with increasing curl at short reach.
                float range = 2.40f + 0.069f * dumpReach - 0.000246f * dumpReach * dumpReach;
                float height = 1.22f + 0.006f * (dumpReach - 20f) + 0.00046f * Mathf.Pow(dumpReach - 20f, 2);
                direction = Quaternion.AngleAxis(YawTowards(direction), transform.up) * MachineForward();
                Vector3 lip = turret.position + direction * range + transform.up * height;
                return Physics.Raycast(lip, Vector3.down, out var hit, 30f, ~0, QueryTriggerInteraction.Ignore)
                    ? hit.point : lip;
            }
            Vector3 point = turret.position + direction * 6f;
            point.y = DiggableEarth.Instance.GetHeightAtWorld(point);
            return point;
        }

        private void Notify(string message)
        {
            feedback = message;
            feedbackUntil = Time.time + 2.5f;
        }

        private void BeginStroke(Stroke next)
        {
            stroke = next;
            elapsed = 0f;
        }

        public void StartDig()
        {
            if (!isPlayerInside || !EngineRunning || stroke != Stroke.Idle || !isFbxRig || DiggableEarth.Instance == null) return;
            if (BucketVolume > 0f)
            {
                Notify("Ковш занят. ПКМ — выгрузить в самосвал");
                return;
            }
            Vector3 point = AimPoint();
            if (!DiggableEarth.Instance.ContainsWorld(point))
            {
                Notify("Наведите метку на грунт котлована");
                return;
            }
            dumpingGround = false;
            loadingTruck = false;
            targetYaw = diggingYaw = YawTowards(point - turret.position);
            BeginStroke(Stroke.Raise);
        }

        public void StartGroundDump()
        {
            if (!isPlayerInside || !EngineRunning || stroke != Stroke.Idle || !isFbxRig || BucketVolume <= 0f) return;
            loadingTruck = false;
            dumpingGround = true;
            diggingYaw = currentTurretYaw;
            targetYaw = YawTowards(Quaternion.Euler(0, cameraYaw, 0) * Vector3.forward);
            tipReach = dumpReach;
            tipCurl = 120f + (70f - tipReach) * 0.65f;
            BeginStroke(Stroke.Raise);
        }

        private bool TruckInReach()
        {
            if (truck == null || truck.dumpBed == null || truck.currentTiltAngle > 4f) return false;
            Vector3 delta = truck.LoadingPoint - turret.position;
            Vector3 drop = turret.position + Vector3.ProjectOnPlane(delta, Vector3.up).normalized * 6f;
            Vector3 local = truck.dumpBed.InverseTransformPoint(drop);
            return Mathf.Abs(local.x) < 0.72f && local.z > 1f && local.z < 4.25f;
        }

        public void StartLoading()
        {
            if (!isPlayerInside || !EngineRunning || stroke != Stroke.Idle || !isFbxRig) return;
            if (BucketVolume <= 0f)
            {
                Notify("Ковш пуст. ЛКМ — зачерпнуть землю");
                return;
            }
            if (!TruckInReach())
            {
                Notify("Поставьте самосвал в 6 м от экскаватора и опустите кузов");
                return;
            }
            if (truck.SoilVolume + BucketVolume > DumpTruckController.Capacity + 0.0001f)
            {
                Notify("В кузове мало места. Сначала разгрузите самосвал");
                return;
            }
            dumpingGround = false;
            loadingTruck = true;
            tipReach = 70f;
            tipCurl = 120f;
            targetYaw = YawTowards(truck.LoadingPoint - turret.position);
            BeginStroke(Stroke.Raise);
        }

        // Calibrated against the imported BoomAxis, ArmAxis and BucketAxis transforms.
        // The same contact solver limits both manual and assisted strokes.
        private bool MoveArm(float yaw, float elevation, float reach, float curl, bool cutting = false)
        {
            float oldYaw = currentTurretYaw;
            float oldBoom = currentBoomAngle;
            float oldStick = currentStickAngle;
            float oldCurl = currentBucketAngle;
            float dt = Mathf.Min(Time.deltaTime, 0.08f);
            currentTurretYaw += Mathf.Clamp(Mathf.DeltaAngle(oldYaw, yaw), -72f * dt, 72f * dt);
            float boomRate = cutting ? (cuttingTime > 0f ? 3.8f : 13f) : 34f;
            currentBoomAngle = Mathf.MoveTowards(oldBoom, elevation, boomRate * dt);
            currentStickAngle = Mathf.MoveTowards(oldStick, reach, 55f * dt);
            currentBucketAngle = Mathf.MoveTowards(oldCurl, curl, (stroke == Stroke.Lift ? 60f : 90f) * dt);
            ApplyJointsWithGroundContact(oldYaw, oldBoom, oldStick, oldCurl, cutting);
            return Mathf.Abs(Mathf.DeltaAngle(currentTurretYaw, yaw)) < 0.1f &&
                Mathf.Abs(currentBoomAngle - elevation) < 0.1f && Mathf.Abs(currentStickAngle - reach) < 0.1f &&
                Mathf.Abs(currentBucketAngle - curl) < 0.1f;
        }

        private void AdvanceStroke()
        {
            elapsed += Time.deltaTime;
            if (elapsed > 4f)
            {
                BeginStroke(Stroke.Idle);
                Notify("Движение ограничено. Смените положение экскаватора");
                return;
            }
            switch (stroke)
            {
                case Stroke.Raise:
                    if (MoveArm(currentTurretYaw, 65f, 70f, 0f)) BeginStroke(Stroke.Swing);
                    break;
                case Stroke.Swing:
                    if (MoveArm(targetYaw, 65f, 70f, 0f))
                        BeginStroke(loadingTruck || dumpingGround ? Stroke.Tip : Stroke.Lower);
                    break;
                case Stroke.Lower:
                    if (MoveArm(targetYaw, 43f, 70f, 108f) || elapsed > 1.5f)
                    {
                        cuttingTime = 0f;
                        BeginStroke(Stroke.Cut);
                    }
                    break;
                case Stroke.Cut:
                    // Penetrate teeth first, then draw them back under the bank while closing.
                    if (cuttingTime > 0f || MaxBucketPenetration() >= -0.035f)
                        cuttingTime += Mathf.Min(Time.deltaTime, 0.08f);
                    float curl = Mathf.Clamp(108f - cuttingTime * 28f, 42f, 108f);
                    MoveArm(targetYaw, 3f, 70f, curl, true);
                    if (BucketVolume >= BucketCapacity - 0.001f || cuttingTime > 2.5f || elapsed > 3.8f)
                        BeginStroke(Stroke.Lift);
                    break;
                case Stroke.Lift:
                    if (MoveArm(targetYaw, 65f, 70f, 0f))
                    {
                        if (BucketVolume < 0.001f) Notify("Здесь ковш уже не достаёт. Наведите чуть в сторону");
                        BeginStroke(Stroke.Idle);
                    }
                    break;
                case Stroke.Tip:
                    if (MoveArm(targetYaw, 65f, tipReach, tipCurl))
                    {
                        if (dumpingGround || TruckInReach()) BeginStroke(Stroke.Pour);
                        else BeginStroke(Stroke.Return);
                    }
                    break;
                case Stroke.Pour:
                    PourSoil();
                    if (BucketVolume <= 0f) BeginStroke(Stroke.Return);
                    break;
                case Stroke.Return:
                    if (MoveArm(currentBucketAngle > 2f ? currentTurretYaw : diggingYaw, 65f, 70f, 0f)
                        && Mathf.Abs(Mathf.DeltaAngle(currentTurretYaw, diggingYaw)) < 0.1f)
                        BeginStroke(Stroke.Idle);
                    break;
            }
        }

        void FixedUpdate()
        {
            if (bucketScoop != null && bucket != null)
            {
                bucketScoop.MovePosition(bucket.position);
                bucketScoop.MoveRotation(bucket.rotation);
            }

            if (!isPlayerInside || rb == null) return;

            float vert = 0f;
            if (Input.GetKey(KeyCode.W)) vert += 1f;
            if (Input.GetKey(KeyCode.S)) vert -= 1f;

            float horiz = 0f;
            if (Input.GetKey(KeyCode.A)) horiz -= 1f;
            if (Input.GetKey(KeyCode.D)) horiz += 1f;

            Drive(vert, horiz);
        }

        public void Drive(float vert, float horiz)
        {
            if (!isPlayerInside || rb == null) return;
            if (!EngineRunning) vert = horiz = 0f;
            if (stroke != Stroke.Idle && (vert != 0f || horiz != 0f))
            {
                BeginStroke(Stroke.Idle);
                Notify("Движение стрелы прервано");
            }
            if (isFbxRig)
                FollowTerrain(vert * driveSpeed, (vert < -0.05f ? -horiz : horiz) * steerSpeed, true);
            else
            {
                rb.useGravity = true;
                Vector3 move = MachineForward() * (vert * driveSpeed);
                rb.linearVelocity = new Vector3(move.x, rb.linearVelocity.y, move.z);
                rb.MoveRotation(rb.rotation * Quaternion.Euler(0, horiz * steerSpeed * Time.fixedDeltaTime, 0));
            }
        }

        protected override void OnGUI()
        {
            if (DieselInspection.InputBlocked) return;
            base.OnGUI();
            if (NearHood)
                GUI.Box(new Rect(Screen.width / 2f - 214, Screen.height - 132, 428, 30),
                    (hoodOpen ? "[H] Закрыть капот" : "[H] Открыть капот") + "    [B] Разрез    " + IgnitionLabel);

            if (isPlayerInside)
            {
                string status = stroke switch
                {
                    Stroke.Lower or Stroke.Cut => "Копаем",
                    Stroke.Raise or Stroke.Lift => "Подъём",
                    Stroke.Swing => "Поворот",
                    Stroke.Tip or Stroke.Pour => dumpingGround ? "Выгрузка на землю" : "Загрузка кузова",
                    Stroke.Return => "Возврат",
                    _ => Time.time < feedbackUntil ? feedback : BucketVolume > 0f ? "Колесо — дальность сброса" : "ЛКМ — копать"
                };
                if (!EngineRunning)
                {
                    DrawVehicleHUD("Дизель выключен     [I] Завести дизель     [B] Разрез     [V] Вид");
                    return;
                }
                if (stroke == Stroke.Idle && DiggableEarth.Instance != null && isFbxRig)
                {
                    Vector3 aim = AimPoint();
                    Vector3 screen = vehicleCamera.WorldToScreenPoint(aim);
                    Color previous = GUI.color;
                    GUI.color = BucketVolume > 0f ? Color.yellow :
                        DiggableEarth.Instance.ContainsWorld(aim) ? Color.green : Color.red;
                    if (screen.z > 0f)
                        GUI.Label(new Rect(screen.x - 15f, Screen.height - screen.y - 15f, 30f, 30f), "+",
                            new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 28 });
                    GUI.color = previous;
                }
                string info = $"{status}     •     Ковш {BucketVolume:F2} м³     •     Кузов {(truck != null ? truck.SoilVolume : 0f):F2} м³\n" +
                    (BucketVolume > 0f ? "ЛКМ — сброс по метке     ПКМ — в кузов" : "Мышь — навести     ЛКМ — зачерпнуть") +
                    "     WASD — ехать     V — вид     B — разрез     I — заглушить";
                DrawVehicleHUD(info);
            }
        }
    }
}
