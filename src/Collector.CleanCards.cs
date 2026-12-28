namespace KotamonAutopilot
{
    // F10: cleans the dirty cards and pieces the torn ones together, using the game's cleaning table.
    public partial class Collector
    {
        private CleanTable _table;
        private int _cleaned, _moneyBeforeCleaning;
        private float _cleanWait;
        private float _lastCleaned;     // when the last card was finished, to notice if it gets stuck
        private string _stopCleaningWhy;    // set when asked to stop: the current card is finished first
        private bool _lastCardTaken;        // asked to stop, and the current card has been taken
        private bool _checkMarkedCard;      // look at the marked card before going on: at the start and after each card
        private Action _afterCleaning;      // what to do once the table is closed (F7 and F8), or null

        private void StartCleaning()
        {
            StopCollecting();
            _player = UnityObject.FindObjectOfType<PlayerPickupController>();
            _table = UnityObject.FindObjectOfType<CleanTable>();
            if (_player == null || _table == null) { Plugin.Logger.LogWarning("Cleaning table not found"); return; }
            _cleaned = 0;
            _moneyBeforeCleaning = _player._parametersService.GetValue(ParameterType.Money);
            _cleanWait = 0f;
            _stopCleaningWhy = null;
            _lastCardTaken = false;
            _affordablePacks = CountAffordablePacks();
            _checkMarkedCard = true;
            StartWatchingCleaning();
            _afterCleaning = null;
            _lastCleaned = Time.unscaledTime;
            _detail = "";
            _status = "preparing the table";
            _wasInBackground = Application.runInBackground;
            Application.runInBackground = true;
            _cleaning = true;
            Plugin.Logger.LogInfo("Card cleaning started: " + CardsToClean());
        }

        // Asks to stop: the card on the table is finished first. Asking again stops at once.
        [HideFromIl2Cpp]
        private void AskToStopCleaning(string why, Action then)
        {
            _afterCleaning = then;
            if (_stopCleaningWhy != null) { StopCleaning(why); return; }
            _stopCleaningWhy = why;
        }

        // Stops now and always closes the table, or the player would be left unable to move.
        private void StopCleaning(string why)
        {
            if (!_cleaning) return;
            _cleaning = false;
            CloseTable();
            _commandResult = why + ", cards " + _cleaned;
            Application.runInBackground = _wasInBackground;
            string money = _player == null ? "?" : _player._parametersService.GetValue(ParameterType.Money).ToString();
            Plugin.Logger.LogInfo("Card cleaning finished (" + why + "): cards " + _cleaned + ", money " + _moneyBeforeCleaning + " -> " + money + (_player == null ? "" : ", " + CardsToClean()));
            Action then = _afterCleaning;
            _afterCleaning = null;
            then?.Invoke();
        }

        // The mod opens the table from any distance, without the game knowing that the player is using it:
        // the game's own exit key does nothing then, so the table has to be closed from here.
        private void CloseTable()
        {
            if (_table == null || !_table._isInteractionActive) return;
            try
            {
                // Opened by the player before pressing F10: the game must also leave its "at the table" state.
                var controller = UnityObject.FindObjectOfType<PlayerCollectionController>();
                if (controller != null && controller.CleanTable != null) controller.CloseCleanTable();
                // The game refuses to close it while a tutorial is open: in that case, force it.
                if (_table._isInteractionActive && !_table.InteractClose()) _table.Close();
            }
            catch (Exception e) { Plugin.Logger.LogError("Error while closing the table: " + e); }
        }

        // One step: opens the table, starts a card, waits for it, takes it, and so on until none are left.
        private void CleanTick(float now)
        {
            if (now < _cleanWait) return;
            _cleanWait = now + 0.3f;
            if (_table == null || _player == null) { StopCleaning("table no longer available"); return; }
            _detail = CardsToClean();
            if (now - _lastCleaned > 45f)
            {
                Plugin.Logger.LogError("Cleaning stuck: type=" + _table._type + " active=" + _table._activeType + " open=" + _table._isInteractionActive);
                StopCleaning("stuck");
                return;
            }

            // The game starts the next card by itself: close the table without waiting for it to be free.
            if (_lastCardTaken) { StopCleaning(_stopCleaningWhy); return; }
            if (_checkMarkedCard)
            {
                _checkMarkedCard = false;
                if (MarkedCardIsComing()) { StopCleaning("marked card in the next packs"); return; }
                if (IsMarkedCardCloser()) { StopCleaning("the marked card is closer"); return; }
            }

            if (!_table._isInteractionActive)
            {
                if (_stopCleaningWhy != null) { StopCleaning(_stopCleaningWhy); return; }
                _status = "opening the table";
                _table.InteractEnter(_player.Character);
                _cleanWait = now + 1.5f;
                return;
            }

            // A finished card is being shown: take it.
            var finished = FindOpenCardView();
            if (finished != null)
            {
                _status = "card ready";
                _cleaned++;
                _lastCleaned = now;
                finished.HandleTakePressed();
                _lastCardTaken = _stopCleaningWhy != null;
                _checkMarkedCard = true;
                _cleanWait = now + 1f;
                return;
            }

            // What the table is doing now.
            if (_table._type == ECleanTableType.CleanCard) { CleanCard(now); return; }
            if (_table._type == ECleanTableType.ConnectParts) { ConnectParts(now); return; }
            if (_table._type != ECleanTableType.None) return;

            // The table is free: stop here if asked to, otherwise start the next card.
            if (_stopCleaningWhy != null) { StopCleaning(_stopCleaningWhy); return; }
            if (_table._cleanCard.CanStartActivity()) { _table.Clean(); _cleanWait = now + 0.8f; return; }
            if (_table._connectParts.CanStartActivity()) { _table.Connect(); _cleanWait = now + 0.8f; return; }
            StopCleaning("nothing left to clean");
        }

        private string CardsToClean()
        {
            var parameters = _player._parametersService;
            return "To clean: " + parameters.GetValue(ParameterType.DirtyCardsCount) + "   Parts: " + parameters.GetValue(ParameterType.DirtyPartsCount);
        }

        // Presses the game's automatic cleaning button, setting its price to zero just for that moment.
        private void CleanCard(float now)
        {
            _status = "cleaning a card";
            if (!_table._cleanCard.CanAutoClean) return;
            if (!LoadConfig()) { StopCleaning("configuration not found"); return; }
            var settings = _config.CleanTable;
            int price = settings._autoCleanPrice;
            settings._autoCleanPrice = 0;
            try { _table.AutoClean(); }
            finally { settings._autoCleanPrice = price; }
            _cleanWait = now + 1f;
        }

        // Puts the pieces of a torn card together by itself, skipping the paid button.
        private void ConnectParts(float now)
        {
            _status = "piecing a card together";
            var parts = _table._connectParts._activeParts;
            if (parts == null || parts._isAutoConnecting) return;
            _table._connectParts.AutoConnect(0.6f);
            _cleanWait = now + 1f;
        }
    }
}
