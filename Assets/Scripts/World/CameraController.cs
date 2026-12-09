using UnityEngine;
using UnityEngine.EventSystems;

namespace Wuxia
{
    public sealed class CameraController : MonoBehaviour
    {
        private const float NormalPitch = 50f;
        private const float OverviewPitch = 82f;
        internal static readonly Quaternion CourtyardRotation = Quaternion.Euler(NormalPitch, 0, 0);
        internal event System.Action<string> Changed;
        private Vector2 focus = new(1.1f, -2.5f);
        private float height = 37.5f, extentX = 20f, maxHeight = 46f;
        private float yaw, targetYaw;
        private float pitch = NormalPitch, targetPitch = NormalPitch;
        private bool manualOverview, buildOverview;
        private Vector3 lastMouse;
        private bool dragging;
        private bool dragBlocked;

        internal bool IsOverview => targetPitch > 65f;
        internal void RotateStep(float degrees) => targetYaw += degrees;

        internal void ResetView()
        {
            targetYaw = 0f;
            manualOverview = false;
            targetPitch = buildOverview ? OverviewPitch : NormalPitch;
        }

        internal void ToggleOverview()
        {
            manualOverview = !manualOverview;
            targetPitch = (manualOverview || buildOverview) ? OverviewPitch : NormalPitch;
        }

        internal void SetBuildOverview(bool active)
        {
            buildOverview = active;
            targetPitch = (manualOverview || buildOverview) ? OverviewPitch : NormalPitch;
        }

        private void Update()
        {
            Vector2 previousFocus = focus;
            float previousHeight = height;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);

            if (Input.GetKeyDown(KeyCode.Q)) RotateStep(-45f);
            if (Input.GetKeyDown(KeyCode.E)) RotateStep(45f);
            if (Input.GetKeyDown(KeyCode.R)) ResetView();
            if (Input.GetKeyDown(KeyCode.V)) ToggleOverview();

            float rad = yaw * Mathf.Deg2Rad;
            Vector2 right = new Vector2(Mathf.Cos(rad), -Mathf.Sin(rad));
            Vector2 forward = new Vector2(Mathf.Sin(rad), Mathf.Cos(rad));

            Vector2 keys = Vector2.zero;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) keys.x--;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) keys.x++;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) keys.y--;
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) keys.y++;
            if (keys.sqrMagnitude > 0f)
            {
                Vector2 dir = (right * keys.x + forward * keys.y).normalized;
                focus += dir * (height * 0.52f * dt);
            }

            Vector3 mouse = Input.mousePosition;
            bool heldRight = Input.GetMouseButton(1);
            bool heldMid = Input.GetMouseButton(2);
            bool held = heldRight || heldMid;
            bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            if (held && !dragging)
                dragBlocked = overUi;
            if (held && dragging && !dragBlocked)
            {
                Vector3 delta = mouse - lastMouse;
                if (heldRight)
                {
                    targetYaw += delta.x * 0.32f;
                    targetPitch = Mathf.Clamp(targetPitch - delta.y * 0.22f, 32f, OverviewPitch);
                }
                else
                {
                    float scale = height / Mathf.Max(1, Screen.height);
                    focus -= (right * delta.x + forward * delta.y) * scale;
                }
            }
            dragging = held;
            lastMouse = mouse;
            if (!overUi && !(held && dragBlocked))
                height = Mathf.Clamp(height - Input.mouseScrollDelta.y * 2.6f, 12f, maxHeight);
            focus.x = Mathf.Clamp(focus.x, -extentX, extentX);
            focus.y = Mathf.Clamp(focus.y, -20f, 20f);

            yaw = Mathf.LerpAngle(yaw, targetYaw, Mathf.Clamp01(dt * 12f));
            pitch = Mathf.Lerp(pitch, targetPitch, Mathf.Clamp01(dt * 10f));
            PositionCamera();
            if (focus != previousFocus)
                Changed?.Invoke("camera_move");
            if (height != previousHeight)
                Changed?.Invoke("camera_zoom");
        }

        private void Awake() => PositionCamera();

        internal void SetCourtyardScale(int scale)
        {
            extentX = 20 + scale * 8;
            maxHeight = 46 + scale * 6;
        }

        internal void Frame(Vector2 point, float altitude)
        {
            focus = point;
            height = altitude;
            PositionCamera();
        }

        private void PositionCamera()
        {
            float setback = height / Mathf.Tan(Mathf.Clamp(pitch, 25f, 88f) * Mathf.Deg2Rad);
            Vector3 offset = Quaternion.Euler(0f, yaw, 0f) * new Vector3(0f, 0f, -setback);
            transform.SetPositionAndRotation(new Vector3(focus.x, height, focus.y) + offset,
                Quaternion.Euler(pitch, yaw, 0f));
        }
    }
}
