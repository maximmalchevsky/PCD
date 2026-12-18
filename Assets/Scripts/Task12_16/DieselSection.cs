using System;
using UnityEngine;

namespace Task12_16
{
    // Geometry and local coordinates from the supplied Practice1216 assembly.
    public sealed class DieselSection : MonoBehaviour
    {
        [Serializable]
        public class Flow
        {
            public Transform target;
            public Vector3[] path;
            public float offset, speedScale;
        }

        [Serializable]
        public class Gear
        {
            public Transform target;
            public float ratio;
            public Vector3 localAxis;
            public void Advance(float degrees) =>
                target.localRotation *= Quaternion.AngleAxis(degrees * ratio, localAxis);
        }

        public Transform crank, camshaft, fan, pump;
        public Transform[] pistons, rods, intake, exhaust;
        public Renderer[] fuelSprayCones, combustionGlows;
        public Light keyLight, rimLight;
        public GameObject coolingGroup, oilGroup, gearboxGroup, hydroElecGroup, turboFuelGroup;
        public Transform waterPumpImpeller, thermostatValve, coolantTankFluid, oilSumpFluid;
        public Flow[] coolantBeads, oilGalleryBeads, hydraulicFlowBeads;
        public Gear[] oilPumpGears, gearboxGears, planetGears;
        public Transform[] oilDrips, hydroPumpPlungers, hydraulicSpools, fuelPumpPlungers;
        public Transform planetCarrier, gearboxSelectorFork, swashplate, hydroBarrel;
        public Transform turboRotor, alternatorRotor, starterPinion;

        public const float Reduction = 14f / 22f * 16f / 20f;
        public int SelectedGear { get; private set; } = 1;
        public float OutputRpm { get; private set; }
        public const float CarrierRatio = 12f / 44f;
        public TravelDrive Travel { get; private set; }
        public float CarrierRpm => OutputRpm * CarrierRatio;
        public float LayRpm => Rpm * gearboxGears[5].ratio;
        public float Rpm { get; private set; }
        public float TargetRpm = 985f;
        public float Angle { get; private set; }
        public bool Running = true;
        public float Speed = 1f / 32f;
        public int PumpMode = 1;
        float TargetTilt => PumpMode == 0 ? 3f : PumpMode == 1 ? 13f : 22f;
        public float Temperature { get; private set; } = 53f;
        public float HydraulicPressure => Mathf.Clamp01(CarrierRpm / 125f) * (PumpMode == 0 ? 8f : PumpMode == 1 ? 120f : 185f);
        public bool Shifting => shiftRemaining > 0;
        public readonly bool[] Visible = { true, true, true, true, true, true };

        const float ShiftDuration = 0.48f;
        static readonly float[] firing = { 0, 480, 240, 600, 120, 360 };
        static readonly int CycleId = Shader.PropertyToID("_Cycle");
        MaterialPropertyBlock cycleProperties;
        Material cycleMaterial;
        Mesh gasMesh, jetMesh;
        public bool FuelOn => Running && Rpm > 420f;
        public bool InspectCylinder { get; set; }
        public bool NearInjection => Angle > 685f || Angle < 54f;
        public bool SlowInjection => InspectCylinder && Speed < .5f && FuelOn && NearInjection;
        float shiftRemaining, ratio = Reduction, previousRatio = Reduction, forkStart;
        float oilPhase, waterPhase, hydraulicPhase, barrelAngle, drops, spoolPhase;
        GameObject[] groups;
        Renderer block;
        Transform sleeve;

        void Awake()
        {
            block = GetComponent<Renderer>();
            groups = new[] { coolingGroup, oilGroup, gearboxGroup, hydroElecGroup, turboFuelGroup };
            keyLight.cullingMask = rimLight.cullingMask = 1 << 30;
            keyLight.intensity = 0.46f;
            rimLight.intensity = 0.33f;
            sleeve = BuildSleeve();
            swashplate.localRotation = Quaternion.Euler(0, TargetTilt, 0);
            EnsureDrive();
            Rpm = TargetRpm;
            Advance(0, 0);
        }

        // A cached cutaway can outlive a script reload in Play Mode.
        public void EnsureDrive()
        {
            if (Travel) return;
            Travel = gameObject.AddComponent<TravelDrive>();
            Travel.Build(this);
        }

        public void SyncIgnition(bool running, float rpm, float target)
        {
            Running = running;
            Rpm = rpm;
            TargetRpm = target;
            Advance(0, 0);
        }

        public void SetVisible(int index, bool value)
        {
            Visible[index] = value;
            if (index != 0)
            {
                groups[index - 1].SetActive(value);
                return;
            }
            block.enabled = value;
            foreach (Transform child in transform)
            {
                if (child == keyLight.transform || child == rimLight.transform || child.TryGetComponent<Camera>(out _) ||
                    Array.IndexOf(groups, child.gameObject) >= 0) continue;
                child.gameObject.SetActive(value);
            }
        }

        // Use the two machined disc meshes from the clutch for the sliding
        // coupling. Its axial position follows the fork, its rotation the output.
        Transform BuildSleeve()
        {
            var hub = new GameObject("Sliding collar").transform;
            hub.SetParent(gearboxGroup.transform, false);
            hub.localPosition = new Vector3(-.692f, -.292f, 0);
            void Disc(int material, float x, float diameter, float width, float y = 0)
            {
                Transform part = Instantiate(gearboxGears[material].target.GetChild(0), hub, false);
                part.name = "Collar detail";
                part.localPosition = new Vector3(x, y, 0);
                part.localScale = new Vector3(diameter, width * .5f, diameter);
            }
            Disc(0, 0, .051f, .026f);
            Disc(1, -.0105f, .059f, .005f);
            Disc(1, .0105f, .059f, .005f);
            Disc(1, 0, .004f, .016f, -.0255f);
            return hub;
        }

        public void SelectGear(int gear)
        {
            if (gear < 0 || gear > 2 || gear == SelectedGear) return;
            SelectedGear = gear;
            shiftRemaining = ShiftDuration;
            previousRatio = ratio;
            forkStart = gearboxSelectorFork.localPosition.x;
        }

        // Two constant-mesh pairs and a direct coupling. Neutral disconnects
        // the sun shaft, while unloaded gears continue to turn on the layshaft.
        void Transmission(float dt, float degrees)
        {
            shiftRemaining = Mathf.Max(0, shiftRemaining - dt);
            float progress = 1f - shiftRemaining / ShiftDuration;
            float selectedRatio = SelectedGear == 1 ? Reduction : SelectedGear == 2 ? 1f : 0f;
            float forkEnd = SelectedGear == 1 ? -.716f : SelectedGear == 2 ? -.668f : -.692f;
            float travel = Mathf.SmoothStep(0f, 1f, progress);
            SetX(gearboxSelectorFork, Mathf.Lerp(forkStart, forkEnd, travel));
            ratio = progress < 0.5f ? Mathf.Lerp(previousRatio, 0f, travel * 2f)
                : Mathf.Lerp(0f, selectedRatio, travel * 2f - 1f);
            OutputRpm = Rpm * ratio;

            for (int i = 0; i < gearboxGears.Length - 1; i++)
            {
                Gear wheel = gearboxGears[i];
                wheel.Advance(degrees);
                if (i < 4)
                    SetX(wheel.target, -0.55f - i * (0.014f + 0.004f * Mathf.Sin(progress * Mathf.PI)));
            }
            float sun = degrees * ratio;
            SetX(sleeve, gearboxSelectorFork.localPosition.x);
            sleeve.Rotate(sun, 0, 0);
            gearboxGears[gearboxGears.Length - 1].target.Rotate(sun, 0, 0);
            // 12 tooth sun, 10 tooth planets, fixed 32 tooth ring.
            float carrier = sun * CarrierRatio;
            planetCarrier.Rotate(carrier, 0, 0);
            foreach (Gear gear in planetGears) gear.Advance(sun - carrier);
        }

        public void Advance(float dt, float manualDegrees, bool paused = false)
        {
            if (!cycleMaterial) BuildChambers();
            float step = paused ? 0 : dt * Speed * (SlowInjection ? .125f : 1f);
            if (!paused) Rpm = Mathf.MoveTowards(Rpm, Running ? TargetRpm : 0f, dt * 1550f);
            float degrees = Rpm * 6f * step + manualDegrees;
            Angle = Mathf.Repeat(Angle + degrees, 720f);
            crank.localRotation = pump.localRotation = Quaternion.Euler(Angle, 0, 0);
            camshaft.localRotation = Quaternion.Euler(Angle * 0.5f, 0, 0);
            fan.localRotation = Quaternion.Euler(Angle * 1.5f, 0, 0);
            for (int i = 0; i < pistons.Length; i++)
                Cylinder(i, Mathf.Repeat(Angle - firing[i], 720f));
            Transmission(dt, degrees);
            float flow = degrees / 5400f;
            Temperature = Mathf.MoveTowards(Temperature, Running ? 70f + Rpm * 0.009f : 22f, step * 0.65f);
            waterPumpImpeller.Rotate(0, 0, degrees * 1.25f);
            SetY(thermostatValve, Mathf.Lerp(-0.058f, -0.042f, Mathf.InverseLerp(48, 84, Temperature)));
            foreach (Gear gear in oilPumpGears) gear.Advance(degrees);
            // Tracers are exaggerated at low speed to keep flow visible.
            float tracer = flow * (Speed < 0.5f ? 8f : 1f);
            FlowAlong(coolantBeads, ref waterPhase, tracer * 0.32f);
            FlowAlong(oilGalleryBeads, ref oilPhase, tracer * 0.38f);
            drops = Mathf.Repeat(drops + tracer, 1f);
            for (int i = 0; i < oilDrips.Length; i++)
            {
                float t = Mathf.Repeat(drops + (float)i / oilDrips.Length, 1);
                oilDrips[i].localPosition = new Vector3((i % 6 - 2.5f) * 0.099f + (i < 6 ? -0.02f : 0.02f),
                    -0.305f - 0.16f * t * t, i % 2 == 0 ? -0.025f : 0.025f);
            }
            float tilt = TargetTilt;
            swashplate.localRotation = Quaternion.RotateTowards(swashplate.localRotation, Quaternion.Euler(0, tilt, 0), 65f * dt);
            float pumpDegrees = degrees * ratio * CarrierRatio;
            barrelAngle = Mathf.Repeat(barrelAngle + pumpDegrees, 360);
            hydroBarrel.localRotation = Quaternion.Euler(barrelAngle, 0, 0);
            Travel.PositionPistons(barrelAngle);
            Travel.Advance(pumpDegrees);
            spoolPhase = Mathf.Repeat(spoolPhase + tracer * 3f, 2 * Mathf.PI);
            for (int i = 0; i < hydraulicSpools.Length; i++)
                SetX(hydraulicSpools[i], -0.71f + Mathf.Sin(spoolPhase + i) * (PumpMode == 0 ? 0.002f : 0.016f));
            FlowAlong(hydraulicFlowBeads, ref hydraulicPhase, tracer * ratio * tilt * 0.06f);
            alternatorRotor.Rotate(degrees * 2.1f, 0, 0);
            bool cranking = Running && Rpm < 620f;
            SetX(starterPinion, Mathf.MoveTowards(starterPinion.localPosition.x, cranking ? -0.326f : -0.275f, dt * 0.4f));
            if (cranking) starterPinion.Rotate(1400f * step, 0, 0);
            turboRotor.Rotate(degrees * 5.5f, 0, 0);
            for (int i = 0; i < fuelPumpPlungers.Length; i++)
                SetY(fuelPumpPlungers[i], -0.025f + Mathf.Sin((Angle * 0.5f + i * 180f) * Mathf.Deg2Rad) * 0.009f);
        }

        void Cylinder(int i, float phase)
        {
            const float radius = 0.042f, length = 0.137f;
            float radians = phase * Mathf.Deg2Rad;
            float z = radius * Mathf.Sin(radians);
            float y = crank.localPosition.y + radius * Mathf.Cos(radians);
            float height = Mathf.Sqrt(length * length - z * z);
            rods[i].localPosition = new Vector3(pistons[i].localPosition.x, y, z);
            rods[i].localRotation = Quaternion.Euler(Mathf.Atan2(-z, height) * Mathf.Rad2Deg, 0, 0);
            SetY(pistons[i], y + height);
            Lift(intake[i], phase - 450f);
            Lift(exhaust[i], phase - 270f);
            // The imported piston crown is 36.5 mm above its pin. Keep the gas
            // inside the moving clearance, including the few mm left at TDC.
            float gap = -.072f - (pistons[i].localPosition.y + .0365f);
            cycleProperties ??= new MaterialPropertyBlock();
            var cycle = new Vector4(phase, FuelOn ? 1f : 0f, Mathf.Max(.001f, gap), 0);
            cycleProperties.SetVector(CycleId, cycle);
            combustionGlows[i].SetPropertyBlock(cycleProperties);
            // On the isolated fuel rack the same nozzle sprays into open air.
            var injector = fuelSprayCones[i];
            injector.enabled = !Visible[0];
            if (injector.enabled && Visible[5])
            {
                cycle.z = .048f;
                cycle.w = 1;
                cycleProperties.SetVector(CycleId, cycle);
                injector.SetPropertyBlock(cycleProperties);
            }
        }

        void BuildChambers()
        {
            cycleMaterial = new Material(Resources.Load<Shader>("DieselCycle")) { name = "Diesel cycle" };
            gasMesh = ChamberMesh(false);
            jetMesh = ChamberMesh(true);
            void Fit(Renderer part, Mesh mesh, float x)
            {
                part.transform.SetLocalPositionAndRotation(new Vector3(x, -.072f, 0), Quaternion.identity);
                part.transform.localScale = Vector3.one;
                part.GetComponent<MeshFilter>().sharedMesh = mesh;
                part.sharedMaterial = cycleMaterial;
                part.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                part.enabled = true;
            }
            for (int i = 0; i < pistons.Length; i++)
            {
                Fit(combustionGlows[i], gasMesh, pistons[i].localPosition.x);
                Fit(fuelSprayCones[i], jetMesh, pistons[i].localPosition.x);
            }
        }

        // Curved bore section and a narrow longitudinal window through the injector.
        // UV.y is negative in the window and runs from head to crown in the chamber.
        static Mesh ChamberMesh(bool isolated)
        {
            const int slices = 32;
            int nozzle = 2 * (slices + 1);
            var vertices = new Vector3[nozzle + 4];
            var uv = new Vector2[vertices.Length];
            var faces = new int[6 * (slices + 1)];
            for (int i = 0; i <= slices; i++)
            {
                float u = 2f * i / slices - 1f;
                float z = isolated ? 0 : -.039f * Mathf.Sqrt(1f - u * u);
                vertices[2*i] = new Vector3(.039f * u, 0, z);
                vertices[2*i+1] = new Vector3(.039f * u, -.09f, z);
                uv[2*i] = new Vector2(u, 0);
                uv[2*i+1] = new Vector2(u, 1);
                int start = i == slices ? nozzle : 2*i;
                int f = 6*i;
                faces[f] = start;
                faces[f+1] = faces[f+3] = start+2;
                faces[f+2] = faces[f+5] = start+1;
                faces[f+4] = start+3;
            }
            for (int i = 0; i < 4; i++)
            {
                int side = i < 2 ? -1 : 1;
                float h = i % 2 == 0 ? 1 : 0;
                vertices[nozzle+i] = new Vector3(side * .0049f, h * (isolated ? .063f : .035f),
                    isolated ? -.005f : -.0526f);
                uv[nozzle+i] = new Vector2(side, -h);
            }
            return new Mesh { name = "Diesel cutaway", vertices = vertices, uv = uv, triangles = faces };
        }

        void OnDestroy()
        {
            if (cycleMaterial) Destroy(cycleMaterial);
            if (gasMesh) Destroy(gasMesh);
            if (jetMesh) Destroy(jetMesh);
        }

        static void SetX(Transform t, float x)
        {
            Vector3 p = t.localPosition;
            p.x = x;
            t.localPosition = p;
        }

        static void SetY(Transform t, float y)
        {
            Vector3 p = t.localPosition;
            p.y = y;
            t.localPosition = p;
        }

        static void Lift(Transform valve, float offset)
        {
            float lift = Mathf.Cos(Mathf.Clamp(offset / 100f, -1, 1) * Mathf.PI * 0.5f);
            SetY(valve, -0.068f - 0.011f * lift * lift);
        }

        static void FlowAlong(Flow[] circuit, ref float phase, float delta)
        {
            phase = Mathf.Repeat(phase + delta, 1f);
            foreach (Flow bead in circuit)
            {
                float u = Mathf.Repeat(phase * bead.speedScale + bead.offset, 1f) * (bead.path.Length - 1);
                int i = Mathf.Min((int)u, bead.path.Length - 2);
                Vector3 start = bead.path[i], end = bead.path[i + 1];
                bead.target.localPosition = Vector3.Lerp(start, end, u - i);
                if ((end - start).sqrMagnitude > 1e-10f)
                    bead.target.localRotation = Quaternion.LookRotation(end - start);
            }
        }
    }
}
