using UnityEngine;

namespace Task12_16
{
    [RequireComponent(typeof(Rigidbody))]
    public class BulldozerController : VehicleBase
    {
        public Transform bladeTransform;
        public Transform edge;
        public float driveSpeed = 4.5f;
        public float steerSpeed = 48f;
        public float bladeSpeed = 0.9f;
        public float currentBladeHeight;
        private Quaternion restRotation;
        private Vector3 previousEdge;
        private float movingSoilUntil;

        protected override void Start()
        {
            vehicleName = "Бульдозер";
            base.Start();
            vehicleRb.mass = 9500f;
            vehicleRb.linearDamping = 1.5f;
            vehicleRb.angularDamping = 4f;
            vehicleRb.centerOfMass = new Vector3(0, 0.45f, 0);
            restRotation = bladeTransform.localRotation;
            previousEdge = edge.position;
            if (DiggableEarth.Instance != null)
                DiggableEarth.Instance.RegisterBlade(edge.GetComponent<Collider>());
        }

        public void SetBladeHeight(float height)
        {
            currentBladeHeight = Mathf.Clamp(height, 0f, 1.15f);
            // The imported push arms pivot 2.72 m behind the cutting edge.
            float angle = Mathf.Asin(currentBladeHeight / 2.72f) * Mathf.Rad2Deg;
            bladeTransform.localRotation = restRotation * Quaternion.Euler(-angle, 0, 0);
        }

        protected override void Update()
        {
            base.Update();
            if (!isPlayerInside) return;
            if (Input.GetKey(KeyCode.R)) SetBladeHeight(currentBladeHeight + bladeSpeed * Time.deltaTime);
            else if (Input.GetKey(KeyCode.F)) SetBladeHeight(currentBladeHeight - bladeSpeed * Time.deltaTime);
        }

        void FixedUpdate()
        {
            if (!isPlayerInside || vehicleRb == null) return;
            Drive(Input.GetAxisRaw("Vertical"), Input.GetAxisRaw("Horizontal"));
        }

        public void Drive(float vertical, float steering)
        {
            if (!isPlayerInside || vehicleRb == null) return;
            Vector3 direction = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            float distance = Vector3.Dot(edge.position - previousEdge, direction);
            previousEdge = edge.position;
            if (distance > 0.0001f && distance < 0.5f && DiggableEarth.Instance != null)
            {
                float moved = DiggableEarth.Instance.PushWithBlade(edge.position, direction, transform.right, distance);
                if (moved > 0.00001f) movingSoilUntil = Time.time + 0.32f;
            }
            float speed = Time.time < movingSoilUntil ? driveSpeed * 0.55f : driveSpeed;
            FollowTerrain(vertical * speed, (vertical < -0.05f ? -steering : steering) * steerSpeed, false, true);
        }

        protected override void OnGUI()
        {
            base.OnGUI();
            if (!isPlayerInside) return;
            string state = Time.time < movingSoilUntil ? "Сдвигаем грунт" : $"Высота отвала {currentBladeHeight:F2} м";
            DrawVehicleHUD(state + "\nWASD — ехать     R — поднять отвал     F — опустить");
        }
    }
}
