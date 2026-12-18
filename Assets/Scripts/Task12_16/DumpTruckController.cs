using UnityEngine;

namespace Task12_16
{
    [RequireComponent(typeof(Rigidbody))]
    public class DumpTruckController : VehicleBase
    {
        public Transform dumpBed;
        private Transform[] barrels = new Transform[2];
        private Transform[] rods = new Transform[2];
        private Vector3 restRam;
        public Transform[] frontWheels;
        public Transform[] rearWheels;
        public float driveSpeed = 11.5f;
        public float steerSpeed = 50f;
        // The Hauler's rear tandem is centred 1.90 m behind the chassis origin.
        private const float RearOffset = 1.90f;
        private const float Wheelbase = 3.30f + RearOffset;
        private const float WheelRadius = 0.83f;
        private const float MaxSteerAngle = 30f;
        private float steerAngle;
        private float curvature;
        private bool sideView;
        private Pose chaseView;

        private struct WheelState
        {
            public Vector3 position;
            public float roll;
            public float offset;
        }
        private WheelState[] wheels;
        private Mesh sidewallMark;
        private Material tyrePaint;
        public float tiltSpeed = 24f;
        public float maxTiltAngle = 52f;
        public float currentTiltAngle = 0f;

        private Rigidbody rb;
        public const float Capacity = 4.8f;
        public float SoilVolume { get; private set; }
        public Vector3 LoadingPoint => dumpBed.TransformPoint(0f, 1.55f, 2.55f);
        private Transform heap;
        private Mesh heapMesh;
        private float dischargeTimer;

        protected override void Start()
        {
            vehicleName = "Самосвал";
            base.Start();

            rb = GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.mass = 8500f;
                rb.linearDamping = 1.5f;
                rb.angularDamping = 3.5f;
                rb.centerOfMass = new Vector3(0f, -0.6f, 0f);
                rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
                rb.isKinematic = true;
            }

            currentTiltAngle = 0f;
            if (dumpBed != null) dumpBed.localRotation = Quaternion.identity;
            BindHoist();
            restRam = transform.InverseTransformDirection(rods[0].position - barrels[0].position);

            if (dumpBed != null && DiggableEarth.Instance != null)
            {
                var inside = new GameObject("Bed_Interior").AddComponent<BoxCollider>();
                inside.transform.SetParent(dumpBed, false);
                inside.center = new Vector3(0f, 0.82f, 2.65f);
                inside.size = new Vector3(2.65f, 1.42f, 4.75f);
                inside.isTrigger = true;
                heap = new GameObject("Soil_Load").transform;
                heap.SetParent(dumpBed, false);
                heap.localPosition = new Vector3(0f, 0.104f, 2.65f);
                heapMesh = ConstructionMeshFactory.CreateSoilHeap();
                heap.gameObject.AddComponent<MeshFilter>().sharedMesh = heapMesh;
                heap.gameObject.AddComponent<MeshRenderer>().sharedMaterial = DiggableEarth.Instance.LooseSoil;
                heap.gameObject.SetActive(false);
            }
        }

        void OnDestroy()
        {
            if (heapMesh != null) Destroy(heapMesh);
            if (sidewallMark != null) Destroy(sidewallMark);
            if (tyrePaint != null) Destroy(tyrePaint);
        }

        // A clod counts as cargo only once its centre has fallen between the actual walls.
        void OnTriggerStay(Collider other)
        {
            if (heap == null || currentTiltAngle > 4f || !other.TryGetComponent(out GranularItem item)
                || item.soilVolume <= 0f || item.soilVolume > Capacity - SoilVolume + 0.00001f) return;
            Vector3 local = dumpBed.InverseTransformPoint(other.bounds.center);
            if (Mathf.Abs(local.x) > 1.36f || local.z < 0.26f || local.z > 5.05f ||
                local.y < 0.09f || local.y > 1.55f || other.attachedRigidbody.isKinematic) return;

            SoilVolume += item.soilVolume;
            item.soilVolume = 0f;
            item.gameObject.SetActive(false);
            Destroy(item.gameObject);
            UpdateHeap();
        }

        private void UpdateHeap()
        {
            heap.gameObject.SetActive(SoilVolume > 0f);
            float scale = Mathf.Pow(SoilVolume / Capacity, 1f / 3f);
            float slide = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(12f, 35f, currentTiltAngle));
            heap.localPosition = new Vector3(0, 0.104f, Mathf.Lerp(2.65f, 0.25f + 1.6f * scale, slide));
            heap.localScale = new Vector3(1.34f, 0.99f + slide * 0.36f, 2.35f - slide * 0.65f) * scale;
        }

        private void DischargeSoil()
        {
            if (currentTiltAngle < 25f || SoilVolume <= 0f || DiggableEarth.Instance == null) return;
            dischargeTimer -= Time.fixedDeltaTime;
            if (dischargeTimer > 0f) return;
            dischargeTimer = Mathf.Lerp(0.045f, 0.018f, Mathf.InverseLerp(25f, maxTiltAngle, currentTiltAngle));
            float amount = Mathf.Min(SoilVolume, DiggableEarth.ClodVolume);
            // Follow the floor and the upturned rear lip before dropping into free fall.
            float spread = Mathf.Min(0.94f, heap.localScale.x + 0.2f);
            float lateral = Random.Range(-spread, spread);
            Vector3 outlet = dumpBed.TransformPoint(lateral, 0.78f, -0.77f);
            for (int i = 0; i < 10; i++)
            {
                float z = Mathf.Lerp(heap.localPosition.z, -0.64f, Random.value);
                float y = 0.25f + 0.52f * Mathf.InverseLerp(0.44f, -0.64f, z);
                Vector3 bedPoint = dumpBed.TransformPoint(Random.Range(-spread, spread), y, z);
                DiggableEarth.Instance.Scatter(bedPoint, -dumpBed.forward * 2.8f, 9, 0.14f);
            }
            Vector3 velocity = rb.GetPointVelocity(outlet) - dumpBed.forward * Random.Range(2f, 3.5f);
            DiggableEarth.Instance.ReleaseSoil(outlet, velocity, amount);
            SoilVolume -= amount;
            if (SoilVolume < 0.000001f) SoilVolume = 0f;
            UpdateHeap();
        }

        protected override void Update()
        {
            base.Update();

            if (!isPlayerInside) return;

            if (Input.GetKeyDown(KeyCode.V)) ToggleView();
            if (Input.GetKey(KeyCode.R)) SetBedAngle(currentTiltAngle + tiltSpeed * Time.deltaTime);
            else if (Input.GetKey(KeyCode.F)) SetBedAngle(currentTiltAngle - tiltSpeed * Time.deltaTime);
        }

        private void ToggleView()
        {
            Transform cam = vehicleCamera.transform;
            sideView = !sideView;
            if (sideView)
            {
                chaseView = new Pose(cam.localPosition, cam.localRotation);
                Vector3 eye = new Vector3(8.5f, 2.45f, 2.8f);
                cam.SetLocalPositionAndRotation(eye, Quaternion.LookRotation(new Vector3(0, 1.65f, 0) - eye));
            }
            else cam.SetLocalPositionAndRotation(chaseView.position, chaseView.rotation);
        }

        private void BindHoist()
        {
            for (int i = 0; i < 2; i++)
            {
                string prefix = i == 0 ? "hoist_ram_L_" : "hoist_ram_R_";
                barrels[i] = transform.Find(prefix + "barrel");
                rods[i] = dumpBed.Find(prefix + "rod");
            }
        }

        public void SetBedAngle(float angle)
        {
            if (rods[0] == null) BindHoist();
            currentTiltAngle = Mathf.Clamp(angle, 0f, maxTiltAngle);
            dumpBed.localRotation = Quaternion.Euler(-currentTiltAngle, 0f, 0f);
            for (int i = 0; i < rods.Length; i++)
            {
                Vector3 ram = transform.InverseTransformDirection(rods[i].position - barrels[i].position);
                rods[i].rotation = barrels[i].rotation = transform.rotation * Quaternion.FromToRotation(restRam, ram);
                rods[i].localScale = barrels[i].localScale = new Vector3(1f, 1f, ram.magnitude / restRam.magnitude);
            }
            if (heap != null) UpdateHeap();
        }

        void FixedUpdate()
        {
            DischargeSoil();
            if (!isPlayerInside || rb == null) return;

            Drive(Input.GetAxisRaw("Vertical"), Input.GetAxisRaw("Horizontal"));
        }

        public void Drive(float vert, float horiz)
        {
            if (!isPlayerInside || rb == null) return;
            vert = Mathf.Clamp(vert, -1f, 1f);
            horiz = Mathf.Clamp(horiz, -1f, 1f);
            if (Mathf.Abs(vert) < 0.05f) vert = 0f;
            if (Mathf.Abs(horiz) < 0.05f) horiz = 0f;
            float slew = steerSpeed * (horiz == 0f ? 1.6f : 1f);
            steerAngle = Mathf.MoveTowards(steerAngle, horiz * MaxSteerAngle, slew * Time.fixedDeltaTime);
            curvature = Mathf.Tan(steerAngle * Mathf.Deg2Rad) / Wheelbase;

            // Turn only with actual longitudinal motion, including when reversing or blocked.
            Vector3 forward = Vector3.ProjectOnPlane(rb.rotation * Vector3.forward, Vector3.up).normalized;
            float speed = Vector3.Dot(rb.linearVelocity, forward);
            float yawRate = speed * vert > 0f ? speed * curvature : 0f;
            // Shift the rotation centre to the rear tandem so it follows the turn.
            FollowTerrain(vert * driveSpeed, yawRate * Mathf.Rad2Deg, false, sideways: RearOffset * yawRate);

            // Smooth cargo discharge when bed is elevated (runs in FixedUpdate for stable physics!)
            if (currentTiltAngle > 6f && dumpBed != null)
            {
                Vector3 bedCenter = dumpBed.position + dumpBed.forward * 2.65f + Vector3.up * 0.35f;
                Collider[] hits = Physics.OverlapSphere(bedCenter, 2.6f);
                Vector3 floorNormal = dumpBed.up;

                for (int i = 0; i < hits.Length; i++)
                {
                    if (hits[i] == null) continue;
                    Rigidbody crb = hits[i].attachedRigidbody;
                    if (crb != null && crb != rb && crb.TryGetComponent(out GranularItem item) && item.soilVolume <= 0f)
                    {
                        // Damp unwanted vertical bouncing/jumping so cargo stays flat on the floor:
                        float normalVel = Vector3.Dot(crb.linearVelocity, floorNormal);
                        if (normalVel > 0.05f)
                        {
                            crb.linearVelocity -= floorNormal * normalVel; // Cancel upward bounce off the floor
                        }

                        // Smoothly guide cargo backward along the floor plane through the open tailgate slot:
                        Vector3 exitDir = -dumpBed.forward;
                        float desiredSpeed = Mathf.Lerp(1.2f, 5.0f, currentTiltAngle / maxTiltAngle);
                        Vector3 currentTangentVel = Vector3.ProjectOnPlane(crb.linearVelocity, floorNormal);
                        Vector3 targetTangentVel = exitDir * desiredSpeed;
                        Vector3 deltaVel = targetTangentVel - currentTangentVel;

                        crb.AddForce(deltaVel * 4.0f, ForceMode.Acceleration);
                    }
                }
            }
        }

        // Two painted dashes follow the tyre profile. All six wheels share the same mesh.
        private void AddTyreMark(Transform wheel, float offset, int index)
        {
            if (wheel.Find("Tyre_Paint")) return;
            if (sidewallMark == null)
            {
                sidewallMark = new Mesh { name = "Sidewall paint" };
                sidewallMark.vertices = new[]
                {
                    new Vector3(.302f, .49f, -.084f), new Vector3(.304f, .615f, -.105f),
                    new Vector3(.304f, .622f, -.015f), new Vector3(.302f, .497f, -.012f),
                    new Vector3(.302f, .497f, .024f), new Vector3(.304f, .622f, .030f),
                    new Vector3(.304f, .618f, .072f), new Vector3(.302f, .493f, .058f)
                };
                sidewallMark.triangles = new[] { 0,1,2, 0,2,3, 4,5,6, 4,6,7 };
                sidewallMark.RecalculateNormals();
                var tyre = wheel.GetComponentInChildren<MeshRenderer>().sharedMaterial;
                tyrePaint = new Material(tyre.shader) { name = "Tyre chalk", color = new Color(.93f, .84f, .61f) };
            }
            Transform mark = new GameObject("Tyre_Paint").transform;
            mark.SetParent(wheel, false);
            mark.localRotation = Quaternion.AngleAxis(index * 71f, Vector3.right)
                * Quaternion.AngleAxis(offset < 0f ? 180f : 0f, Vector3.up);
            mark.gameObject.AddComponent<MeshFilter>().sharedMesh = sidewallMark;
            var paint = mark.gameObject.AddComponent<MeshRenderer>();
            paint.sharedMaterial = tyrePaint;
            paint.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        private void LateUpdate()
        {
            bool init = wheels == null;
            if (init) wheels = new WheelState[frontWheels.Length + rearWheels.Length];
            for (int i = 0; i < wheels.Length; i++)
            {
                bool front = i < frontWheels.Length;
                Transform wheel = front ? frontWheels[i] : rearWheels[i - frontWheels.Length];
                if (!wheel) continue;
                ref WheelState state = ref wheels[i];
                Vector3 position = wheel.position;
                if (init)
                {
                    state.position = position;
                    state.offset = transform.InverseTransformPoint(position).x;
                    AddTyreMark(wheel, state.offset, i);
                    Quaternion q = wheel.localRotation;
                    state.roll = 2f * Mathf.Atan2(q.x, q.w) * Mathf.Rad2Deg;
                }

                // Ackermann steering: the inner front wheel runs on a tighter circle.
                float yaw = front ? Mathf.Atan2(Wheelbase * curvature, 1f - state.offset * curvature) * Mathf.Rad2Deg : 0f;
                Quaternion steering = Quaternion.AngleAxis(yaw, Vector3.up);
                Vector3 delta = position - state.position;
                state.position = position;
                if (delta.sqrMagnitude < 9f) // Ignore teleports.
                {
                    Vector3 direction = wheel.parent.rotation * (steering * Vector3.forward);
                    float distance = Vector3.Dot(delta, direction);
                    state.roll = Mathf.Repeat(state.roll + distance * Mathf.Rad2Deg / WheelRadius, 360f);
                }
                wheel.localRotation = steering * Quaternion.AngleAxis(state.roll, Vector3.right);
            }
        }

        protected override void OnGUI()
        {
            base.OnGUI();

            if (isPlayerInside)
            {
                string info = $"Грунт в кузове   {SoilVolume:F2} / {Capacity:F1} м³    •    Наклон {currentTiltAngle:F0}°\n" +
                              "W/S — ход     A/D — руль     V — вид     R — выгрузить     F — опустить кузов";
                DrawVehicleHUD(info);
            }
        }
    }
}
