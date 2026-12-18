using UnityEngine;

namespace Task12_16
{
    [DisallowMultipleComponent, DefaultExecutionOrder(-200)]
    public sealed class DieselInspection : MonoBehaviour
    {
        static DieselInspection current;
        static int closedFrame = -1;
        public static bool InputBlocked => current != null || closedFrame == Time.frameCount;

        ExcavatorController machine;
        Task4_5.CameraController cameras;
        DieselSection engine;
        Camera view;
        Camera[] previousViews;
        float previousScale;
        bool previousCursor, previousFog;
        CursorLockMode previousLock;
        int focus;
        Vector3 target;
        float distance, yaw, pitch;
        int drag;
        bool paused;
        float manual;
        float Scale => Mathf.Min(Screen.width / 1152f, Screen.height / 680f);
        const float Sidebar = 248f, Footer = 125f, Header = 72f;

        void OnEnable()
        {
            machine = GetComponent<ExcavatorController>();
            cameras = FindAnyObjectByType<Task4_5.CameraController>();
        }

        public void Open()
        {
            if (InputBlocked) return;
            // Discard the cached pre-cover model after a Play Mode script reload.
            if (engine && engine.Travel && !engine.Travel.EndCap)
            {
                Destroy(engine.gameObject);
                engine = null;
            }
            if (!engine)
            {
                var prefab = Resources.Load<DieselSection>("DieselSection");
                if (!prefab) { Debug.LogError("Missing DieselSection prefab"); return; }
                engine = Instantiate(prefab, new Vector3(0, -1200, 0), Quaternion.identity);
                view = new GameObject("Diesel inspection").AddComponent<Camera>();
                view.transform.SetParent(engine.transform, false);
                view.enabled = false;
                view.clearFlags = CameraClearFlags.SolidColor;
                view.backgroundColor = new Color(.051f, .075f, .10f);
                view.cullingMask = 1 << 30;
                view.nearClipPlane = .002f;
                view.farClipPlane = 9;
                view.fieldOfView = 34;
                view.depth = 300;
            }
            engine.EnsureDrive();
            machine.StartOnFirstUse();
            engine.SyncIgnition(machine.EngineRunning, machine.EngineRpm, machine.ThrottleRpm);
            paused = false;
            manual = 0;
            previousViews = Camera.allCameras;
            foreach (var cam in previousViews) cam.enabled = false;
            previousFog = RenderSettings.fog;
            RenderSettings.fog = false;
            previousScale = Time.timeScale;
            previousCursor = Cursor.visible;
            previousLock = Cursor.lockState;
            Time.timeScale = 0;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            current = this;
            engine.gameObject.SetActive(true);
            view.enabled = true;
            drag = 0;
            Focus(-1);
        }

        public void Close()
        {
            if (current != this) return;
            current = null;
            closedFrame = Time.frameCount;
            if (engine) engine.gameObject.SetActive(false);
            foreach (var cam in previousViews) if (cam) cam.enabled = true;
            Time.timeScale = previousScale;
            RenderSettings.fog = previousFog;
            Cursor.lockState = previousLock;
            Cursor.visible = previousCursor;
        }

        void OnDisable() => Close();
        void OnDestroy() { if (engine) Destroy(engine.gameObject); }

        void Update()
        {
            bool toggle = Input.GetKeyDown(KeyCode.B);
            bool ignition = Input.GetKeyDown(KeyCode.I);
#if ENABLE_INPUT_SYSTEM
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard != null)
            {
                toggle |= keyboard.bKey.wasPressedThisFrame;
                ignition |= keyboard.iKey.wasPressedThisFrame;
            }
#endif
            if (current != this)
            {
                if (InputBlocked || (!toggle && !ignition)) return;
                var driver = VehicleBase.GetActiveVehicle();
                if (driver == machine || machine.NearHood || (!driver && cameras && cameras.GetActiveIndex() == 4))
                {
                    if (toggle) Open();
                    else machine.ToggleIgnition();
                }
                return;
            }
            if (toggle || Input.GetKeyDown(KeyCode.Escape)) { Close(); return; }
            if (ignition) StartStop();
            if (Input.GetKeyDown(KeyCode.Space)) paused = !paused;
            if (Input.GetKeyDown(KeyCode.N)) Speed();
            if (Input.GetKeyDown(KeyCode.P)) NextPump();
            if (Input.GetKeyDown(KeyCode.G)) Focus(3);
            if (Input.GetKeyDown(KeyCode.Alpha7) || Input.GetKeyDown(KeyCode.Keypad7)) Focus(11);
            if (Input.GetKeyDown(KeyCode.Alpha8) || Input.GetKeyDown(KeyCode.Keypad8)) Focus(6);
            if (Input.GetKeyDown(KeyCode.Alpha0)) Focus(-1);
            for (int i = 0; i < 6; i++)
                if (Input.GetKeyDown(KeyCode.Alpha1 + i)) engine.SetVisible(i, !engine.Visible[i]);
            if (Input.GetKeyDown(KeyCode.X)) engine.SelectGear(engine.SelectedGear + 1);
            if (Input.GetKeyDown(KeyCode.Z)) engine.SelectGear(engine.SelectedGear - 1);
            if (paused || !engine.Running)
                manual += (Input.GetKey(KeyCode.RightArrow) ? 1 : Input.GetKey(KeyCode.LeftArrow) ? -1 : 0)
                    * 65f * Time.unscaledDeltaTime;
            engine.Advance(Time.unscaledDeltaTime, manual, paused);
            machine.EngineRpm = engine.Rpm;
            machine.ThrottleRpm = engine.TargetRpm;
            manual = 0;
            Orbit();
        }

        void StartStop()
        {
            machine.ToggleIgnition();
            engine.Running = machine.EngineRunning;
            paused = false;
        }
        void Speed() { engine.Speed = engine.Speed < 1 ? 1 : 1f / 32; paused = false; }
        void NextPump() => engine.PumpMode = (engine.PumpMode + 1) % 3;

        public void Focus(int index)
        {
            focus = index;
            engine.InspectCylinder = index == 6;
            int group = index switch { 6 or 7 => 0, 8 or 9 => 3, 10 or 11 or 12 => 4, _ => index };
            for (int i = 0; i < 6; i++)
                engine.SetVisible(i, group == -1 || group == i || (index == 11 && (i == 0 || i == 3)));
            engine.Travel.Show(index == 11 || index == 12);
            // Remove the sectioned housing in the close-up so that the top
            // camera sees the inclined race, not the roof of the casting.
            engine.hydroElecGroup.GetComponent<Renderer>().enabled = index != 10;
            foreach (var bead in engine.hydraulicFlowBeads) bead.target.gameObject.SetActive(index != 10);
            foreach (var spool in engine.hydraulicSpools) spool.gameObject.SetActive(index != 10);
            var valves = engine.hydroElecGroup.transform.Find("ControlValveBlock");
            if (valves) valves.gameObject.SetActive(index != 10);
            view.orthographic = index == 10 || index == 6;
            float x, y, z;
            (x, y, z, distance, yaw, pitch) = index switch
            {
                0 => (0f, -.19f, 0f, 1.68f, -8f, 6f),
                1 => (.27f, -.17f, 0f, 1.28f, -44f, 12f),
                2 => (0f, -.29f, 0f, 1.25f, -12f, 16f),
                3 => (-.71f, -.333f, 0f, .85f, -15f, 15f),
                4 => (-.34f, -.24f, 0f, 1.9f, -10f, 12f),
                5 => (-.17f, -.04f, 0f, 1.1f, 10f, 15f),
                6 => (-.2475f, -.098f, 0f, .535f, 0f, 0f),
                7 => (0f, -.292f, 0f, .68f, -12f, 12f),
                8 => (-.69f, -.345f, 0f, .435f, -12f, 8f),
                9 => (-.845f, -.292f, 0f, .59f, 73f, 10f),
                10 => (-.958f, -.292f, 0f, .345f, 0f, 0f),
                11 => (-.335f, -.465f, 0f, 3.70f, -16f, 24f),
                12 => (-.62f, -.775f, -.31f, 1.04f, 20f, 14f),
                _ => (-.235f, -.18f, 0f, 2.43f, -12f, 10f)
            };
            // Keep the entire assembly clear of the controls on narrow displays.
            if (index < 6 || index == 11) distance *= Mathf.Max(1f, 1.65f / view.aspect);
            target = new Vector3(x, y, z);
            PlaceCamera();
        }

        void Orbit()
        {
            Vector2 mouse = Input.mousePosition / Scale;
            if (!Input.GetMouseButton(0) && !Input.GetMouseButton(1)) drag = 0;
            float top = Header + (focus is 6 or 10 or 11 or 12 ? 48f : 0f);
            if (mouse.x > Sidebar && mouse.y > Footer && mouse.y < Screen.height / Scale - top)
            {
                if (Input.GetMouseButtonDown(0)) drag = 1;
                if (Input.GetMouseButtonDown(1)) drag = 2;
                distance = Mathf.Clamp(distance * Mathf.Exp(-Input.mouseScrollDelta.y * .13f), .015f, 5f);
            }
            float dx = Input.GetAxisRaw("Mouse X"), dy = Input.GetAxisRaw("Mouse Y");
            if (drag == 1) { yaw += dx * 3; pitch = Mathf.Clamp(pitch - dy * 3, -89, 89); }
            if (drag == 2) target -= (view.transform.right * dx + view.transform.up * dy) * (.009f * distance);
            PlaceCamera();
        }

        void PlaceCamera()
        {
            var rotation = Quaternion.Euler(pitch, yaw, 0);
            if (view.orthographic) view.orthographicSize = distance * Mathf.Tan(view.fieldOfView * Mathf.Deg2Rad * .5f);
            float offset = Mathf.Tan(view.fieldOfView * Mathf.Deg2Rad * .5f) * Scale / Screen.height;
            view.transform.SetLocalPositionAndRotation(target - rotation *
                new Vector3(Sidebar * offset, (Footer - Header) * offset, 1) * distance, rotation);
        }

        static readonly string[] Names = {
            "Дизель и клапаны", "Охлаждение", "Система смазки", "Коробка передач",
            "Насос и электрика", "Турбина и ТНВД", "Цилиндр 1", "Коленвал", "Пары шестерён",
            "Планетарный ряд", "Гидронасос"
        };
        static readonly string[] TravelModes = { "Вперёд", "Влево", "Стоп", "Вправо", "Назад" };
        static readonly string[] Phases = { "Рабочий ход", "Выпуск", "Впуск", "Сжатие" };
        static readonly string[] Gears = { "N   Нейтраль", "1   Пониженная", "2   Прямая" };
        static readonly string[] Pump = { "Холостой ход", "Работа", "Нагрузка" };
        static readonly Color Ink = new Color32(16, 23, 31, 255);
        static readonly Color Panel = new Color32(23, 34, 46, 255);
        static readonly Color Tile = new Color32(37, 51, 65, 255);
        static readonly Color Hover = new Color32(56, 76, 93, 255);
        static readonly Color Accent = new Color32(255, 186, 73, 255);
        static readonly Color Mint = new Color32(106, 226, 202, 255);
        static readonly Color Muted = new Color32(169, 189, 206, 255);
        GUIStyle style;

        static void Fill(Rect rect, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        void Label(Rect rect, string text, int size, Color color, bool bold = false, bool center = false)
        {
            style.fontSize = size;
            style.alignment = center ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
            style.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            style.normal.textColor = color;
            GUI.Label(rect, text, style);
        }

        bool Button(float x, float y, float w, float h, string title, bool selected = false)
        {
            var rect = new Rect(x, y, w, h);
            bool hot = rect.Contains(Event.current.mousePosition);
            Fill(rect, selected ? Accent : hot ? Hover : Tile);
            Label(rect, title, 14, selected ? Ink : Color.white, selected, true);
            return GUI.Button(rect, GUIContent.none, GUIStyle.none);
        }

        void Gauge(float x, string title, string value)
        {
            Label(new Rect(x, 9, 155, 20), title, 12, Muted, true);
            Label(new Rect(x, 28, 155, 32), value, 19, Color.white, true);
        }

        static readonly string[] StrokeInfo = {
            "Газы расширяются и толкают поршень вниз",
            "Поршень выталкивает газы через выпускной клапан",
            "Поршень идёт вниз, через впускной клапан поступает воздух",
            "Клапаны закрыты, поршень сжимает и нагревает воздух"
        };

        void ShowEvent(float angle, bool closeUp)
        {
            Focus(6);
            if (closeUp)
            {
                distance = .185f;
                target.y = -.072f;
                PlaceCamera();
            }
            paused = true;
            manual = Mathf.Repeat(angle - engine.Angle, 720f);
        }

        void CylinderDetail(float center, float bottom)
        {
            float angle = engine.Angle;
            int phase = Mathf.Min(3, (int)(angle / 180));
            bool injecting = engine.FuelOn && (angle >= 699 || angle < 14);
            bool igniting = engine.FuelOn && (angle >= 718 || angle < 22);
            float left = center - 409;
            for (int i = 0; i < 4; i++)
            {
                // Begin the illustrated cycle with intake. The crank datum is firing TDC.
                int stroke = (i + 2) % 4;
                float x = left + 122 * i;
                if (Button(x, Header + 9, 118, 30, Phases[stroke], phase == stroke))
                    ShowEvent(stroke == 0 ? 39f : stroke * 180 + 90, false);
                Fill(new Rect(x, Header + 41, 118, 3), Tile);
                if (phase == stroke)
                    Fill(new Rect(x, Header + 41, 118 * Mathf.Repeat(angle,180) / 180f, 3), Mint);
            }
            if (Button(left+498, Header+9, 99, 30, "Впрыск", injecting && !igniting)) ShowEvent(710, true);
            if (Button(left+601, Header+9, 105, 30, "Вспышка", igniting)) ShowEvent(5, true);
            bool zoom = distance < .31f;
            if (Button(left+710, Header+9, 108, 30, zoom ? "Цилиндр" : "Форсунка"))
            {
                Focus(6);
                if (!zoom) { distance = .185f; target.y = -.072f; PlaceCamera(); }
            }
            if (yaw == 0 && pitch == 0 && Mathf.Approximately(target.x, -.2475f))
            {
                if (zoom)
                {
                    Callout(new Vector3(-.2475f,-.062f,0), injecting ? "Игла открыта" : "Игла закрыта", -95, -25, 117);
                    if (igniting || injecting)
                        Callout(new Vector3(-.232f,-.074f,0), igniting ? "Воспламенение" : "Распыл топлива", 90, 62, 132);
                }
                else if (Mathf.Approximately(distance, .535f))
                {
                    Callout(engine.intake[0].localPosition, phase == 2 ? "Впуск открыт" : "Впуск", -134, -28, 118);
                    Callout(engine.exhaust[0].localPosition, phase == 1 ? "Выпуск открыт" : "Выпуск", 134, -28, 124);
                }
            }
            string text = !engine.FuelOn ? "Подача топлива выключена" :
                igniting ? "Топливо самовоспламеняется в горячем сжатом воздухе" :
                injecting ? "Игла поднята, форсунка распыляет топливо в сжатый воздух" :
                phase == 0 && angle < 83 ? "Смесь горит, давление газов толкает поршень вниз" : StrokeInfo[phase];
            Note(center, bottom, $"{angle:F0}°   /   720°      {text}");
        }

        // Apply the rotation in logical panel coordinates before screen scaling.
        void Callout(Vector3 local, string title, float dx, float dy, float w)
        {
            Vector3 screen = view.WorldToScreenPoint(engine.transform.TransformPoint(local));
            var origin = new Vector2(screen.x, Screen.height - screen.y) / Scale;
            var dest = origin + new Vector2(dx, dy);
            var box = new Rect(dx < 0 ? dest.x - w : dest.x, dest.y - 12, w, 24);
            if (screen.z <= 0 || box.xMin < Sidebar || box.xMax > Screen.width / Scale - 4 ||
                box.yMin < Header + 46 || box.yMax > Screen.height / Scale - Footer - 44) return;
            var matrix = GUI.matrix;
            GUI.matrix = matrix * Matrix4x4.TRS(origin, Quaternion.Euler(0, 0,
                Mathf.Atan2(dy, dx) * Mathf.Rad2Deg), Vector3.one);
            Fill(new Rect(0, -.5f, Vector2.Distance(origin, dest), 1), Accent);
            GUI.matrix = matrix;
            Fill(new Rect(origin.x - 2, origin.y - 2, 5, 5), Accent);
            Fill(box, Panel);
            Fill(new Rect(box.x, box.y, 2, box.height), Accent);
            Label(box, title, 13, Color.white, true, true);
        }

        void Detail(float width, float bottom)
        {
            float center = (width + Sidebar) / 2f;
            var drive = engine.Travel;
            if (focus == 10 && engine.Visible[4])
            {
                if (Button(center - 307, Header + 10, 94, 32, "Сбоку", pitch == 0 && yaw == 0)) Focus(10);
                if (Button(center - 207, Header + 10, 94, 32, "Сверху", pitch == 90 && yaw == 0))
                {
                    Focus(10);
                    pitch = 90;
                    PlaceCamera();
                }
                if (Button(center - 107, Header + 10, 190, 32, "Наклон диска   [P]")) NextPump();
                if (Button(center + 89, Header + 10, 218, 32, "К гусеницам   [7]")) Focus(11);
                if (yaw == 0 && (pitch == 0 || pitch == 90) && Mathf.Approximately(distance, .345f))
                {
                    Callout(engine.hydroBarrel.localPosition, "Барабан", -139, -14, 89);
                    Callout(drive.EndCap.localPosition, "Крышка", 77, 32, 90);
                    Vector3 up = view.transform.up;
                    Vector3 normal = engine.swashplate.localRotation * Vector3.right;
                    Vector3 radial = Vector3.ProjectOnPlane(up, normal).normalized;
                    Callout(engine.swashplate.localPosition + radial * .031f, "Наклонный диск", -75, -67, 144);
                    Callout(new Vector3(-.954f, -.292f, 0) - up * .023f, "Поршни", -55, 87, 94);
                }
                Note(center, bottom, $"Диск   {drive.Tilt:F1}°      •      Ход поршня   {drive.StrokeMm:F1} мм      •      Барабан   {engine.CarrierRpm:F0} об/мин");
            }
            else if (focus is 11 or 12)
            {
                if (!drive.Displayed)
                {
                    if (Button(center - 100, Header + 10, 200, 32, "Показать ходовую")) Focus(focus);
                    return;
                }
                for (int i = 0; i < TravelModes.Length; i++)
                    if (Button(center - 353 + 116 * i, Header + 10, 110, 32, TravelModes[i], i == (int)drive.Direction))
                        drive.Direction = (TravelDrive.Command)i;
                if (Button(center + 227, Header + 10, 135, 32, focus == 11 ? "К редуктору" : "Общий план"))
                    Focus(focus == 11 ? 12 : 11);
                if (focus == 11 && distance > 3 && yaw > -35 && yaw < 5 && pitch > 8 && pitch < 42)
                {
                    Callout(new Vector3(-.999f,-.292f,0), "1   Насос", -72,-21, 86);
                    Callout(new Vector3(-.71f,-.04f,.02f), "2   Распределитель", 58,-33, 155);
                    Callout(new Vector3(-.7455f,-.76f,.19f), "3   Гидромотор", -192,-13, 125);
                    Callout(new Vector3(-.7455f,-.76f,-.39f), "4   Редуктор", -62,-24, 108);
                    Callout(new Vector3(-.03f,-.655f,-.335f), "5   Гусеница", 115,-28, 110);
                }
                string info = focus == 11
                    ? $"Левая   {drive.LeftRpm:F1} об/мин       •       Ведущие звёздочки       •       Правая   {drive.RightRpm:F1} об/мин"
                    : $"Гидромотор   {drive.MotorRpm:F0} об/мин     →     Редуктор     →     Звёздочка   {drive.RightRpm:F1} об/мин";
                Note(center, bottom, engine.SelectedGear == 0 ? "Нейтраль. Включите передачу для привода насоса" : info);
            }
            else if (focus == 6 && engine.Visible[0]) CylinderDetail(center, bottom);
            else if (engine.Visible[3] && (focus == 3 || focus == 8 || focus == 9))
            {
                string text = focus == 9 ?
                    $"Солнце   {engine.OutputRpm:F0} об/мин      •      Венец неподвижен      •      Водило   {engine.CarrierRpm:F0} об/мин" :
                    $"Вход   {engine.Rpm:F0} об/мин      •      Промежуточный вал   {engine.LayRpm:F0} об/мин      •      Выход   {engine.OutputRpm:F0} об/мин";
                Note(center, bottom, text);
            }
        }

        void Note(float x, float bottom, string text)
        {
            var strip = new Rect(x - 312, bottom - 42, 624, 32);
            Fill(strip, Ink);
            Label(strip, text, 14, Mint, false, true);
        }

        void OnGUI()
        {
            if (current != this || Scale <= 0) return;
            style ??= new GUIStyle { clipping = TextClipping.Clip };
            var matrix = GUI.matrix;
            Color color = GUI.color;
            GUI.matrix = Matrix4x4.Scale(new Vector3(Scale, Scale, 1));
            float width = Screen.width / Scale, bottom = Screen.height / Scale - Footer;
            float spacing = (width - Sidebar - 140) / 5;
            Fill(new Rect(0, 0, width, Header), Panel);
            Fill(new Rect(20, 17, 4, 38), Accent);
            Label(new Rect(35, 10, 210, 26), "ДИЗЕЛЬ   R6", 20, Color.white, true);
            Label(new Rect(35, 35, 210, 23), paused ? "ПАУЗА" : !engine.Running ? (engine.Rpm > 0 ? "ОСТАНОВКА" : "ОСТАНОВЛЕН") :
                engine.SlowInjection ? "ЗАМЕДЛЕНИЕ   × 1/256" :
                engine.Speed < 1 ? "ЗАМЕДЛЕНИЕ   × 1/32" : "РЕАЛЬНОЕ ВРЕМЯ", 12, Mint, true);
            Gauge(Sidebar, "КОЛЕНВАЛ", $"{engine.Rpm:F0} об/мин");
            Gauge(Sidebar + spacing, "ВЫХОД КПП", $"{engine.OutputRpm:F0} об/мин");
            Gauge(Sidebar + spacing * 2, "ОХЛАЖДЕНИЕ", $"{engine.Temperature:F0} °C");
            Gauge(Sidebar + spacing * 3, "ГИДРАВЛИКА", $"{engine.HydraulicPressure:F0} бар");
            Gauge(Sidebar + spacing * 4, "ЦИЛИНДР 1", Phases[(int)(engine.Angle / 180)]);
            bool exit = Button(width - 135, 16, 115, 40, "Назад   Esc");
            Fill(new Rect(0, Header, Sidebar, bottom - Header), Ink);
            Label(new Rect(20, 85, 200, 21), "ПОКАЗАТЬ     /     ПРИБЛИЗИТЬ", 12, Muted, true);
            if (Button(20, 116, 208, 35, "Весь агрегат   [0]", focus == -1)) Focus(-1);
            for (int i = 0; i < 6; i++)
            {
                float y = 158 + 40 * i;
                if (Button(20, y, 35, 35, (i + 1).ToString(), engine.Visible[i]))
                    engine.SetVisible(i, !engine.Visible[i]);
                if (Button(60, y, 168, 35, Names[i], i == focus)) Focus(i);
            }
            if (Button(20, 398, 208, 35, "Привод гусениц   [7]", focus == 11)) Focus(11);
            if (Button(20, 441, 101, 31, "Такты   [8]", focus == 6)) Focus(6);
            if (Button(126, 441, 102, 31, Names[7], focus == 7)) Focus(7);
            if (Button(20, 478, 101, 31, "Шестерни", focus == 8)) Focus(8);
            if (Button(126, 478, 102, 31, Names[10], focus == 10)) Focus(10);
            if (Button(20, 515, 101, 31, "Планетарка", focus == 9)) Focus(9);
            if (Button(126, 515, 102, 31, "Редуктор", focus == 12)) Focus(12);

            Fill(new Rect(0, bottom, width, Footer), Panel);
            Fill(new Rect(0, bottom, width, 2), Tile);
            float y1 = bottom + 13, y2 = bottom + 56;
            if (Button(20, y1, 108, 36, engine.Running ? "Стоп   [I]" : "Пуск   [I]")) StartStop();
            if (Button(134, y1, 115, 36, paused ? "Продолжить" : "Пауза")) paused = !paused;
            if (Button(255, y1, 110, 36, "1/32   [N]", engine.Speed < 1)) Speed();
            if (Button(371, y1, 102, 36, "Шаг  +5°")) { paused = true; manual += 5; }
            Label(new Rect(20, y2, 112, 31), $"Газ  {engine.TargetRpm:F0}", 15, Mint, true);
            engine.TargetRpm = GUI.HorizontalSlider(new Rect(133, y2 + 9, 340, 20), engine.TargetRpm, 650, 2150);
            for (int i = 0; i < 3; i++)
                if (Button(510 + 143 * i, y1, 137, 36, Gears[i], engine.SelectedGear == i)) engine.SelectGear(i);
            string state = engine.Shifting ? "Перемещение вилки" : engine.SelectedGear switch {
                1 => "Две пары шестерён   ·   1,96 к 1", 2 => "Валы соединены   ·   1 к 1", _ => "Выходной вал отключён" };
            Label(new Rect(510, y2, 420, 31), "КПП   [Z / X]     " + state, 14, Mint);
            if (Button(width - 192, y1, 172, 36, "Насос   [P]")) NextPump();
            Label(new Rect(width - 192, y2, 172, 31), Pump[engine.PumpMode], 14, Mint, false, true);
            Label(new Rect(20, bottom + 92, width - 40, 24),
                "ЛКМ   вращать       ПКМ   сдвиг       Колесо   масштаб       G   коробка       Пробел   пауза       Стрелки влево / вправо   прокрутка на паузе",
                14, Muted, false, true);
            Detail(width, bottom);
            GUI.matrix = matrix;
            GUI.color = color;
            if (exit) Close();
        }
    }
}
