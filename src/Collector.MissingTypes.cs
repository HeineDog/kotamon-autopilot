namespace KotamonAutopilot
{
    // The panel listing the trash types in the open piles that are still below the target.
    public partial class Collector
    {
        private const int MaxMissingRows = 10;

        private class TrashType
        {
            public int Id;          // the key of the game's counters
            public string Name;     // in the game's language
            public bool Counts;     // false if the achievement ignores it
        }

        private readonly Dictionary<IntPtr, TrashType> _types = new Dictionary<IntPtr, TrashType>();    // already looked up
        private List<string> _missing;      // the panel's lines, or null to hide it
        private float _nextMissing;
        private bool _missingBroken;        // it failed once: don't try again

        private void ClearMissing()
        {
            _types.Clear();
            _missing = null;
            _nextMissing = 0f;
        }

        // Rebuilds the list every 3 seconds, from the map of the piles.
        private void RefreshMissing(SessionSave save, float now)
        {
            if (_missingBroken || now < _nextMissing || !_mapped) return;
            _nextMissing = now + 3f;
            try
            {
                if (!LoadConfig()) return;

                // How many items of each type are in the piles.
                var inPiles = new Dictionary<int, int>();
                var names = new Dictionary<int, string>();
                foreach (var item in _trash)
                {
                    if (!IsCommonTrash(item)) continue;
                    TrashType type = TypeOf(item.Data, save);
                    if (!type.Counts) continue;
                    int count;
                    inPiles.TryGetValue(type.Id, out count);
                    inPiles[type.Id] = count + 1;
                    names[type.Id] = type.Name;
                }

                // Keep the types below the target, starting from the furthest behind.
                int target = Plugin.Target.Value;
                var rows = new List<KeyValuePair<int, string>>();
                foreach (var pair in inPiles)
                {
                    int collected = save.galleryPickupCounts.ContainsKey(pair.Key) ? save.galleryPickupCounts[pair.Key] : 0;
                    if (collected >= target) continue;
                    string name = names[pair.Key];
                    if (name.Length > 24) name = name.Substring(0, 23) + "...";
                    rows.Add(new KeyValuePair<int, string>(collected, name + "  " + collected + "/" + target + "  (" + pair.Value + " here)"));
                }
                if (rows.Count == 0) { _missing = null; return; }
                rows.Sort((a, b) => a.Key.CompareTo(b.Key));

                var lines = new List<string>();
                lines.Add("UNDER " + target + " IN THE PILES: " + rows.Count);
                for (int i = 0; i < rows.Count && i < MaxMissingRows; i++) lines.Add(rows[i].Value);
                if (rows.Count > MaxMissingRows) lines.Add("and " + (rows.Count - MaxMissingRows) + " more");
                _missing = lines;
            }
            catch (Exception e)
            {
                _missingBroken = true;
                _missing = null;
                Plugin.Logger.LogWarning("List of missing types not available: " + e);
            }
        }

        // The item's name in the game's language, or its internal name if there is no translation.
        private static string GameName(PickupData data)
        {
            if (data._galleryCountTarget != null) data = data._galleryCountTarget;
            string name = null;
            try { name = I2.Loc.LocalizationManager.GetTranslation(data.Name, true, 0, true, false, null, null, true); }
            catch { }       // no translation
            return string.IsNullOrEmpty(name) ? data.name : name.Replace("\n", " ").Trim();
        }

        [HideFromIl2Cpp]
        private TrashType TypeOf(PickupData data, SessionSave save)
        {
            TrashType type;
            if (_types.TryGetValue(data.Pointer, out type)) return type;

            // Some variants count towards another item in the gallery.
            PickupData counted = data._galleryCountTarget;
            if (counted == null) counted = data;
            type = new TrashType();
            type.Id = data.GalleryCountId;
            type.Name = GameName(data);
            type.Counts = !AchievementsService.IsGalleryExcluded(_config, counted)
                && counted.TrashAchievementCatalogVersion <= save.trashAchievementCatalogVersion;
            _types[data.Pointer] = type;
            return type;
        }
    }
}
