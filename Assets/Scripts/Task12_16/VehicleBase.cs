using UnityEngine;

namespace Task12_16
{
    public abstract class VehicleBase : MonoBehaviour
    {
        public string vehicleName = "Техника";
        public float interactRadius = 3.8f;
        public Transform exitTransform;
        public Camera vehicleCamera;

        protected bool isPlayerInside = false;
        protected GameObject playerObj;
        protected CharacterController playerCC;
        protected MonoBehaviour playerControllerScript;
        protected Camera playerCamera;
        protected Renderer[] playerRenderers;

        private static VehicleBase activeVehicle = null;

        public static VehicleBase GetActiveVehicle()
        {
            return activeVehicle;
        }

        protected Rigidbody vehicleRb;

        // World Y at which the vehicle rests on the ground at spawn; used by anti-bounce clamps
        protected float restGroundY;

        private readonly RaycastHit[] groundHits = new RaycastHit[24];
        private readonly float[] samples = new float[10];

        // Find a supporting plane along both wheel/track lines. A hollow between
        // contact points can be bridged, while a ridge raises the undercarriage.
        protected void FollowTerrain(float drive, float turn, bool tracked, bool dozer = false, float sideways = 0f)
        {
            Vector3 axis = vehicleRb.rotation * (tracked ? Vector3.right : Vector3.forward);
            Vector3 forward = Vector3.ProjectOnPlane(axis, Vector3.up).normalized;
            Vector3 lateral = Vector3.Cross(Vector3.up, forward);
            float run = tracked ? 1.56f : dozer ? 1.32f : 2.98f;
            float halfWidth = tracked ? 1.04f : 1.07f;
            float rideHeight = tracked || dozer ? 0f : 0.03f;
            Vector3 velocity = forward * drive + lateral * sideways;
            Vector3 centre = vehicleRb.position + velocity * Time.fixedDeltaTime;
            float pitch = 0f, roll = 0f;
            int valid = 0;
            for (int i = 0; i < samples.Length; i++)
            {
                float along = (i % 5 - 2) * 0.5f;
                float side = i < 5 ? -1f : 1f;
                Vector3 point = centre + forward * (along * run) + lateral * (side * halfWidth);
                int hits = Physics.RaycastNonAlloc(point + Vector3.up * 1.35f, Vector3.down,
                    groundHits, 8f, ~0, QueryTriggerInteraction.Ignore);
                float y = float.NegativeInfinity;
                for (int k = 0; k < hits; k++)
                {
                    RaycastHit hit = groundHits[k];
                    if (hit.rigidbody != null || hit.normal.y < 0.55f) continue;
                    y = Mathf.Max(y, hit.point.y);
                }
                samples[i] = y;
                if (float.IsNegativeInfinity(y)) continue;
                valid++;
                pitch += (y - centre.y) * along;
                roll += (y - centre.y) * side;
            }

            pitch = Mathf.Clamp(pitch / (5f * run), -0.62f, 0.62f);
            roll = Mathf.Clamp(roll / (10f * halfWidth), -0.48f, 0.48f);
            float support = float.NegativeInfinity;
            for (int i = 0; i < samples.Length; i++)
            {
                float along = (i % 5 - 2) * 0.5f;
                float side = i < 5 ? -1f : 1f;
                support = Mathf.Max(support, samples[i] - along * run * pitch - side * halfWidth * roll);
            }

            Vector3 normal = (Vector3.up - forward * pitch - lateral * roll).normalized;
            Vector3 heading = Quaternion.AngleAxis(turn * Time.fixedDeltaTime, Vector3.up) * forward;
            // Preserve the compass bearing on a cross-slope. Orthogonal projection
            // would turn the vehicle downhill a little more on every physics tick.
            Vector3 tangent = (heading - Vector3.up * (Vector3.Dot(heading, normal) / normal.y)).normalized;
            Quaternion attitude = Quaternion.LookRotation(tracked ? Vector3.Cross(tangent, normal) : tangent, normal);
            vehicleRb.angularVelocity = Vector3.zero;
            vehicleRb.MoveRotation(Quaternion.RotateTowards(vehicleRb.rotation, attitude, 85f * Time.fixedDeltaTime));
            float vertical = valid == 0 ? vehicleRb.linearVelocity.y + Physics.gravity.y * Time.fixedDeltaTime
                : Mathf.Clamp((support + rideHeight - centre.y) * 18f, -5f, 5f);
            vehicleRb.useGravity = false;
            vehicleRb.linearVelocity = velocity + Vector3.up * vertical;
        }

        protected virtual void OnEnable()
        {
            // Static fields reset on a script reload while the occupied cab survives.
            if (isPlayerInside) activeVehicle = this;
        }

        protected virtual void Start()
        {
            restGroundY = transform.position.y;
            vehicleRb = GetComponent<Rigidbody>();
            if (vehicleRb != null)
            {
                vehicleRb.isKinematic = true;
                vehicleRb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            }

            if (vehicleCamera != null)
            {
                vehicleCamera.enabled = false;
                AudioListener al = vehicleCamera.GetComponent<AudioListener>();
                if (al != null) al.enabled = false;
            }

            FindPlayerReferences();
        }

        protected void FindPlayerReferences()
        {
            if (playerObj != null) return;

            var pc = Object.FindAnyObjectByType<Task4_5.PlayerController>();
            if (pc != null)
            {
                playerObj = pc.gameObject;
                playerControllerScript = pc;
                playerCC = pc.GetComponent<CharacterController>();
                playerCamera = pc.playerCamera != null ? pc.playerCamera : pc.GetComponentInChildren<Camera>(true);
                playerRenderers = pc.GetComponentsInChildren<Renderer>(true);
            }
            else
            {
                GameObject taggedPlayer = GameObject.FindWithTag("Player");
                if (taggedPlayer != null)
                {
                    playerObj = taggedPlayer;
                    playerCC = taggedPlayer.GetComponent<CharacterController>();
                    playerCamera = taggedPlayer.GetComponentInChildren<Camera>(true);
                    playerRenderers = taggedPlayer.GetComponentsInChildren<Renderer>(true);
                }
            }
        }

        protected virtual void Update()
        {
            if (DieselInspection.InputBlocked) return;
            if (playerObj == null)
            {
                FindPlayerReferences();
                if (playerObj == null) return;
            }

            if (!isPlayerInside)
            {
                if (activeVehicle == null)
                {
                    float dist = Vector3.Distance(transform.position, playerObj.transform.position);
                    if (dist <= interactRadius)
                    {
                        bool wantsEnter = Input.GetKeyDown(KeyCode.F);
                        if (wantsEnter)
                        {
                            EnterVehicle();
                        }
                    }
                }
            }
            else
            {
                if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.X))
                {
                    ExitVehicle();
                }
            }
        }

        public virtual void EnterVehicle()
        {
            if (activeVehicle != null && activeVehicle != this) return;

            var cameras = Object.FindAnyObjectByType<Task4_5.CameraController>();
            if (cameras != null && cameras.GetActiveIndex() != 0) cameras.SwitchTo(0);
            activeVehicle = this;
            isPlayerInside = true;

            // Disable player room interaction script so room hotkeys (T, J, L, E, Q) do not conflict with vehicle controls
            var pi = Object.FindAnyObjectByType<Task8_11.PlayerInteraction>();
            if (pi != null) pi.enabled = false;

            if (vehicleRb != null)
            {
                vehicleRb.isKinematic = false;
                vehicleRb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            }

            if (playerCC != null) playerCC.enabled = false;
            if (playerControllerScript != null) playerControllerScript.enabled = false;
            if (playerCamera != null) playerCamera.enabled = false;

            if (playerRenderers != null)
            {
                for (int i = 0; i < playerRenderers.Length; i++)
                {
                    if (playerRenderers[i] != null) playerRenderers[i].enabled = false;
                }
            }

            if (vehicleCamera != null)
            {
                vehicleCamera.enabled = true;
                AudioListener al = vehicleCamera.GetComponent<AudioListener>();
                if (al != null) al.enabled = true;
            }
        }

        public virtual void ExitVehicle()
        {
            isPlayerInside = false;
            if (activeVehicle == this) activeVehicle = null;

            if (vehicleRb != null)
            {
                vehicleRb.linearVelocity = Vector3.zero;
                vehicleRb.angularVelocity = Vector3.zero;
                vehicleRb.isKinematic = true;
            }

            if (vehicleCamera != null)
            {
                vehicleCamera.enabled = false;
                AudioListener al = vehicleCamera.GetComponent<AudioListener>();
                if (al != null) al.enabled = false;
            }

            Vector3 exitCandidate = (exitTransform != null) ? exitTransform.position : transform.position + transform.right * 2.8f;
            // Raycast downwards from 5m above to locate the exact top surface of terrain or ground slab
            if (Physics.Raycast(new Vector3(exitCandidate.x, transform.position.y + 4.5f, exitCandidate.z), Vector3.down, out RaycastHit hit, 15f, ~0, QueryTriggerInteraction.Ignore))
            {
                exitCandidate.y = hit.point.y + 0.15f;
            }
            else
            {
                exitCandidate.y = Mathf.Max(exitCandidate.y, 0.45f);
            }

            if (playerCC != null) playerCC.enabled = false;
            if (playerObj != null)
            {
                playerObj.transform.position = exitCandidate;
                Physics.SyncTransforms();
            }

            if (playerRenderers != null)
            {
                for (int i = 0; i < playerRenderers.Length; i++)
                {
                    if (playerRenderers[i] != null) playerRenderers[i].enabled = true;
                }
            }

            if (playerCamera != null) playerCamera.enabled = true;
            if (playerControllerScript != null) playerControllerScript.enabled = true;
            if (playerCC != null) playerCC.enabled = true;

            // Re-enable player room interaction script
            var pi = Object.FindAnyObjectByType<Task8_11.PlayerInteraction>();
            if (pi != null) pi.enabled = true;
        }

        protected virtual void OnGUI()
        {
            if (DieselInspection.InputBlocked) return;
            float cx = Screen.width * 0.5f;

            if (!isPlayerInside)
            {
                if (activeVehicle == null && playerObj != null)
                {
                    float dist = Vector3.Distance(transform.position, playerObj.transform.position);
                    if (dist <= interactRadius)
                    {
                        GUIStyle promptStyle = new GUIStyle(GUI.skin.box)
                        {
                            fontSize = 15,
                            fontStyle = FontStyle.Bold,
                            alignment = TextAnchor.MiddleCenter
                        };
                        promptStyle.normal.textColor = new Color(1f, 0.95f, 0.3f);
                        GUI.backgroundColor = new Color(0.1f, 0.12f, 0.18f, 0.92f);
                        GUI.Box(new Rect(cx - 190f, Screen.height - 95f, 380f, 38f), "[F] Сесть в " + vehicleName, promptStyle);
                    }
                }
            }
        }

        protected void DrawVehicleHUD(string controlGuide)
        {
            float cx = Screen.width * 0.5f;

            GUIStyle titleStyle = new GUIStyle(GUI.skin.box)
            {
                fontSize = 16,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            titleStyle.normal.textColor = new Color(1f, 0.9f, 0.2f);
            GUI.backgroundColor = new Color(0.12f, 0.12f, 0.16f, 0.92f);
            GUI.Box(new Rect(cx - 240f, 20f, 480f, 34f), "УПРАВЛЕНИЕ: " + vehicleName.ToUpper(), titleStyle);

            GUIStyle guideStyle = new GUIStyle(GUI.skin.box)
            {
                fontSize = 13,
                alignment = TextAnchor.MiddleCenter
            };
            guideStyle.normal.textColor = Color.white;
            GUI.backgroundColor = new Color(0.08f, 0.1f, 0.14f, 0.88f);
            int lineCount = controlGuide.Split('\n').Length;
            float boxHeight = Mathf.Max(48f, lineCount * 22f + 14f);
            float boxY = Screen.height - 58f - boxHeight;
            GUI.Box(new Rect(cx - 380f, boxY, 760f, boxHeight), controlGuide, guideStyle);

            GUIStyle exitStyle = new GUIStyle(GUI.skin.box)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            exitStyle.normal.textColor = new Color(0.9f, 0.95f, 1f);
            GUI.backgroundColor = new Color(0.4f, 0.1f, 0.1f, 0.88f);
            GUI.Box(new Rect(cx - 180f, Screen.height - 54f, 360f, 26f), "[Escape / X] Выйти из кабины", exitStyle);
        }
    }
}
