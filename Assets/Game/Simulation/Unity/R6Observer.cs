using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Simulation.Unity
{
    [RequireComponent(typeof(CharacterController))]
    [DefaultExecutionOrder(-40)]
    public sealed class R6Observer : MonoBehaviour
    {
        [SerializeField] private Camera viewCamera;
        [SerializeField] private R6World world;
        private CharacterController controller;
        private Quaternion startRotation;
        private Vector3 startPosition;
        private float verticalSpeed;
        private float pitch;

        public Camera ViewCamera => viewCamera;

        public void Bind(Camera camera, R6World researchWorld)
        {
            viewCamera = camera;
            world = researchWorld;
        }

        private void Awake()
        {
            controller = GetComponent<CharacterController>();
            startPosition = transform.position;
            startRotation = transform.rotation;
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            if (keyboard == null)
                return;

            if (keyboard.escapeKey.wasPressedThisFrame)
                SetCursor(false);
            else if (keyboard.tabKey.wasPressedThisFrame)
                SetCursor(Cursor.lockState != CursorLockMode.Locked);

            bool locked = Cursor.lockState == CursorLockMode.Locked;
            if (locked)
            {
                if (mouse != null)
                {
                    Vector2 look = mouse.delta.ReadValue() * 0.12f;
                    transform.Rotate(0f, look.x, 0f);
                    pitch = Mathf.Clamp(pitch - look.y, -85, 85);
                    viewCamera.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
                }
                var axes = new Vector2(
                    (keyboard.dKey.isPressed ? 1 : 0) - (keyboard.aKey.isPressed ? 1 : 0),
                    (keyboard.wKey.isPressed ? 1 : 0) - (keyboard.sKey.isPressed ? 1 : 0));
                Move(axes, Time.unscaledDeltaTime);
            }

            if (keyboard.eKey.wasPressedThisFrame)
                world.Inspect(viewCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f)));
            else if (!locked && mouse != null && mouse.leftButton.wasPressedThisFrame)
                world.Inspect(viewCamera.ScreenPointToRay(mouse.position.ReadValue()));

            if (keyboard.spaceKey.wasPressedThisFrame) world.TogglePlayback();
            if (keyboard.periodKey.wasPressedThisFrame) world.Step();
            if (keyboard.digit1Key.wasPressedThisFrame) world.SetSpeed(1);
            if (keyboard.digit2Key.wasPressedThisFrame) world.SetSpeed(2);
            if (keyboard.digit5Key.wasPressedThisFrame) world.SetSpeed(5);
            if (keyboard.xKey.wasPressedThisFrame) world.ToggleInspectedRenewal();
            if (keyboard.zKey.wasPressedThisFrame) world.DepleteInspectedSite();
            if (keyboard.rKey.wasPressedThisFrame) world.ResetWorld();
        }

        private void Move(Vector2 axes, float elapsed)
        {
            var planar = transform.TransformDirection(new Vector3(axes.x, 0f, axes.y).normalized);
            planar *= 6f * elapsed;
            var position = transform.position;
            var limits = world.GroundSize;
            const float margin = 0.5f;
            planar.x = Mathf.Clamp(position.x + planar.x, margin, limits.x - margin) - position.x;
            planar.z = Mathf.Clamp(position.z + planar.z, margin, limits.y - margin) - position.z;
            verticalSpeed = controller.isGrounded ? -2f : Mathf.Max(-30f, verticalSpeed - 20f * elapsed);
            planar.y = verticalSpeed * elapsed;
            controller.Move(planar);
        }

        public void ResetPose()
        {
            controller.enabled = false;
            transform.SetPositionAndRotation(startPosition, startRotation);
            viewCamera.transform.localRotation = Quaternion.identity;
            controller.enabled = true;
            pitch = verticalSpeed = 0f;
        }

        private void OnDisable() => SetCursor(false);

        private static void SetCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
    }
}
