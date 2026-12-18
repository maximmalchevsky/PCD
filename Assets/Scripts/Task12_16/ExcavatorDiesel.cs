using UnityEngine;

namespace Task12_16
{
    // Exterior accessories only. All positions are relative to the original diesel assembly.
    public sealed class ExcavatorDiesel : MonoBehaviour
    {
        public Transform fan;
        public Transform crankPulley;
        public Transform alternatorPulley;
        public Transform waterPumpPulley;

        private ExcavatorController machine;
        private Light serviceLight;

        void Start()
        {
            machine = GetComponentInParent<ExcavatorController>();
            serviceLight = new GameObject("Service_Lamp").AddComponent<Light>();
            serviceLight.transform.SetParent(transform, false);
            serviceLight.transform.localPosition = new Vector3(0f, 0.62f, 0.61f);
            serviceLight.type = LightType.Point;
            serviceLight.shadows = LightShadows.None;
            serviceLight.range = 1.5f;
            serviceLight.color = new Color(1f, 0.91f, 0.74f);
            serviceLight.intensity = 0.22f;
            serviceLight.enabled = false;
        }

        void LateUpdate()
        {
            if (machine == null) return;
            serviceLight.enabled = machine.hood != null &&
                Quaternion.Angle(machine.hood.localRotation, Quaternion.identity) > 10f;
            if (machine.EngineRpm <= 0f) return;
            float angle = machine.EngineRpm * 6f * Time.deltaTime;
            fan.Rotate(0, 0, angle * 0.3f);
            crankPulley.Rotate(0, 0, angle);
            alternatorPulley.Rotate(0, 0, angle * 1.35f);
            waterPumpPulley.Rotate(0, 0, angle * 1.35f);
        }
    }
}
