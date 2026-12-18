using UnityEngine;

namespace Task12_16
{
    // Sectioned hydraulic travel circuit. Geometry is in the local coordinates
    // of the Practice1216 assembly, with travel along +X and the left side at +Z.
    public sealed class TravelDrive : MonoBehaviour
    {
        public enum Command { Forward, Left, Hold, Right, Reverse }
        public Command Direction = Command.Forward;
        public float LeftRpm => left.motorRpm * DieselSection.CarrierRatio;
        public float RightRpm => right.motorRpm * DieselSection.CarrierRatio;
        public float MotorRpm => right.motorRpm;
        public Transform EndCap { get; private set; }
        public float Tilt => pump.swashplate.localEulerAngles.y;
        public float StrokeMm => 2000f * OrbitRadius * Mathf.Tan(Tilt * Mathf.Deg2Rad);
        public bool Displayed => runningGear && runningGear.gameObject.activeInHierarchy;
        public Transform[] Shoes { get; private set; }
        public Transform Hub => right.hub;
        const float OrbitRadius = .026f, PlateHalf = .003f, ShoeHalf = .0025f;
        const float TrackScale = .27f, Radius = .39f * TrackScale;
        const float Axle = -.30f - 1.65f * TrackScale, Height = -.76f;
        DieselSection pump;
        Transform runningGear;
        Material steel, brass, graphite, orange, red, blue;
        Mesh cylinder;
        Side left, right;

        [System.Serializable]
        sealed class Side
        {
            public Transform frame, hub, sun, carrier, idler;
            public Transform[] planets, rollers;
            [System.NonSerialized] public CrawlerTracks.Belt belt;
            public float motorRpm;
            public Hose supply, drain;
        }

        [System.Serializable]
        sealed class Hose
        {
            public Transform[] markers;
            public Vector3[] path;
            public float length, phase;
            public Material color;

            public void SetColor(Material value)
            {
                if (color == value) return;
                color = value;
                foreach (var t in markers) t.GetComponent<Renderer>().sharedMaterial = value;
            }
            public void Advance(float distance)
            {
                phase = Mathf.Repeat(phase + distance, length);
                for (int i = 0; i < markers.Length; i++)
                {
                    float d = Mathf.Repeat(phase + i * length / markers.Length, length);
                    for (int k = 1; k < path.Length; k++)
                    {
                        Vector3 diff = path[k] - path[k - 1];
                        float span = diff.magnitude;
                        if (d > span) { d -= span; continue; }
                        markers[i].localPosition = path[k - 1] + diff * (d / span);
                        markers[i].localRotation = Quaternion.FromToRotation(Vector3.up, diff);
                        break;
                    }
                }
            }
        }

        static Transform Node(string name, Transform parent, Vector3 position)
        {
            var obj = new GameObject(name) { layer = 30 };
            obj.transform.SetParent(parent, false);
            obj.transform.localPosition = position;
            return obj.transform;
        }

        Transform Part(string name, Transform parent, Vector3 at, Mesh mesh, Material material)
        {
            var t = Node(name, parent, at);
            t.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            t.gameObject.AddComponent<MeshRenderer>().sharedMaterial = material;
            return t;
        }

        Transform Disc(Transform parent, string name, Vector3 at, Vector3 axis, float radius, float width, Material material)
        {
            var t = Part(name, parent, at, cylinder, material);
            t.localScale = new Vector3(2 * radius, width / 2, 2 * radius);
            t.localRotation = Quaternion.FromToRotation(Vector3.up, axis);
            return t;
        }

        public void Build(DieselSection source)
        {
            pump = source;
            var rod = source.hydroPumpPlungers[0];
            cylinder = rod.GetComponent<MeshFilter>().sharedMesh;
            steel = rod.GetComponent<Renderer>().sharedMaterial;
            brass = source.hydroBarrel.GetComponent<Renderer>().sharedMaterial;
            graphite = source.gearboxGroup.GetComponent<Renderer>().sharedMaterials[0];
            orange = source.gearboxGears[0].target.GetChild(0).GetComponent<Renderer>().sharedMaterial;
            red = source.hydraulicFlowBeads[0].target.GetComponent<Renderer>().sharedMaterial;
            blue = source.coolantBeads[0].target.GetComponent<Renderer>().sharedMaterial;
            FitPump();
            runningGear = Node("Hydraulic travel", pump.hydroElecGroup.transform, Vector3.zero);
            left = MakeSide(1);
            right = MakeSide(-1);
            Show(false);
        }

        public void Show(bool value)
        {
            runningGear.gameObject.SetActive(value);
            if (!value) return;
            // Belt vertex buffers are not serialized across an editor script reload.
            foreach (var side in new[]{left, right})
                side.belt ??= new CrawlerTracks.Belt(side.frame.Find("Shoes"), "Belt", 0, graphite);
            // Place the tracers immediately, including when switching views on a paused frame.
            Advance(0);
        }

        void FitPump()
        {
            var parent = pump.hydroElecGroup.transform;
            var plate = pump.swashplate;
            // The outer cover stays square to the input shaft. Only the thin
            // internal steel race swings on the upper and lower trunnions.
            Vector3 center = pump.hydroBarrel.localPosition;
            Vector3 At(float x) => new Vector3(x, center.y, center.z);
            EndCap = Disc(parent, "Stationary pump cover", At(-.902f),
                Vector3.right, .044f, .013f, brass);
            Disc(parent, "Cover flange", At(-.910f), Vector3.right, .044f, .003f, graphite);
            Disc(parent, "Input bearing", At(-.892f), Vector3.right, .016f, .007f, graphite);
            Disc(parent, "Drive spindle", At(-.963f), Vector3.right, .008f, .16f, steel);
            plate.localPosition = At(-.933f);
            plate.localScale = new Vector3(PlateHalf / .012f, .84f, .84f);
            plate.GetComponent<Renderer>().sharedMaterial = steel;
            foreach (int side in new[] { -1, 1 })
            {
                Vector3 pin = plate.localPosition + Vector3.up * (.046f * side);
                Disc(parent, "Trunnion", pin, Vector3.up, .005f, .017f, steel);
                Disc(parent, "Pivot bearing", pin, Vector3.up, .008f, .008f, graphite);
                Disc(parent, "Bearing support", pin + Vector3.right * .0155f,
                    Vector3.right, .0045f, .031f, graphite);
            }
            var barrel = pump.hydroBarrel;
            Disc(barrel, "Barrel flange", Vector3.right * .026f, Vector3.right, .043f, .006f, steel);
            Shoes = new Transform[pump.hydroPumpPlungers.Length];
            for (int i = 0; i < Shoes.Length; i++)
            {
                var pos = Quaternion.Euler(i * 360f / Shoes.Length, 0, 0) * Vector3.up * OrbitRadius;
                pump.hydroPumpPlungers[i].localScale = new Vector3(.013f, .036f, .013f);
                Disc(barrel, "Guide", pos + Vector3.right * .031f, Vector3.right, .0095f, .005f, graphite);
                Shoes[i] = Disc(parent, "Slipper " + i, Vector3.zero, Vector3.right, .009f, ShoeHalf * 2, orange);
            }
        }

        public void PositionPistons(float angle)
        {
            var plate = pump.swashplate;
            Vector3 normal = plate.localRotation * Vector3.right;
            for (int i = 0; i < Shoes.Length; i++)
            {
                var rod = pump.hydroPumpPlungers[i];
                float phase = (angle + i * 360f / Shoes.Length) * Mathf.Deg2Rad;
                float y = Mathf.Cos(phase) * OrbitRadius;
                // Intersect the piston axis with the actual inner face, offset
                // by the shoe thickness. Every shoe lies flush at any tilt.
                float z = Mathf.Sin(phase) * OrbitRadius;
                float x = -(PlateHalf + ShoeHalf + y * normal.y + z * normal.z) / normal.x;
                Vector3 shoe = plate.localPosition + new Vector3(x, y, z);
                Shoes[i].localPosition = shoe;
                Shoes[i].localRotation = Quaternion.FromToRotation(Vector3.up, normal);
                rod.localPosition = shoe - Vector3.right * (rod.localScale.y + ShoeHalf / normal.x);
            }
        }

        Side MakeSide(int sign)
        {
            float z = sign * .335f;
            Vector3 axis = Vector3.forward;
            var side = new Side { frame = Node(sign > 0 ? "Left track" : "Right track", runningGear,
                new Vector3(-.30f, Height, z)) };
            var beltFrame = Node("Shoes", side.frame, Vector3.down * (.45f * TrackScale));
            beltFrame.localScale = Vector3.one * TrackScale;
            side.belt = new CrawlerTracks.Belt(beltFrame, "Belt", 0, graphite);
            beltFrame.GetChild(0).gameObject.layer = 30;

            Vector3 axle = new Vector3(Axle, Height, z);
            var offset = axis * sign;
            // Motor is on the inboard side. The output sprocket engages the inner
            // face of the shoes. The exposed planetary set is on the outer face.
            Disc(runningGear, "Motor", axle - offset * .113f, axis, .061f, .118f, brass);
            Disc(runningGear, "Motor cap", axle - offset * .176f, axis, .064f, .016f, graphite);
            Disc(runningGear, "Flange", axle - offset * .064f, axis, .073f, .017f, steel);
            side.hub = Node("Drive sprocket", runningGear, axle);
            Disc(side.hub, "Output drum", Vector3.zero, axis, .081f, .067f, graphite);
            var tooth = pump.gearboxGears[4].target.GetComponent<MeshFilter>().sharedMesh;
            foreach (int i in new[]{-1,1})
            {
                var wheel = Part("Sprocket", side.hub, axis * (.027f * i), tooth, brass);
                wheel.localScale = new Vector3(.65f, 2.04f, 2.04f);
                wheel.localRotation = Quaternion.Euler(0, 90, 0);
            }

            var gearCenter = axle + offset * .059f;
            var sourceSun = pump.gearboxGears[pump.gearboxGears.Length - 1].target;
            side.sun = Part("Motor pinion", runningGear, gearCenter,
                sourceSun.GetComponent<MeshFilter>().sharedMesh, orange);
            side.sun.localRotation = Quaternion.Euler(0, -90, 0);
            Disc(side.sun, "Motor shaft", Vector3.right * (-.058f * sign), Vector3.right, .012f, .15f, steel);
            Disc(side.sun, "Key", new Vector3(.017f * sign, .007f, 0), Vector3.right, .0028f, .003f, graphite);
            side.carrier = Node("Output carrier", side.hub, offset * .059f);
            side.planets = new Transform[3];
            for (int i = 0; i < 3; i++)
            {
                Vector3 p = Quaternion.Euler(0, 0, i * 120f) * Vector3.up * .062f;
                var gear = Part("Planet", side.carrier, p,
                    pump.planetGears[i].target.GetComponent<MeshFilter>().sharedMesh, steel);
                gear.localRotation = Quaternion.Euler(0, -90, 0) * Quaternion.Euler(i * 12f, 0, 0);
                side.planets[i] = gear;
                Disc(side.carrier, "Carrier arm", p*.62f - offset*.022f, p, .008f, .05f, steel);
                Disc(side.carrier, "Pin", p, axis, .008f, .043f, brass);
                Disc(side.carrier, "Pin cap", p + offset * .022f, axis, .0052f, .004f, graphite);
            }
            // The ring is cut away over the top sector to expose meshing teeth.
            for (int i = 4; i <= 28; i++)
            {
                var r = Quaternion.Euler(0, 0, 360f * i / 32);
                Disc(runningGear, "Ring segment", gearCenter + r * Vector3.up * .099f,
                    r * Vector3.right, .011f, .021f, graphite);
                Disc(runningGear, "Fixed tooth", gearCenter + r * Vector3.up * .094f,
                    axis, .0048f, .023f, brass);
            }

            Vector3 front = new Vector3(.1455f, Height, z);
            side.idler = Node("Idler", runningGear, front);
            Disc(side.idler, "Idler rim", Vector3.zero, axis, .097f, .059f, steel);
            Disc(side.idler, "Idler web", offset * .031f, axis, .081f, .009f, graphite);
            Disc(side.idler, "Idler hub", offset * .036f, axis, .033f, .014f, brass);
            for (int i = 0; i < 8; i++)
                Disc(side.idler, "Hub bolt", Quaternion.Euler(0, 0, i * 45) * Vector3.up * .055f
                    + offset * .038f, axis, .0065f, .009f, steel);
            side.rollers = new Transform[5];
            for (int i = 0; i < 5; i++)
            {
                var p = new Vector3(-.60f + .15f * i, Height - .043f, z);
                var roller = Node("Road roller", runningGear, p);
                side.rollers[i] = roller;
                Disc(roller, "Steel rim", Vector3.zero, axis, .054f, .059f, steel);
                Disc(roller, "Wheel", offset * .031f, axis, .043f, .01f, graphite);
                Disc(roller, "Axle", offset * .037f, axis, .017f, .01f, brass);
                Disc(roller, "Bolt", offset * .038f + Vector3.up * .029f, axis, .005f, .009f, steel);
            }
            Disc(runningGear, "Roller beam", new Vector3(-.3f, Height, z) - offset * .05f, Vector3.right, .041f, .88f, graphite);
            side.supply = Line(sign, .0f, red);
            side.drain = Line(sign, .035f, blue);
            return side;
        }

        Hose Line(int sign, float lane, Material color)
        {
            float z = sign * .19f;
            // A and B run from the distribution valve to each motor. Tracer
            // direction reverses with the spool while the pump keeps spinning.
            var hose = new Hose {
                path = new[] {
                    new Vector3(-.755f + lane, -.036f, .02f + sign * .022f),
                    new Vector3(-.79f + lane, .047f + lane, sign * .094f),
                    new Vector3(-1.095f - lane, .047f + lane, sign * .105f),
                    new Vector3(-1.17f - lane, -.055f, sign * .115f),
                    new Vector3(-1.17f - lane, -.49f, sign * .115f),
                    new Vector3(-1.08f - lane, -.59f - lane, z),
                    new Vector3(Axle - .05f + lane, -.64f - lane, z),
                    new Vector3(Axle - .03f + lane, Height, z)
                },
                markers = new Transform[10]
            };
            for (int i = 1; i < hose.path.Length; i++)
            {
                Vector3 a = hose.path[i-1], b = hose.path[i], delta = b-a;
                Disc(runningGear, "Hydraulic line", (a+b)/2, delta, .008f, delta.magnitude + .004f, graphite);
                Disc(runningGear, "Ferrule", a, delta, .0115f, .02f, steel);
                hose.length += delta.magnitude;
            }
            for (int i = 0; i < hose.markers.Length; i++)
                hose.markers[i] = Disc(runningGear, "Flow", Vector3.zero, Vector3.up, .0094f, .032f, color);
            hose.color = color;
            return hose;
        }

        public void Advance(float pumpDegrees)
        {
            if (!Displayed) return;
            float delivery = Mathf.Tan(Tilt * Mathf.Deg2Rad) / Mathf.Tan(13f * Mathf.Deg2Rad);
            float leftSign = Direction switch { Command.Hold => 0, Command.Reverse or Command.Left => -1, _ => 1 };
            float rightSign = Direction switch { Command.Hold => 0, Command.Reverse or Command.Right => -1, _ => 1 };
            Turn(left, leftSign * delivery, pumpDegrees);
            Turn(right, rightSign * delivery, pumpDegrees);
        }

        void Turn(Side side, float ratio, float pumpDegrees)
        {
            side.motorRpm = pump.CarrierRpm * ratio;
            float input = -pumpDegrees * ratio;
            float output = input * DieselSection.CarrierRatio;
            side.sun.Rotate(input, 0, 0);
            side.hub.Rotate(0, 0, output);
            foreach (var planet in side.planets) planet.Rotate(-(input-output)*1.2f, 0, 0);
            float travel = -output * Mathf.Deg2Rad * Radius;
            if (travel != 0)
            {
                side.belt.Advance(travel / TrackScale);
                side.idler.Rotate(0, 0, output);
                foreach (var roller in side.rollers) roller.Rotate(0, 0, output * Radius / .054f);
            }
            side.supply.SetColor(ratio < 0 ? blue : red);
            side.drain.SetColor(ratio < 0 ? red : blue);
            side.supply.Advance(-input * .004f);
            side.drain.Advance(input * .004f);
        }

        void OnDestroy()
        {
            left?.belt?.Dispose();
            right?.belt?.Dispose();
        }
    }
}
