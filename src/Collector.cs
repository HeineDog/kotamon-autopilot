namespace KotamonAutopilot
{
    // The heart of the mod: a component that Unity calls on every frame.
    //
    // The class is split into several files, one per topic:
    //   Collector.cs               keys, main loop, state shared by all the files
    //   Collector.Trash.cs         finding the trash within reach
    //   Collector.Autopilot.cs     what the autopilot does before collecting: bag, beer, energy
    //   Collector.Throwing.cs      throwing full bags into the compactor from the best distance
    //   Collector.Piles.cs         moving through the piles, opening and restarting them
    //   Collector.Items.cs         picking up cards and taking rare items to the garage
    //   Collector.Movement.cs      teleporting and turning the view
    //   Collector.CleanCards.cs    F10
    //   Collector.UpgradeCards.cs  F11
    //   Collector.CardPacks.cs     F6
    //   Collector.SellCards.cs     F4
    //   Collector.Forecast.cs      F9 on an album card: packs until it comes out
    //   Collector.BestUpgrade.cs   the best swaps and when to stop cleaning, for the marked card
    //   Collector.SaleAdvice.cs    which duplicates to sell, for the marked card
    //   Collector.Commands.cs      commands read from a file
    //   Collector.MissingTypes.cs  list of the types still below the target
    //   Collector.Panels.cs        on-screen panels and language
    //
    // Things to know when reading the code:
    // - Nothing here blocks: each job does one small step per frame, then sets a time ("wait until")
    //   before which it does nothing. All times come from Time.unscaledTime, in seconds.
    // - Names like _player._activeBag, with an underscore after the dot, are the game's private fields.
    // - Two C# objects can stand for the same game object: compare them by Pointer, never with ==.
    // - [HideFromIl2Cpp] marks methods that use types unknown to the game, so they are not registered with it.
    public partial class Collector : MonoBehaviour
    {
        // Required by Il2CppInterop to create the component.
        public Collector(IntPtr ptr) : base(ptr) { }

        private readonly Hotkey _sellKey = new Hotkey(Hotkey.F4);
        private readonly Hotkey _helpKey = new Hotkey(Hotkey.F5);
        private readonly Hotkey _packsKey = new Hotkey(Hotkey.F6);
        private readonly Hotkey _collectKey = new Hotkey(Hotkey.F7);
        private readonly Hotkey _autopilotKey = new Hotkey(Hotkey.F8);
        private readonly Hotkey _garageKey = new Hotkey(Hotkey.F9);
        private readonly Hotkey _cleanKey = new Hotkey(Hotkey.F10);
        private readonly Hotkey _upgradeKey = new Hotkey(Hotkey.F11);

        // What is running. _collecting is also true while the autopilot is on;
        // cleaning, upgrading and card packs instead turn both of them off.
        private bool _collecting, _autopilot, _cleaning, _upgrading, _buyingPacks;

        // The game's objects, looked up once a save is loaded.
        private PlayerPickupController _player;     // hands, bag and picking up
        private PlayerRaycastController _raycast;   // the player's camera and the trash layers
        private AchievementsService _achievements;
        private GameConfig _config;
        private float _nextFind;

        // Shown on the panel: what is being done, and the last result.
        private string _status = "", _detail = "";
        private string _loggedStatus = "";

        private int _taken;             // items collected since the game started
        private int _errors;            // errors in a row: too many turn the mod off
        private float _lastPick;
        private bool _wasInBackground;  // the game's own "run in background" setting, restored at the end

        // Called by Unity on every frame.
        public void Update()
        {
            float now = Time.unscaledTime;
            FollowLanguage(now);
            FollowMarkedCard(now);
            if (Plugin.CommandFile.Value)
            {
                try { RunCommands(now); }
                catch (Exception e) { Plugin.Logger.LogError("Error in a command: " + e); FinishCommand("error"); }
            }

            // Read every key on every frame, or a press could be noticed late.
            bool help = _helpKey.Pressed(), packs = _packsKey.Pressed(), collect = _collectKey.Pressed(), autopilot = _autopilotKey.Pressed();
            bool garage = _garageKey.Pressed(), clean = _cleanKey.Pressed(), upgrade = _upgradeKey.Pressed(), sell = _sellKey.Pressed();
            if (!Application.isFocused)
            {
                // The keys are meant for another window, but the jobs already running carry on.
                help = packs = collect = autopilot = garage = clean = upgrade = sell = false;
                if (!_autopilot && !_cleaning && !_upgrading && !_buyingPacks && !_selling) return;
            }

            if (help) Plugin.ShowHelp.Value = !Plugin.ShowHelp.Value;

            // One job at a time: while one of these runs, the rest is skipped.
            if (_buyingPacks)
            {
                if (packs || collect || autopilot) { _stopPacks = true; _status = "opening a pack"; }
                try { PackTick(now); }
                catch (Exception e) { Plugin.Logger.LogError(e); StopPacks("error"); }
                return;
            }
            if (_selling)
            {
                if (sell) { StopSelling("stopped by you"); return; }
                try { SellTick(); }
                catch (Exception e) { Plugin.Logger.LogError(e); StopSelling("error"); }
                return;
            }
            if (sell && !_cleaning && !_upgrading) { AskOrStartSelling(now); return; }
            if (packs && !_cleaning && !_upgrading) { AskOrStartPacks(now); return; }

            if (upgrade && !_cleaning) { if (_upgrading) StopUpgrade("stopped by you"); else StartUpgrade(); }
            if (_upgrading)
            {
                try { UpgradeTick(now); }
                catch (Exception e) { Plugin.Logger.LogError(e); StopUpgrade("error"); }
                return;
            }

            if (clean) { if (_cleaning) AskToStopCleaning("stopped by you", null); else StartCleaning(); }
            if (_cleaning)
            {
                // F7 and F8 stop the cleaning; their own job starts once the table is closed.
                if (autopilot) AskToStopCleaning("stopped by you", () => SetAutopilot(true));
                else if (collect) AskToStopCleaning("stopped by you", ToggleCollecting);
                if (!_cleaning) return;
                try { CleanTick(now); }
                catch (Exception e) { Plugin.Logger.LogError(e); StopCleaning("error"); }
                return;
            }

            if (garage)
            {
                try { if (!MarkAlbumCard()) MarkGarage(); }
                catch (Exception e) { Plugin.Logger.LogError("Could not mark: " + e); }
            }
            if (autopilot) SetAutopilot(!_autopilot);
            if (collect)
            {
                if (_autopilot) SetAutopilot(false);
                else ToggleCollecting();
            }
            if (_collecting) CollectSafely(now);
        }

        private void ToggleCollecting()
        {
            _collecting = !_collecting;
            _errors = 0;
            _queue.Clear();
            Plugin.Logger.LogInfo(_collecting ? "Collecting on" : "Collecting off, items " + _taken);
        }

        // Turns off collecting and the autopilot, before another job starts.
        private void StopCollecting()
        {
            SetAutopilot(false);
            _collecting = false;
        }

        // Runs one step; an error is forgiven, five in a row turn everything off.
        private void CollectSafely(float now)
        {
            try
            {
                CollectTick(now);
                if (_status == _loggedStatus) return;
                _loggedStatus = _status;
                Plugin.Logger.LogInfo("Status: " + _status);
            }
            catch (Exception e)
            {
                Plugin.Logger.LogError(e);
                _queue.Clear();
                if (++_errors < 5) return;
                StopCollecting();
                Plugin.Logger.LogError("Too many errors: collecting off");
            }
        }

        // One step of collecting: checks that it is possible, then takes a single item.
        private void CollectTick(float now)
        {
            if (!FindGameObjects(now)) return;

            var input = _player._inputService;
            var parameters = _player._parametersService;
            if (input == null || parameters == null || Time.timeScale == 0f) return;

            // A rare item in hand comes first, even with its preview open.
            if (_autopilot && _carryStep != CarryStep.None) { CarryTick(now); return; }
            if (!input.CanInput || input._isUIModeActive) { _status = "paused (menu)"; return; }
            if (_autopilot && AutopilotTick(now)) return;

            // The autopilot has already solved these; without it, the player has to.
            if (!_player.CanCollectCommonJunk()) { _status = "hold a bag"; return; }
            var bag = _player._activeBag;
            if (bag != null && !bag.HaveSpace) { _status = "BAG FULL"; return; }
            if (parameters.GetValue(ParameterType.Energy) <= 0) { _status = "OUT OF ENERGY"; return; }
            if (!_player.CanStartCommonPickup()) return;

            SessionSave save = AchievementsService.GetSave();
            if (save == null || save.galleryPickupCounts == null) { _status = "save not ready"; return; }
            if (_autopilot) RefreshMissing(save, now);

            if (_queue.Count == 0)
            {
                if (now < _nextScan) return;
                _nextScan = now + 0.15f;
                ScanAround(save);
                if (_queue.Count == 0)
                {
                    if (_autopilot) MoveToTrash(now); else _status = "nothing to collect here";
                    return;
                }
            }
            TakeNext(save, now);
        }

        // Returns true when the player exists, which means that a save is loaded.
        private bool FindGameObjects(float now)
        {
            if (_player != null && _raycast != null && _achievements != null) return true;
            _status = "waiting for a game";
            if (now < _nextFind) return false;
            _nextFind = now + 2f;       // searching the whole scene is slow
            _player = UnityObject.FindObjectOfType<PlayerPickupController>();
            _raycast = UnityObject.FindObjectOfType<PlayerRaycastController>();
            _achievements = UnityObject.FindObjectOfType<AchievementsService>();
            return false;
        }

        // Takes the first item of the queue.
        private void TakeNext(SessionSave save, float now)
        {
            JunkPickup item = _queue[0];
            _queue.RemoveAt(0);
            // It may have been taken or moved since the scan.
            if (!IsCommonTrash(item) || DistanceTo(item) > Plugin.Radius.Value + 1f) return;

            PickupData data = item.Data;
            int before = CollectedSoFar(save, data);
            if (!_player.Pick(item, true)) return;
            _taken++;
            _lastPick = now;
            _errors = 0;
            _status = "working";
            // Once the target is reached, only the count matters.
            _detail = GameName(data) + ": " + before + (before < Plugin.Target.Value ? " / " + Plugin.Target.Value : "");
            if (_taken <= 10 || _taken % 100 == 0) Plugin.Logger.LogInfo("Taken #" + _taken + " " + data.name + ": " + before + " / " + Plugin.Target.Value);
        }

        // The game's settings: prices, throw bonuses, excluded items. False if they are not loaded yet.
        private bool LoadConfig()
        {
            if (_config != null) return true;
            foreach (var config in Resources.FindObjectsOfTypeAll<GameConfig>())
                if (config != null && config.CleanTable != null) { _config = config; return true; }
            return false;
        }

        // The game's screen that shows a card or a rare item, or null if it is not open.
        private static ShowingCardView FindOpenCardView()
        {
            var view = UnityObject.FindObjectOfType<ShowingCardView>();
            return view != null && view.gameObject.activeInHierarchy ? view : null;
        }
    }
}
