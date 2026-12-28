namespace KotamonAutopilot
{
    // F11: upgrades the cards like the album's swap button, where 3 identical copies become 1 of the next quality.
    public partial class Collector
    {
        private const int CopiesPerSwap = 3;

        private PlayerCollectionController _album;
        private int _swaps;
        private float _upgradeWait;
        private readonly Dictionary<string, int> _swapsByQuality = new Dictionary<string, int>();

        private void StartUpgrade()
        {
            _showPacksPanel = _showSalePanel = false;
            StopCollecting();
            _panelUntil = Time.unscaledTime + 10f;
            _detail = "";
            _swaps = 0;
            _swapsByQuality.Clear();
            _album = UnityObject.FindObjectOfType<PlayerCollectionController>();
            if (_album == null || _album._cardInfos == null || _album._cardsSettings == null) { _status = "collection not found"; return; }
            if (_album._isOpen || _album._isClosing) { _status = "close the album first"; return; }
            try { StartPlan(); }
            catch (Exception e) { Plugin.Logger.LogError(e); _status = "error"; return; }
            _status = _planning ? "looking for the best point" : "upgrading cards";
            _upgrading = true;
            _upgradeWait = 0f;
            Plugin.Logger.LogInfo("Upgrading started, card groups: " + _album._cardInfos.Count);
        }

        private void StopUpgrade(string why)
        {
            _upgrading = false;
            _commandResult = why + ", swaps " + _swaps;
            _panelUntil = Time.unscaledTime + 20f;
            var totals = new List<string>();
            foreach (var pair in _swapsByQuality) totals.Add(pair.Value + " " + pair.Key);
            _status = "DONE: " + why;
            _detail = string.Join(", ", totals);
            Plugin.Logger.LogInfo("Upgrading finished (" + why + "): " + _swaps + " swaps" + (totals.Count == 0 ? "" : ", got " + _detail));
        }

        // Does one swap at a time, until no card has enough copies.
        private void UpgradeTick(float now)
        {
            if (_planning)
            {
                if (_album == null) { StopUpgrade("collection not available"); return; }
                if (!PlanTick()) return;
            }
            if (now < _upgradeWait) return;
            _upgradeWait = now + 0.12f;
            if (_album == null) { StopUpgrade("collection not available"); return; }
            if (_album._isOpen || _album._isClosing) { StopUpgrade("album open"); return; }

            CardInfo card = FindSwappableCard();
            if (card == null)
            {
                // Nothing left to swap: look for the duplicates worth selling, then finish.
                if (_plan != null && !_saleSearched || _saleSearching)
                {
                    _status = "looking for copies to sell";
                    _upgradeWait = 0f;
                    if (!SaleTick()) return;
                    BuildCardLines();
                }
                _album.RefreshSwapAvailability();
                StopUpgrade(_plan != null ? "best point for the marked card" : "no more cards to upgrade");
                return;
            }

            int id = card.Id;
            var nextQuality = (EQualityType)((int)card.Quality + 1);
            if (!Swap(card, nextQuality)) return;

            _swaps++;
            CountSwap(id);
            string quality = nextQuality.ToString();
            int count;
            _swapsByQuality.TryGetValue(quality, out count);
            _swapsByQuality[quality] = count + 1;
            _status = "upgrading cards";
            _detail = (LoadConfig() ? DescribeCard(id) : id.ToString()) + " -> " + quality;
        }

        private CardInfo FindSwappableCard()
        {
            var cards = _album._cardInfos;
            for (int i = 0; i < cards.Count; i++)
                if (IsSwapAllowed(cards[i].Id) && _album.IsSwapAvailable(cards[i])) return cards[i];
            return null;
        }

        // Takes the copies away and gives the better card. If the better card doesn't arrive, gives the copies back.
        private bool Swap(CardInfo card, EQualityType nextQuality)
        {
            var cards = _album._cardInfos;
            int id = card.Id, before = CopiesOwned(id, nextQuality);
            var better = new CardInfo();
            better.Id = id;
            better.Set = card.Set;
            better.Quality = nextQuality;
            better.Count = 1;

            card.Count -= CopiesPerSwap;
            bool removed = card.Count <= 0;
            if (removed) cards.Remove(card);

            string error = null;
            try { AllServices.Get<GameEventsService>().TakeCard(better); }
            catch (Exception e) { error = e.Message; }

            if (CopiesOwned(id, nextQuality) <= before)
            {
                card.Count += CopiesPerSwap;
                if (removed) cards.Add(card);
                Plugin.Logger.LogError("Card " + id + " was not added to the collection, copies restored. " + error);
                StopUpgrade("swap failed, copies restored");
                return false;
            }
            if (error != null)
            {
                Plugin.Logger.LogError("Swap done but with an error: " + error);
                StopUpgrade("error after the swap");
                return false;
            }
            return true;
        }

        private int CopiesOwned(int id, EQualityType quality)
        {
            int copies = 0;
            var cards = _album._cardInfos;
            for (int i = 0; i < cards.Count; i++)
                if (cards[i] != null && cards[i].Id == id && cards[i].Quality == quality) copies += cards[i].Count;
            return copies;
        }
    }
}
