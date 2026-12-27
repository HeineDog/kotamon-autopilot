namespace KotamonAutopilot
{
    // F10: cleans the dirty cards and pieces the torn ones together, using the game's cleaning table.
    public partial class Collector
    {
        private CleanTable _table;
        private int _cleaned, _moneyBeforeCleaning;
        private float _cleanWait;
        private float _lastCleaned;     // when the last card was finished, to notice if it gets stuck

        private void StartCleaning()
        {
            StopCollecting();
            _player = UnityObject.FindObjectOfType<PlayerPickupController>();
            _table = UnityObject.FindObjectOfType<CleanTable>();
            if (_player == null || _table == null) { Plugin.Logger.LogWarning("Cleaning table not found"); return; }
            _cleaned = 0;
            _moneyBeforeCleaning = _player._parametersService.GetValue(ParameterType.Money);
            _cleanWait = 0f;
            _lastCleaned = Time.unscaledTime;
            _detail = "";
            _status = "preparing the table";
            _wasInBackground = Application.runInBackground;
            Application.runInBackground = true;
            _cleaning = true;
            Plugin.Logger.LogInfo("Card cleaning started");
        }

        private void StopCleaning(string why)
        {
            if (!_cleaning) return;
            _cleaning = false;
            _commandResult = why + ", cards " + _cleaned;
            Application.runInBackground = _wasInBackground;
            string money = _player == null ? "?" : _player._parametersService.GetValue(ParameterType.Money).ToString();
            Plugin.Logger.LogInfo("Card cleaning finished (" + why + "): cards " + _cleaned + ", money " + _moneyBeforeCleaning + " -> " + money);
        }

        // One step: opens the table, starts a card, waits for it, takes it, and so on until none are left.
        private void CleanTick(float now)
        {
            if (now < _cleanWait) return;
            _cleanWait = now + 0.3f;
            if (_table == null || _player == null) { StopCleaning("table no longer available"); return; }
            var parameters = _player._parametersService;
            _detail = "to clean " + parameters.GetValue(ParameterType.DirtyCardsCount) + ", parts " + parameters.GetValue(ParameterType.DirtyPartsCount);
            if (now - _lastCleaned > 45f)
            {
                Plugin.Logger.LogError("Cleaning stuck: type=" + _table._type + " active=" + _table._activeType + " open=" + _table._isInteractionActive);
                StopCleaning("stuck");
                return;
            }

            if (!_table._isInteractionActive)
            {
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
                _cleanWait = now + 1f;
                return;
            }

            // What the table is doing now.
            if (_table._type == ECleanTableType.CleanCard) { CleanCard(now); return; }
            if (_table._type == ECleanTableType.ConnectParts) { ConnectParts(now); return; }
            if (_table._type != ECleanTableType.None) return;

            // The table is free: start the next card.
            if (_table._cleanCard.CanStartActivity()) { _table.Clean(); _cleanWait = now + 0.8f; return; }
            if (_table._connectParts.CanStartActivity()) { _table.Connect(); _cleanWait = now + 0.8f; return; }
            _table.InteractClose();
            StopCleaning("nothing left to clean");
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
