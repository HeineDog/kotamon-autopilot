namespace KotamonAutopilot
{
    // F6: opens the card packs lying around, then spends all the money on new ones.
    // Everything goes through the game's own shop and screens, one pack at a time.
    public partial class Collector
    {
        private OfficeDoor _office;         // the shop is behind this door
        private Computer _computer;         // used only if there is no door
        private readonly Queue<JunkPickup> _loosePacks = new Queue<JunkPickup>();   // usually in the garage
        private bool _stopPacks;            // asked to stop: finish the pack in hand first
        private bool _cardsShown;           // the cards of the current pack have appeared
        private int _packsOpened, _packsFound, _moneyBeforePacks;
        private float _packWait;
        private float _lastPack;            // when something last happened, to notice if it gets stuck
        private float _confirmUntil;        // a second F6 before this time confirms

        // It empties the wallet, so F6 must be pressed twice.
        private void AskOrStartPacks(float now)
        {
            if (now < _confirmUntil) { StartPacks(); return; }
            _confirmUntil = _panelUntil = now + 4f;
            _showPacksPanel = true;
            _showSalePanel = false;
            _status = "press F6 again to spend all the money";
            _detail = "";
        }

        private void StartPacks()
        {
            StopCollecting();
            _confirmUntil = 0f;
            _showPacksPanel = true;
            _showSalePanel = false;
            _panelUntil = Time.unscaledTime + 10f;
            _packsOpened = _packsFound = _packsAsExpected = _packsUnexpected = 0;
            _detail = "";
            _player = UnityObject.FindObjectOfType<PlayerPickupController>();
            _office = UnityObject.FindObjectOfType<OfficeDoor>();
            _computer = _office != null ? null : UnityObject.FindObjectOfType<Computer>();
            if (_player == null || !HasShop()) { _status = "waiting for a game"; return; }

            _moneyBeforePacks = _player._parametersService.GetValue(ParameterType.Money);
            _stopPacks = _cardsShown = false;
            _packWait = 0f;
            _lastPack = Time.unscaledTime;
            _loosePacks.Clear();
            foreach (var item in FindLoosePacks()) _loosePacks.Enqueue(item);
            _status = "buying a pack";
            _wasInBackground = Application.runInBackground;
            Application.runInBackground = true;
            _buyingPacks = true;
            Plugin.Logger.LogInfo("Card packs: " + _loosePacks.Count + " already here, then buying with money " + _moneyBeforePacks);
        }

        // The packs lying around, usually in the garage.
        [HideFromIl2Cpp]
        private static List<JunkPickup> FindLoosePacks()
        {
            var packs = new List<JunkPickup>();
            foreach (var item in UnityObject.FindObjectsOfType<JunkPickup>())
                if (IsLoose(item) && item.Data.JunkType == EJunkType.CardBox) packs.Add(item);
            return packs;
        }

        private void StopPacks(string why)
        {
            _buyingPacks = false;
            Application.runInBackground = _wasInBackground;
            _panelUntil = Time.unscaledTime + 20f;
            _status = "DONE: " + why;
            _commandResult = why + ", packs " + _packsOpened;
            int money = _player == null ? 0 : _player._parametersService.GetValue(ParameterType.Money);
            Plugin.Logger.LogInfo("Card packs finished (" + why + "): opened " + _packsOpened + " (" + _packsFound + " already here), money " + _moneyBeforePacks + " -> " + money
                + (_packsAsExpected + _packsUnexpected == 0 ? "" : ", as forecast " + _packsAsExpected + ", different " + _packsUnexpected));
            if (_player != null && _player._pickup == null) _player.EnsureBagInHands();
        }

        private bool HasShop() { return _office != null || _computer != null; }

        // One step. The checks go from the end of the process (cards on screen) back to its start (buying),
        // so each call continues from wherever the game is.
        private void PackTick(float now)
        {
            if (now < _packWait) return;
            _packWait = now + 0.2f;
            if (_player == null || !HasShop()) { StopPacks("error"); return; }
            if (now - _lastPack > 40f)
            {
                Plugin.Logger.LogError("Card packs stuck: opening=" + _player._isOpeningCardBox + " menu=" + _player._inputService._isUIModeActive);
                StopPacks("error");
                return;
            }

            // The pack's cards are on screen: reveal and keep each one, never sell.
            var cards = FindOpenCardView();
            if (cards != null)
            {
                _status = "opening a pack";
                if (!_cardsShown) { _cardsShown = true; _lastPack = now; }
                cards.HandleTakePressed();
                return;
            }
            if (_player._isOpeningCardBox) { _status = "opening a pack"; return; }

            // The cards have gone: this pack is finished.
            if (_cardsShown)
            {
                _cardsShown = false;
                _packsOpened++;
                CheckForecast();
                _lastPack = now;
                _packWait = now + 0.4f;
                return;
            }

            // There is a closed pack in hand: open it.
            Pickup held = _player._pickup;
            if (held != null && PlayerPickupController.IsCardBoxPickup(held))
            {
                _status = "opening a pack";
                if (!_player._pickupReachedHands) return;
                _player.OpenCardBox();
                _packWait = now + 0.8f;
                return;
            }

            // The packs already lying around come before buying new ones.
            bool menuOpen = _player._inputService._isUIModeActive;
            if (!_stopPacks && _loosePacks.Count > 0 && !menuOpen) { TakeLoosePack(now); return; }

            var shop = UnityObject.FindObjectOfType<ComputerUpgradeView>();
            if (shop != null && shop.gameObject.activeInHierarchy) { BuyPack(shop, now); return; }
            if (_stopPacks) { StopPacks("stopped by you"); return; }
            if (menuOpen) return;
            _status = "buying a pack";
            OpenShop();
            _packWait = now + 1f;
        }

        private void TakeLoosePack(float now)
        {
            JunkPickup pack = _loosePacks.Dequeue();
            if (!IsLoose(pack)) return;
            _status = "opening a pack";
            if (_player.Pick(pack, false)) { _packsFound++; _packWait = now + 0.6f; }
            else Plugin.Logger.LogWarning("Could not pick up a pack, skipped");
        }

        // Presses the shop's button, or closes the shop if there is a reason to stop.
        private void BuyPack(ComputerUpgradeView shop, float now)
        {
            int money = _player._parametersService.GetValue(ParameterType.Money);
            var button = shop._buyBoxButton;
            bool canPress = button != null && button.gameObject.activeInHierarchy && button.interactable;
            string stop = _stopPacks ? "stopped by you"
                : money - Plugin.Reserve.Value < shop.GetBoxPrice() ? "not enough money"
                : !canPress ? "packs not for sale yet: buy all upgrades first"
                : null;
            if (stop != null) { shop.HandleCloseButtonClicked(); StopPacks(stop); return; }

            shop.HandleBuyBoxButtonClicked();
            int left = _player._parametersService.GetValue(ParameterType.Money);
            if (left < money && _packsOpened % 10 == 0) Plugin.Logger.LogInfo("Pack bought for " + (money - left) + ", money left " + left);
            _detail = "Money: " + left;
            _packWait = now + 0.8f;
        }

        // The office door also restarts the piles once they are all done:
        // hide that signal while shopping, so nothing left on the ground is lost.
        private void OpenShop()
        {
            if (_office == null) { _computer.Interact(_player.Character); return; }
            var progress = AllServices.Get<JunkZonesProgressService>();
            bool pending = progress != null && progress._hasPendingZonesCompleteComics;
            if (pending) progress._hasPendingZonesCompleteComics = false;
            try { _office.Interact(_player.Character); }
            finally { if (pending) progress._hasPendingZonesCompleteComics = true; }
        }
    }
}
