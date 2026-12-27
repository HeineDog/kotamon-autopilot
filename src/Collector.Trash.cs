namespace KotamonAutopilot
{
    // Finding the common trash within reach of the player.
    public partial class Collector
    {
        private const int MaxQueue = 30;

        private readonly List<JunkPickup> _queue = new List<JunkPickup>();      // next items to take, best first
        private float _nextScan, _nextDiagnosis;
        private bool _physicsBroken;    // true if the fast search failed: use the zones' lists

        // What a scan has found, plus some figures to explain in the log why it found nothing.
        private class ScanResult
        {
            public readonly HashSet<IntPtr> Seen = new HashSet<IntPtr>();
            public readonly List<KeyValuePair<float, JunkPickup>> Found = new List<KeyValuePair<float, JunkPickup>>();     // priority (lowest first) and item
            public int Hits, Rejected, Common, OpenZones, Listed;
            public float Nearest = float.MaxValue;
            public string RejectedSample = "";
        }

        // Fills the queue with the items within reach: first the types below the target, then by distance.
        private void ScanAround(SessionSave save)
        {
            var result = new ScanResult();
            if (!_physicsBroken) ScanWithPhysics(save, result);
            if (result.Found.Count == 0 && !_autopilot)
            {
                ScanZoneLists(save, result);
                if (result.Found.Count == 0) LogEmptyScan(result);
            }

            result.Found.Sort((a, b) => a.Key.CompareTo(b.Key));
            for (int i = 0; i < result.Found.Count && i < MaxQueue; i++) _queue.Add(result.Found[i].Value);
        }

        // Fast search: asks the physics engine what lies around the player.
        [HideFromIl2Cpp]
        private void ScanWithPhysics(SessionSave save, ScanResult result)
        {
            try
            {
                int layers = _raycast._junkLayerMask.value | _player._pickupLayerMask.value;
                var hits = Physics.OverlapSphere(PlayerPosition(), Plugin.Radius.Value, layers);
                result.Hits = hits.Length;
                for (int i = 0; i < hits.Length; i++)
                    if (hits[i] != null) Consider(hits[i].GetComponentInParent<JunkPickup>(), save, result);
            }
            catch (Exception e)
            {
                _physicsBroken = true;
                Plugin.Logger.LogWarning("Physics search not available, using the zone lists: " + e.Message);
            }
        }

        // Slow search: goes through all the trash listed by the open piles.
        [HideFromIl2Cpp]
        private void ScanZoneLists(SessionSave save, ScanResult result)
        {
            _nextScan = Time.unscaledTime + 1f;
            foreach (var zone in UnityObject.FindObjectsOfType<JunkZoneController>())
            {
                if (!zone.IsOpen || zone.JunkPickups == null) continue;
                var list = zone.JunkPickups;
                result.OpenZones++;
                result.Listed += list.Count;
                for (int i = 0; i < list.Count; i++) Consider(list[i], save, result);
            }
        }

        // Adds an item to the result if it is common trash within reach.
        [HideFromIl2Cpp]
        private void Consider(JunkPickup item, SessionSave save, ScanResult result)
        {
            if (item == null || !result.Seen.Add(item.Pointer)) return;
            if (!IsCommonTrash(item))
            {
                if (result.Rejected++ < 5 && Time.unscaledTime >= _nextDiagnosis)
                {
                    PickupData data = item.Data;
                    result.RejectedSample += " [" + item.name + " taken=" + item._isTaken + " type=" + (data == null ? "no data" : data.JunkType.ToString()) + "]";
                }
                return;
            }
            float distance = DistanceTo(item);
            result.Nearest = Mathf.Min(result.Nearest, distance);
            result.Common++;
            if (distance > Plugin.Radius.Value) return;
            // Types that have already reached the target go last.
            bool done = CollectedSoFar(save, item.Data) >= Plugin.Target.Value;
            result.Found.Add(new KeyValuePair<float, JunkPickup>(done ? distance + 1000f : distance, item));
        }

        [HideFromIl2Cpp]
        private void LogEmptyScan(ScanResult result)
        {
            if (Time.unscaledTime < _nextDiagnosis) return;
            _nextDiagnosis = Time.unscaledTime + 5f;
            Plugin.Logger.LogInfo("Diagnosis: hits=" + result.Hits + " rejected=" + result.Rejected + result.RejectedSample
                + " common=" + result.Common + " open zones=" + result.OpenZones + " listed=" + result.Listed
                + " nearest=" + (result.Common > 0 ? result.Nearest.ToString("0.0") + "m" : "none")
                + " camera=" + PlayerPosition().ToString() + " player=" + _player.transform.position.ToString());
        }

        // Any item lying around: trash, cards, rare items, packs.
        private static bool IsLoose(JunkPickup item)
        {
            return item != null && !item._isTaken && item.gameObject.activeInHierarchy
                && item.Data != null && item.Data.Type == EPickupType.Junk;
        }

        // Only common trash goes into the bag: cards, collectibles, boxes, cases, parts and tapes don't.
        private static bool IsCommonTrash(JunkPickup item)
        {
            return IsLoose(item) && item.Data.JunkType == EJunkType.Common;
        }

        // Cards and pieces of torn cards go straight into the collection.
        private static bool IsCard(EJunkType type)
        {
            return type == EJunkType.Card || type == EJunkType.Part;
        }

        // How many items of this type count towards the achievement so far.
        private static int CollectedSoFar(SessionSave save, PickupData data)
        {
            int id = data.GalleryCountId;
            return save.galleryPickupCounts.ContainsKey(id) ? save.galleryPickupCounts[id] : 0;
        }

        private float DistanceTo(JunkPickup item)
        {
            return Vector3.Distance(PlayerPosition(), item.transform.position);
        }
    }
}
