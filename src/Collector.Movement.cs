namespace KotamonAutopilot
{
    // Teleporting the player and turning the view.
    public partial class Collector
    {
        private const float EyeHeight = 1.5f;

        private CharacterControllerMotor _motor;        // moves the player
        private PlayerCameraController _view;           // turns the player's view

        private bool FindMotor()
        {
            if (_motor == null) _motor = UnityObject.FindObjectOfType<CharacterControllerMotor>();
            return _motor != null;
        }

        private bool FindView()
        {
            if (_view == null) _view = UnityObject.FindObjectOfType<PlayerCameraController>();
            return _view != null;
        }

        // Layers that stop the player: ground, walls and objects.
        private int ObstacleLayers()
        {
            return _motor._collisionMask.value;
        }

        // Position of the player's eyes. The camera always follows the player,
        // while the player component might sit on an object that doesn't move.
        private Vector3 PlayerPosition()
        {
            Camera camera = _raycast._camera;
            if (camera == null) camera = Camera.main;
            return camera != null ? camera.transform.position : _player.transform.position;
        }

        private void Teleport(Vector3 feet)
        {
            _queue.Clear();     // those items are no longer within reach
            _nextScan = 0f;
            _motor.Teleport(feet, _motor.transform.rotation, true);
        }

        // Finds the surface to stand on near the given height, looking down from 3 metres above it.
        private Vector3 GroundAt(Vector3 point, float height)
        {
            RaycastHit hit;
            var above = new Vector3(point.x, height + 3f, point.z);
            if (Physics.Raycast(above, Vector3.down, out hit, 8f, ObstacleLayers(), QueryTriggerInteraction.Ignore))
                return hit.point + Vector3.up * 0.15f;
            return new Vector3(point.x, height + 0.5f, point.z);
        }

        // Teleports beside an item, in the "away" direction, already facing the point to look at.
        // If there is no room there, it arrives on top of the item.
        private void TeleportBeside(Vector3 item, Vector3 away, Vector3 lookAt, float distance)
        {
            away.y = 0f;
            if (away.sqrMagnitude < 0.05f) { away = PlayerPosition() - item; away.y = 0f; }

            Vector3 feet = GroundAt(item, item.y);
            if (away.sqrMagnitude > 0.05f)
            {
                Vector3 direction = away.normalized;
                RaycastHit hit;
                bool blocked = Physics.Raycast(feet + Vector3.up * 1.2f, direction, out hit, distance + 0.4f, ObstacleLayers(), QueryTriggerInteraction.Ignore);
                Vector3 side = GroundAt(item + direction * distance, item.y);
                bool withinReach = Vector3.Distance(side + Vector3.up * EyeHeight, item) < Plugin.Radius.Value - 0.3f;
                if (!blocked && withinReach) feet = side;
            }
            Teleport(feet);

            Vector3 eyes = feet + Vector3.up * EyeHeight, view = lookAt - eyes;
            // Looking almost straight up or down would be ugly: look at the item instead.
            if (new Vector2(view.x, view.z).magnitude < 0.5f) view = item - eyes;
            TurnView(view, 0f);
        }

        // Turns the view, at once if the duration is zero.
        // Cosmetic only: if it fails, the autopilot carries on.
        private void TurnView(Vector3 direction, float duration)
        {
            try
            {
                if (!FindView() || direction.sqrMagnitude <= 0.01f) return;
                Quaternion rotation = Quaternion.LookRotation(direction);
                if (duration > 0f) _view.AnimateLookToWorldRotation(rotation, duration);
                else _view.SnapLookToWorldRotation(rotation);
            }
            catch (Exception e) { Plugin.Logger.LogWarning("Couldn't turn the view: " + e.Message); }
        }
    }
}
