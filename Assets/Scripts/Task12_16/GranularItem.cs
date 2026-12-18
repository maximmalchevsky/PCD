using UnityEngine;

namespace Task12_16
{
    [RequireComponent(typeof(Rigidbody))]
    public class GranularItem : MonoBehaviour
    {
        public enum GranularType { Sand, Rock, Brick }
        public GranularType itemType = GranularType.Sand;
        public float soilVolume;
        private static PhysicsMaterial granularMat;

        private Rigidbody rb;
        private Vector3 initialPosition;
        private Quaternion initialRotation;

        void Awake()
        {
            rb = GetComponent<Rigidbody>();
            initialPosition = transform.position;
            initialRotation = transform.rotation;

            ConfigurePhysics();
        }

        void Start()
        {
            IgnoreVehicleChassisCollisions();
        }

        public void IgnoreVehicleChassisCollisions()
        {
            Collider myCol = GetComponent<Collider>();
            if (myCol == null) return;

            VehicleBase[] vehicles = Object.FindObjectsByType<VehicleBase>(FindObjectsInactive.Exclude);
            for (int i = 0; i < vehicles.Length; i++)
            {
                if (vehicles[i] == null) continue;
                Collider rootCol = vehicles[i].GetComponent<Collider>();
                if (rootCol != null)
                {
                    Physics.IgnoreCollision(myCol, rootCol, true);
                }
            }
        }

        private void ConfigurePhysics()
        {
            if (rb == null) return;

            if (granularMat == null) granularMat = new PhysicsMaterial("GranularPhysMat")
            {
                dynamicFriction = 0.85f,
                staticFriction = 0.95f,
                bounciness = 0.0f,
                frictionCombine = PhysicsMaterialCombine.Maximum,
                bounceCombine = PhysicsMaterialCombine.Minimum
            };

            Collider col = GetComponent<Collider>();
            if (col != null)
            {
                col.sharedMaterial = granularMat;
            }

            switch (itemType)
            {
                case GranularType.Sand:
                    // ~0.3 m clod of wet soil: heavy, drops fast (low air drag), barely rolls
                    rb.mass = 40f;
                    rb.linearDamping = 0.05f;
                    rb.angularDamping = 4.0f;
                    break;
                case GranularType.Rock:
                    rb.mass = 2.2f;
                    rb.linearDamping = 1.2f;
                    rb.angularDamping = 2.2f;
                    break;
                case GranularType.Brick:
                    rb.mass = 3.6f;
                    rb.linearDamping = 1.4f;
                    rb.angularDamping = 2.5f;
                    break;
            }

            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            // Overlaps with a moving bucket resolve gently instead of shooting chunks away
            rb.maxDepenetrationVelocity = 1.5f;
            rb.sleepThreshold = 0.05f; // settle into a resting pile quickly instead of jittering
        }

        // Soil is inelastic: a clod hitting something loses most of its energy with a dull thud instead of bouncing
        void OnCollisionEnter(Collision collision)
        {
            if (rb == null || rb.isKinematic || itemType != GranularType.Sand) return;
            if (soilVolume > 0f && collision.contactCount > 0 && collision.rigidbody == null
                && DiggableEarth.Instance != null && collision.GetContact(0).normal.y > 0.7f)
            {
                ContactPoint contact = collision.GetContact(0);
                bool settled = collision.collider.TryGetComponent(out DiggableEarth earth)
                    ? earth.Deposit(contact.point, soilVolume)
                    : contact.normal.y > 0.995f && collision.collider.bounds.size.x > 2f &&
                      collision.collider.bounds.size.z > 2f && DiggableEarth.Instance.Settle(contact.point, soilVolume);
                if (!settled) return;
                DiggableEarth.Instance.Scatter(contact.point, Vector3.up, 8, 0.18f);
                soilVolume = 0f;
                gameObject.SetActive(false);
                Destroy(gameObject);
                return;
            }
            if (collision.relativeVelocity.sqrMagnitude < 0.25f) return;
            rb.linearVelocity *= 0.25f;
            rb.angularVelocity *= 0.2f;
        }

        void FixedUpdate()
        {
            // Extra gravity for soil so a falling clod feels heavy rather than floaty
            if (itemType == GranularType.Sand && !rb.isKinematic && !rb.IsSleeping())
            {
                rb.AddForce(Physics.gravity * 0.6f, ForceMode.Acceleration);
            }

            // Airborne safety: ensure cargo never hangs suspended in the sky
            // (well above a raised excavator bucket, which reaches ~6 m and must be able to carry soil)
            if (transform.position.y > 25.0f)
            {
                rb.isKinematic = false;
                rb.linearVelocity = new Vector3(rb.linearVelocity.x, -6.0f, rb.linearVelocity.z);
            }

            if (transform.position.y < -10f || (soilVolume <= 0f && Vector3.Distance(transform.position, initialPosition) > 60f))
            {
                rb.isKinematic = false;
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                transform.position = initialPosition;
                transform.rotation = initialRotation;
            }
        }
    }
}
