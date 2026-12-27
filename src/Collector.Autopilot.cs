namespace KotamonAutopilot
{
    // The autopilot (F8). Before each collecting step it makes sure that there is a bag with room and some energy.
    // The order of its work is: full bag, beer, energy, trash, cards, rare items, next pile, restart of the piles.
    public partial class Collector
    {
        private float _wait;            // the autopilot does nothing before this time
        private Vector3 _home;          // where it was turned on: used after falling off the map

        // Full bag.
        private TrashCan _compactor;
        private int _handInTries;
        private bool _facingCompactor;

        // Missing bag.
        private float _noBagSince = -1f;
        private int _bagTries;

        // Beer.
        private Vending _vending;
        private float _nextShopping;

        // Totals for the panel.
        private int _bags, _beers, _cards, _rares, _pilesOpened, _throwBonus;

        private void SetAutopilot(bool on)
        {
            if (on == _autopilot) return;
            _autopilot = on;
            _collecting = on;

            // Always start from scratch: the player may have changed anything in the meantime.
            _errors = _handInTries = _moveTries = 0;
            _wait = _nextTrashMap = 0f;
            _noBagSince = -1f;
            _moveTarget = IntPtr.Zero;
            _carryStep = CarryStep.None;
            _carried = null;
            _openTries = _restarts = 0;
            _nextPileReport = _nextLockSearch = _nextShopping = 0f;
            _throwStep = ThrowStep.None;
            _thrownBag = null;
            ForgetFailedThrows();
            ClearMissing();
            ClearTrashMap();
            _queue.Clear();

            if (on)
            {
                _wasInBackground = Application.runInBackground;
                Application.runInBackground = true;
                _home = _player != null && _raycast != null ? PlayerPosition() : Vector3.zero;
            }
            else Application.runInBackground = _wasInBackground;

            Plugin.Logger.LogInfo(on ? "Autopilot on" : "Autopilot off: items " + _taken + ", bags " + _bags + ", beers " + _beers
                + ", cards " + _cards + ", rares " + _rares + ", piles " + _pilesOpened);
        }

        // Turns the autopilot off because of a problem that it can't solve.
        private void GiveUp(string problem)
        {
            Plugin.Logger.LogError(problem + ": autopilot off");
            SetAutopilot(false);
        }

        // Returns true if the autopilot is busy and nothing should be collected this frame.
        private bool AutopilotTick(float now)
        {
            if (!FindMotor()) { _status = "character not found"; return true; }
            if (_home == Vector3.zero) _home = PlayerPosition();
            if (PlayerPosition().y < _home.y - 15f)
            {
                Plugin.Logger.LogWarning("Fell off the map: back to the start");
                Teleport(_home);
                _wait = now + 1f;
                return true;
            }
            if (now < _wait) return true;

            if (_throwStep != ThrowStep.None)
            {
                try { ThrowTick(now); }
                catch (Exception e) { Plugin.Logger.LogError("Error while throwing: " + e); TakeBagBack(now); }
                return true;
            }

            if (!_player.CanCollectCommonJunk()) { WaitForBag(now); return true; }
            _noBagSince = -1f;
            _bagTries = 0;

            var bag = _player._activeBag;
            if (bag != null && !bag.HaveSpace) { EmptyBag(now); return true; }
            _handInTries = 0;
            _facingCompactor = false;

            return BuyBeer(now) || RestoreEnergy(now);
        }

        // ---------- Bag ----------

        // There is no bag in hand while drinking or just after emptying it.
        // If it doesn't come back within 3 seconds, asks the game for it.
        private void WaitForBag(float now)
        {
            _status = "waiting for the bag";
            if (_noBagSince < 0f) _noBagSince = now;
            if (now - _noBagSince <= 3f || _player._cantDrink) return;
            _noBagSince = now;
            GetBagBack();
        }

        // The bag can stay put away, for example after using the cleaning table.
        private void GetBagBack()
        {
            Pickup held = _player._pickup;
            BagPickup bag = _player._activeBag;
            _bagTries++;
            if (_bagTries <= 6)
                Plugin.Logger.LogInfo("No bag in hand, attempt " + _bagTries
                    + ": holding " + (held == null ? "nothing" : held.name + (held.gameObject.activeInHierarchy ? "" : " (hidden)"))
                    + ", bag " + (bag == null ? "none" : bag.gameObject.activeInHierarchy ? "visible" : "hidden")
                    + ", in hand " + _player._pickupReachedHands);

            if (held == null) { _player.EnsureBagInHands(); return; }
            bool holdsBag = bag != null && held.Pointer == bag.Pointer;
            // Something else is held: never drop it, it could be a rare item.
            if (!holdsBag) { _status = "check what you're holding"; return; }
            // The gentle way on odd attempts, the forceful one on even attempts.
            if (_bagTries % 2 == 1) { bag.Show(); return; }
            _player.SetPickup(null);
            _player.EnsureBagInHands();
        }

        // Throws the full bag from the best spot, or hands it in if throwing is off or impossible.
        private void EmptyBag(float now)
        {
            _status = "dumping the bag";
            if (now - _lastPick < 1.5f) return;      // let the last items reach the bag
            if (_handInTries >= 4) { GiveUp("The compactor won't take the bag"); return; }
            if (_compactor == null || !_compactor.gameObject.activeInHierarchy) _compactor = UnityObject.FindObjectOfType<TrashCan>();
            if (_compactor == null) { GiveUp("Compactor not found"); return; }

            if (_throwingOff && now >= _retryThrowing) ForgetFailedThrows();
            if (Plugin.ThrowBags.Value && !_throwingOff && StartThrow(now)) return;
            HandInBag(now);
        }

        // One step per call: go near the compactor, face it, hand the bag in.
        private void HandInBag(float now)
        {
            Vector3 compactor = _compactor.transform.position;
            Vector3 side = PlayerPosition() - compactor;
            side.y = 0f;
            if (side.magnitude > 5f)
            {
                Teleport(GroundAt(compactor + side.normalized * 3f, compactor.y));
                _wait = now + 0.7f;
                return;
            }
            if (!_facingCompactor)
            {
                _facingCompactor = true;
                Transform entry = _compactor._bagEntryPoint;
                Vector3 target = entry != null ? entry.position : compactor + Vector3.up;
                TurnView(target - PlayerPosition(), 0.35f);
                _wait = now + 0.5f;
                return;
            }
            _facingCompactor = false;
            _handInTries++;
            _bags++;
            _compactor.DestroyInteract(_player.Cast<IPickupControllerCC>());
            Plugin.Logger.LogInfo("Bag handed in #" + _bags + " (attempt " + _handInTries + ")");
            _wait = now + 3f;
        }

        // ---------- Energy and beer ----------

        // Drinks a beer when the energy runs out. Returns true while there is no energy.
        private bool RestoreEnergy(float now)
        {
            var parameters = _player._parametersService;
            if (parameters.GetValue(ParameterType.Energy) > 0) return false;
            if (_player._cantDrink) { _status = "drinking"; return true; }
            if (parameters.GetValue(ParameterType.EnergyBottle) <= 0)
            {
                _status = "OUT OF BEER: waiting for energy";
                _wait = now + 5f;
                return true;
            }
            _status = "drinking a beer";
            _beers++;
            _player.DrinkEnergy();
            Plugin.Logger.LogInfo("Beer #" + _beers + ", left " + parameters.GetValue(ParameterType.EnergyBottle));
            _wait = now + 2.5f;
            return true;
        }

        // When the stock is empty, refills it in one go at the vending machine's price.
        // Returns true if it has bought something.
        private bool BuyBeer(float now)
        {
            var parameters = _player._parametersService;
            int before = parameters.GetValue(ParameterType.EnergyBottle);
            if (before > 0 || now < _nextShopping) return false;
            if (_vending == null) _vending = UnityObject.FindObjectOfType<Vending>();
            if (_vending == null) return PauseShopping(now, "vending machine not found");

            float cost = _vending.GetCost();
            int money = parameters.GetValue(ParameterType.Money);
            int count = parameters.GetUpgradeValueInt(ParameterType.StockLevel) - before;
            if (cost > 0f) count = Math.Min(count, (int)Math.Floor((money - Plugin.Reserve.Value) / cost));
            if (count <= 0) return PauseShopping(now, "not enough money");

            _status = "buying beer";
            // The game also keeps the strength of each beer in stock: update it only if it matches the stock.
            var strengths = _player._storedDrinkLevels;
            bool listMatches = strengths != null && strengths.Count == before;
            int strength = parameters.GetValue(ParameterType.DrinkLevel);
            parameters.SumParameter(ParameterType.Money, -cost * count);
            parameters.SumParameter(ParameterType.EnergyBottle, count);
            if (listMatches) for (int i = 0; i < count; i++) strengths.Add(strength);

            int after = parameters.GetValue(ParameterType.EnergyBottle);
            Plugin.Logger.LogInfo("Bought " + count + " beers at " + cost + " each: stock " + before + " -> " + after
                + ", money " + money + " -> " + parameters.GetValue(ParameterType.Money));
            if (after <= before) return PauseShopping(now, "the stock doesn't go up");
            _wait = now + 0.3f;
            return true;
        }

        private bool PauseShopping(float now, string why)
        {
            Plugin.Logger.LogWarning("Beer buying paused for 5 minutes: " + why);
            _nextShopping = now + 300f;
            return false;
        }
    }
}
