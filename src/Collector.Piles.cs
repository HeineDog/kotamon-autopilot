namespace KotamonAutopilot
{
    // Moving through the open piles, opening the next one and restarting them when they are all done.
    public partial class Collector
    {
        // Map of what lies in the open piles, rebuilt when the common trash runs out.
        private readonly List<JunkPickup> _trash = new List<JunkPickup>();
        private readonly List<JunkPickup> _cardList = new List<JunkPickup>(), _rareList = new List<JunkPickup>();
        private bool _mapped;
        private float _nextTrashMap;

        // The item being approached. Unreachable ones are skipped for a while.
        private readonly HashSet<IntPtr> _skipped = new HashSet<IntPtr>();
        private IntPtr _moveTarget;
        private int _moveTries;
        private float _nextForget;

        // Opening and restarting.
        private int _openTries, _restarts, _takenAtRestart;
        private float _nextLockSearch, _nextPileReport;

        private void ClearTrashMap()
        {
            _trash.Clear();
            _cardList.Clear();
            _rareList.Clear();
            _skipped.Clear();
            _pickTries.Clear();
        }

        // Nothing within reach: moves near the closest trash, or finds something else to do.
        private void MoveToTrash(float now)
        {
            if (now >= _nextForget) { _nextForget = now + 300f; _skipped.Clear(); }
            if (_trash.Count == 0)
            {
                if (now < _nextTrashMap)
                {
                    if (_mapped) NextJob(now); else _status = "waiting for the piles";
                    return;
                }
                if (!MapTrash(now)) return;
                if (_trash.Count == 0) { NextJob(now); return; }
                _openTries = 0;
            }

            JunkPickup nearest = NearestTrash();
            if (nearest == null) return;
            _moveTries = nearest.Pointer == _moveTarget ? _moveTries + 1 : 1;
            _moveTarget = nearest.Pointer;
            if (_moveTries > 2) { _skipped.Add(nearest.Pointer); return; }

            _status = "moving";
            Vector3 item = nearest.transform.position;
            if (_moveTries > 1) Teleport(GroundAt(item, item.y));      // couldn't reach it from the side: go on top of it
            else
            {
                // Arrive on the outer side of the pile, facing its middle.
                Vector3 middle = MiddleOfTrash(item);
                TeleportBeside(item, item - middle, middle, 1.8f);
            }
            _wait = now + 0.35f;
        }

        // Lists everything lying in the open piles. False if a pile is still opening.
        private bool MapTrash(float now)
        {
            _nextTrashMap = now + 10f;
            _mapped = true;
            _cardList.Clear();
            _rareList.Clear();

            var areas = new List<Bounds>();
            foreach (var zone in UnityObject.FindObjectsOfType<JunkZoneController>())
            {
                if (zone._isOpening || zone._isSpawnInProgress)
                {
                    _status = "the pile is opening";
                    _mapped = false;
                    _nextTrashMap = now + 2f;
                    return false;
                }
                if (!zone.IsOpen || zone.Collider == null) continue;
                Bounds area = zone.Collider.bounds;
                area.Expand(2f);        // some items roll out of the pile
                areas.Add(area);
            }

            Vector3 garage;
            bool hasGarage = GaragePoint(out garage);
            int total = 0;
            foreach (var item in UnityObject.FindObjectsOfType<JunkPickup>())
            {
                if (!IsLoose(item)) continue;
                total++;
                Vector3 position = item.transform.position;
                if (!IsInside(areas, position)) continue;
                EJunkType type = item.Data.JunkType;
                if (type == EJunkType.Common) { if (!_skipped.Contains(item.Pointer)) _trash.Add(item); }
                else if (IsCard(type)) _cardList.Add(item);
                // Rare items near the garage have already been delivered.
                else if (!hasGarage || Vector3.Distance(position, garage) > 6f) _rareList.Add(item);
            }
            Plugin.Logger.LogInfo("Map: open zones=" + areas.Count + " trash=" + total + " useful=" + _trash.Count
                + " cards=" + _cardList.Count + " rares=" + _rareList.Count);
            return true;
        }

        [HideFromIl2Cpp]
        private static bool IsInside(List<Bounds> areas, Vector3 point)
        {
            foreach (var area in areas) if (area.Contains(point)) return true;
            return false;
        }

        // The closest trash on the map, or null. Also removes from the map what has been taken.
        private JunkPickup NearestTrash()
        {
            JunkPickup nearest = null;
            float shortest = float.MaxValue;
            Vector3 player = PlayerPosition();
            for (int i = _trash.Count - 1; i >= 0; i--)     // backwards, because items are removed along the way
            {
                JunkPickup item = _trash[i];
                if (!IsCommonTrash(item) || _skipped.Contains(item.Pointer)) { _trash.RemoveAt(i); continue; }
                float distance = Vector3.Distance(player, item.transform.position);
                if (distance < shortest) { shortest = distance; nearest = item; }
            }
            return nearest;
        }

        // Average position of the trash within 8 metres of a point.
        private Vector3 MiddleOfTrash(Vector3 point)
        {
            Vector3 sum = Vector3.zero;
            int count = 0;
            foreach (var item in _trash)
            {
                Vector3 position = item.transform.position;
                if (Vector3.Distance(position, point) > 8f) continue;
                sum += position;
                count++;
            }
            return count > 0 ? sum / count : point;
        }

        // No common trash left: cards, then rare items, then a new pile.
        private void NextJob(float now)
        {
            if (StartPick(_cardList, now, "picking up cards")) return;
            if (_rareList.Count > 0)
            {
                Vector3 garage;
                if (!GaragePoint(out garage)) { _status = "RARES ON THE GROUND: go to the garage and press F9"; _nextTrashMap = now + 5f; return; }
                if (StartPick(_rareList, now, "grabbing a rare item")) return;
            }
            if (now < _nextLockSearch) return;
            _nextLockSearch = now + 5f;
            LockZone closed = FindClosedPile();
            if (closed != null) OpenPile(closed, now); else RestartPiles(now);
        }

        // A pile that can be opened now, or null.
        private static LockZone FindClosedPile()
        {
            foreach (var pile in UnityObject.FindObjectsOfType<LockZone>())
                if (pile.gameObject.activeInHierarchy && pile.JunkZone != null && !pile._isOpen && !pile.HasOpenedJunkZone && pile.IsAvailable) return pile;
            return null;
        }

        private void OpenPile(LockZone pile, float now)
        {
            if (_openTries >= 3) { GiveUp("The pile won't open"); return; }
            _openTries++;
            _pilesOpened++;
            _status = "opening a new pile";
            Plugin.Logger.LogInfo("Opening pile " + pile.JunkZone.Id);
            pile.Buy(_player.Character);
            ForgetFailedThrows();
            _skipped.Clear();
            _pickTries.Clear();
            _nextTrashMap = _wait = now + 6f;       // the trash takes a while to appear
        }

        // Like Jane's door: if the game considers all piles done, restarts them (without the comic).
        private void RestartPiles(float now)
        {
            _status = "DONE: piles can't restart yet";
            var progress = AllServices.Get<JunkZonesProgressService>();
            if (progress == null) return;
            progress.RecalculateZonesCompletion();
            if (!progress._hasPendingZonesCompleteComics)
            {
                _skipped.Clear();       // maybe the trash skipped earlier is what is missing
                ReportPiles(now);
                return;
            }
            // Avoids restarting forever without collecting anything.
            if (_restarts > 0 && _taken == _takenAtRestart) { GiveUp("Piles restarted but nothing collected"); return; }
            if (!progress.TryConsumeZonesCompleteComics()) return;
            progress.ResetAllZonesAndLocks();
            ForgetFailedThrows();
            ClearTrashMap();
            _mapped = false;
            _restarts++;
            _takenAtRestart = _taken;
            _openTries = 0;
            _nextLockSearch = 0f;
            _nextTrashMap = _wait = now + 2f;
            _status = "restarting the piles";
            Plugin.Logger.LogInfo("Piles restarted, time #" + _restarts);
        }

        // Explains in the log, once a minute, why the piles can't be restarted.
        private void ReportPiles(float now)
        {
            if (now < _nextPileReport) return;
            _nextPileReport = now + 60f;
            string text = "";
            foreach (var pile in UnityObject.FindObjectsOfType<LockZone>(true))
                text += " [" + (pile.JunkZone == null ? "?" : pile.JunkZone.Id.ToString()) + " open=" + pile.HasOpenedJunkZone + " clean=" + pile.GetCleanupPercent().ToString("0.0") + "]";
            Plugin.Logger.LogInfo("Piles can't be restarted:" + text);
        }
    }
}
