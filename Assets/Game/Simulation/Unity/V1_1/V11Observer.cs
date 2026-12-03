using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Simulation.Unity
{
    [RequireComponent(typeof(CharacterController))]
    [DefaultExecutionOrder(-40)]
    public sealed class V11Observer : MonoBehaviour
    {
        public const string ScenePath = "Assets/Game/Simulation/Scenes/V1_1_Region.unity";
        [SerializeField] private Camera viewCamera;
        [SerializeField] private Terrain ground;
        private CharacterController motor;
        private float pitch;
        private float verticalSpeed;
        private bool captured;

        public Camera ViewCamera => viewCamera;
        public bool InputCaptured => captured;

        public void Bind(Camera camera, Terrain terrain)
        {
            viewCamera = camera;
            ground = terrain;
        }

        private void Awake() => motor = GetComponent<CharacterController>();

        private void Update()
        {
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
                Capture(false);
            else if (keyboard != null && keyboard.tabKey.wasPressedThisFrame)
                Capture(!captured);
            else if (!captured && mouse != null && mouse.leftButton.wasPressedThisFrame)
                Capture(true);

            if (keyboard != null && TryWaypoint(keyboard, out int waypoint))
                Visit(waypoint);

            Vector2 axes = Vector2.zero;
            if (captured)
            {
                if (mouse != null)
                {
                    Vector2 look = mouse.delta.ReadValue() * 0.12f;
                    transform.Rotate(0f, look.x, 0f);
                    pitch = Mathf.Clamp(pitch - look.y, -85f, 85f);
                    viewCamera.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
                }

                if (keyboard != null)
                {
                    axes = new Vector2(
                        (keyboard.dKey.isPressed ? 1 : 0) - (keyboard.aKey.isPressed ? 1 : 0),
                        (keyboard.wKey.isPressed ? 1 : 0) - (keyboard.sKey.isPressed ? 1 : 0));
                }
            }

            Walk(axes, Time.unscaledDeltaTime);
        }

        private void Walk(Vector2 axes, float elapsed)
        {
            Vector3 movement = transform.TransformDirection(new Vector3(axes.x, 0f, axes.y).normalized)
                * (V11Layout.WalkSpeed * elapsed);
            Vector3 here = transform.position;
            movement.x = Mathf.Clamp(here.x + movement.x, 0.6f, V11Layout.Extent - 0.6f) - here.x;
            movement.z = Mathf.Clamp(here.z + movement.z, 0.6f, V11Layout.Extent - 0.6f) - here.z;
            verticalSpeed = motor.isGrounded ? -2.5f : Mathf.Max(-22f, verticalSpeed - 18f * elapsed);
            movement.y = verticalSpeed * elapsed;
            motor.Move(movement);

            // The riverbed is physical terrain. Recovery only handles stepping into the channel or
            // losing the ground at the outer edge, so the research view never becomes stranded.
            float riverDistance = Mathf.Abs(transform.position.x - V11Layout.RiverX(transform.position.z));
            if (transform.position.y < -1f ||
                (riverDistance < 13f && transform.position.y < V11Layout.WaterY(transform.position.z) - 0.35f))
            {
                Visit(5);
            }
        }

        private void Visit(int waypoint)
        {
            Vector2 location;
            Vector2 facing;
            switch (waypoint)
            {
                case 2:
                    location = V11Layout.Dungeon[0];
                    facing = V11Layout.Dungeon[1];
                    break;
                case 3:
                    location = V11Layout.BeforePortal(105);
                    facing = V11Layout.Portal;
                    break;
                case 4:
                    location = V11Layout.BeforePortal(28);
                    facing = V11Layout.Portal;
                    break;
                case 5:
                    location = new Vector2(V11Layout.BridgeX + 23f, V11Layout.CrossingZ);
                    facing = new Vector2(V11Layout.BridgeX, V11Layout.CrossingZ);
                    break;
                case 6:
                    location = V11Layout.Trade[3];
                    facing = V11Layout.Trade[4];
                    break;
                default:
                    location = V11Layout.Square.center;
                    facing = new Vector2(650, 1320);
                    break;
            }

            motor.enabled = false;
            float y = ground.SampleHeight(V11Layout.At(location, 0f)) + ground.transform.position.y;
            transform.SetPositionAndRotation(V11Layout.At(location, y + 0.04f),
                Quaternion.LookRotation(V11Layout.At(facing - location, 0f), Vector3.up));
            pitch = verticalSpeed = 0f;
            viewCamera.transform.localRotation = Quaternion.identity;
            motor.enabled = true;
        }

        private static bool TryWaypoint(Keyboard keyboard, out int waypoint)
        {
            for (waypoint = 1; waypoint <= 6; ++waypoint)
                if (keyboard[(Key)((int)Key.Digit1 + waypoint - 1)].wasPressedThisFrame)
                    return true;
            return false;
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused)
                Capture(false);
        }

        private void OnDisable() => Capture(false);

        private void Capture(bool active)
        {
            captured = active;
            Cursor.lockState = active ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !active;
        }
    }
}
