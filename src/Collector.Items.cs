using System.Globalization;

namespace KotamonAutopilot
{
    // Picking up cards, and taking rare items to the garage.
    public partial class Collector
    {
        private enum CarryStep
        {
            None,
            PickUp,         // beside the item
            WaitInHand,     // closing the preview and waiting for the item to reach the hand
            GoToGarage,
            PutDown
        }

        // Places to try in the garage: 8 directions from the marked spot,
        // then 4 directions from each of the 16 places around it.
        private const int DirectionsFromMark = 8, PlacesAround = 16, DirectionsPerPlace = 4;
        private const int MaxDropTries = DirectionsFromMark + PlacesAround * DirectionsPerPlace;

        private CarryStep _carryStep;
        private float _carryStepSince;
        private JunkPickup _carried;
        private int _dropTries;
        private float _nextPreviewCheck;
        private readonly Dictionary<IntPtr, int> _pickTries = new Dictionary<IntPtr, int>();    // attempts per item

        [HideFromIl2Cpp]
        private void SetCarryStep(CarryStep step, float now, float pause)
        {
            if (step != _carryStep) _carryStepSince = now;
            _carryStep = step;
            _wait = now + pause;
        }

        // Goes to the first item on the list. False if the list is empty.
        [HideFromIl2Cpp]
        private bool StartPick(List<JunkPickup> list, float now, string status)
        {
            while (list.Count > 0 && !IsLoose(list[0])) list.RemoveAt(0);
            if (list.Count == 0) return false;

            JunkPickup item = list[0];
            EJunkType type = item.Data.JunkType;
            int tries;
            _pickTries.TryGetValue(item.Pointer, out tries);
            if (tries >= 3)
            {
                // Opening a new pile could lose the item: better to stop.
                Plugin.Logger.LogError("Can't pick up " + item.Data.name + " (" + type + "): autopilot off, no pile opened");
                SetAutopilot(false);
                _detail = "item to pick up by hand: " + GameName(item.Data);
                return true;
            }
            _pickTries[item.Pointer] = tries + 1;
            _carried = item;
            _dropTries = 0;
            _status = status;
            Vector3 position = item.transform.position;
            TeleportBeside(position, PlayerPosition() - position, position, 1.5f);
            SetCarryStep(CarryStep.PickUp, now, IsCard(type) ? 0.3f : 0.6f);
            return true;
        }

        // Also runs while the preview of a rare item is open.
        private void CarryTick(float now)
        {
            if (now < _wait) return;
            if (now - _carryStepSince > 20f)
            {
                GiveUp("Stuck at step " + (int)_carryStep + " with an item");
                _detail = "check what you're holding";
                return;
            }
            switch (_carryStep)
            {
                case CarryStep.PickUp: PickUpItem(now); break;
                case CarryStep.WaitInHand: WaitForItem(now); break;
                case CarryStep.GoToGarage: GoToGarage(now); break;
                case CarryStep.PutDown: PutItemDown(now); break;
            }
        }

        private void PickUpItem(float now)
        {
            if (!IsLoose(_carried)) { SetCarryStep(CarryStep.None, now, 0.2f); return; }
            EJunkType type = _carried.Data.JunkType;
            PickupData data = _carried.Data;
            if (!_player.Pick(_carried, false)) { SetCarryStep(CarryStep.None, now, 0.5f); return; }
            _detail = IsCard(type) ? "card picked up" : GameName(data);
            Plugin.Logger.LogInfo("Taken " + type + ": " + data.name);
            // Cards fly into the collection on their own; rare items must be carried.
            if (IsCard(type)) { _cards++; SetCarryStep(CarryStep.None, now, 0.5f); }
            else SetCarryStep(CarryStep.WaitInHand, now, 0.8f);
        }

        private void WaitForItem(float now)
        {
            _status = "grabbing a rare item";
            if (now >= _nextPreviewCheck)
            {
                _nextPreviewCheck = now + 0.5f;
                var preview = FindOpenCardView();
                if (preview != null) { preview.HandleTakePressed(); _wait = now + 1f; return; }
            }
            Pickup held = _player._pickup;
            bool inHand = held != null && held.Pointer == _carried.Pointer && _player._pickupReachedHands;
            if (inHand && !_player._inputService._isUIModeActive) SetCarryStep(CarryStep.GoToGarage, now, 0.2f);
        }

        // Goes to the next place that can be tried in the garage.
        private void GoToGarage(float now)
        {
            Vector3 garage, place;
            if (!GaragePoint(out garage)) { SetAutopilot(false); _detail = "garage not marked (F9)"; return; }
            _status = "taking it to the garage";
            _queue.Clear();
            while (!DropPlace(garage, _dropTries, out place) && _dropTries < MaxDropTries) _dropTries++;
            if (_dropTries >= MaxDropTries) { GarageFull(); return; }
            float direction = _dropTries < DirectionsFromMark ? _dropTries * 45f : (_dropTries % DirectionsPerPlace) * 90f + 22f;
            _motor.Teleport(place + Vector3.up * 0.1f, Quaternion.Euler(0f, direction, 0f), true);
            SetCarryStep(CarryStep.PutDown, now, _dropTries == 0 ? 0.7f : 0.4f);
        }

        // The game refuses to put the item down where there is no room: in that case tries the next place.
        private void PutItemDown(float now)
        {
            _player.DropByPlayer(0.3f, true);
            Pickup held = _player._pickup;
            if (held != null && held.Pointer == _carried.Pointer)
            {
                if (++_dropTries >= MaxDropTries) GarageFull();
                else SetCarryStep(CarryStep.GoToGarage, now, 0.1f);
                return;
            }
            _rares++;
            // Off the list, or it would be taken from the garage again.
            IntPtr delivered = _carried.Pointer;
            _rareList.RemoveAll(item => item == null || item.Pointer == delivered);
            _pickTries.Remove(delivered);
            Plugin.Logger.LogInfo("Left in the garage: " + _detail + (_dropTries > 0 ? " (attempt " + (_dropTries + 1) + ")" : ""));
            _carried = null;
            if (held == null) _player.EnsureBagInHands();
            SetCarryStep(CarryStep.None, now, 1.2f);
        }

        private void GarageFull()
        {
            GiveUp("No room to put the item down");
            _detail = "garage full: drop the item yourself";
        }

        // Where to stand for the given attempt. The places around the mark are 1.3 and 2.6 metres away from it,
        // and are valid only if no wall or object is in between.
        private bool DropPlace(Vector3 garage, int attempt, out Vector3 place)
        {
            place = garage;
            if (attempt < DirectionsFromMark) return true;
            int number = (attempt - DirectionsFromMark) / DirectionsPerPlace;
            float radius = number < 8 ? 1.3f : 2.6f;
            Vector3 direction = Quaternion.Euler(0f, (number % 8) * 45f, 0f) * Vector3.forward;
            Vector3 chest = garage + Vector3.up * 0.9f;
            int layers = ObstacleLayers();
            RaycastHit hit;
            if (Physics.Raycast(chest, direction, out hit, radius + 0.4f, layers, QueryTriggerInteraction.Ignore)) return false;
            if (!Physics.Raycast(chest + direction * radius, Vector3.down, out hit, 1.6f, layers, QueryTriggerInteraction.Ignore)) return false;
            place = hit.point;
            return true;
        }

        // F9: saves the player's position in the settings, as "x|y|z".
        private void MarkGarage()
        {
            if (!FindMotor()) return;
            Vector3 position = _motor.transform.position;
            var culture = CultureInfo.InvariantCulture;     // always a dot as the decimal separator
            Plugin.Garage.Value = position.x.ToString(culture) + "|" + position.y.ToString(culture) + "|" + position.z.ToString(culture);
            _detail = "garage marked";
            Plugin.Logger.LogInfo("Garage marked at " + Plugin.Garage.Value);
        }

        // Reads the position back. False if the garage was never marked.
        private static bool GaragePoint(out Vector3 point)
        {
            point = Vector3.zero;
            string[] parts = (Plugin.Garage.Value ?? "").Split('|');
            if (parts.Length != 3) return false;
            var numbers = new float[3];
            for (int i = 0; i < 3; i++)
                if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out numbers[i])) return false;
            point = new Vector3(numbers[0], numbers[1], numbers[2]);
            return true;
        }
    }
}
