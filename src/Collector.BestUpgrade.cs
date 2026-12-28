namespace KotamonAutopilot
{
    // With a marked card, F11 looks for the swaps that bring it closest in the next packs, and makes only those;
    // F10 stops as soon as a cleaned card brings it closer than it was at the start, upgrades included.
    //
    // The game first rolls a rarity and then picks among the cards of that rarity only, where the copies owned count.
    // So only the cards as rare as the marked one matter: the others can all be upgraded freely, and the packs
    // without a card of that rarity can be skipped. This makes it possible to try thousands of combinations.
    public partial class Collector
    {
        private const long PlanWorkPerFrame = 12;       // milliseconds
        private const long MaxPlanWork = 30000;         // after this, the best combination found so far is used
        private const int NotFound = MaxForecastPacks + 1;
        private const int UsualPacks = 110;             // between two copies of a Legendary card, until it is measured

        // What is needed to work out how far the marked card is, for any number of copies of the cards as rare as it.
        private class Outlook
        {
            public SessionSave Save;
            public int Card, Points;
            public bool NeedsFoil;                      // otherwise only the next copy counts
            public readonly List<int> Rivals = new List<int>();         // the cards of the same rarity, itself included
            public readonly List<int> Copies = new List<int>();         // how many copies of each are owned
            public readonly List<int> Packs = new List<int>();          // the coming packs that contain one of them
            public int Score;                           // now: packs to the Foil * 1000 + packs to the next copy
        }

        // The search for the best swaps.
        private Outlook _plan;
        private List<int[]> _planOptions;               // for each rival, the numbers of swaps worth trying
        private int[] _planChoice, _planBest;           // positions in the options
        private int _planScore, _planTried;
        private bool _planning, _planComplete;
        private readonly System.Diagnostics.Stopwatch _planClock = new System.Diagnostics.Stopwatch();
        private readonly Dictionary<int, int> _swapsAllowed = new Dictionary<int, int>();   // by card; the others have no limit

        private static string ScoreText(int score)
        {
            int foil = score / 1000, copy = score % 1000;
            return "copy " + (copy == NotFound ? "-" : copy.ToString()) + (foil == 0 ? "" : ", Foil " + (foil == NotFound ? "-" : foil.ToString()));
        }

        // How good a score is: the packs to the Foil. When that is far away, the next copy matters more: the sequence
        // can still be changed after it, so the Foil is expected about one usual wait later.
        private int PacksExpected(int score)
        {
            int foil = score / 1000, copy = score % 1000;
            if (foil == 0) return copy;
            return Mathf.Min(foil, copy + (_averagePacks > 0 ? _averagePacks : UsualPacks));
        }

        // Opens the coming packs once, in full, and notes which ones matter. Null without a marked card.
        [HideFromIl2Cpp]
        private Outlook NewOutlook()
        {
            SessionSave save = Plugin.Card.Value == 0 || _forecastBroken ? null : SaveForForecast();
            PickupData marked = save == null ? null : _config.CardsSettings.GetCardData(Plugin.Card.Value);
            if (marked == null || marked._cardData == null) return null;

            var outlook = new Outlook();
            outlook.Save = save;
            outlook.Card = Plugin.Card.Value;
            outlook.NeedsFoil = save.foilCardIds == null || !save.foilCardIds.Contains(outlook.Card);
            foreach (PickupData card in _config.CardsSettings.Cards)
                if (card != null && card._cardData != null && card._cardData.SetType != ESetType.Limit && card._cardData.Rarity == marked._cardData.Rarity)
                    outlook.Rivals.Add(card.Id);
            CountRivals(outlook);

            PackRun run = NewRun(save, outlook.Card, false, MaxForecastPacks, outlook.NeedsFoil);
            while (!run.Done)
            {
                for (int i = 0; i < run.Pack.cards.Count; i++)
                    if (outlook.Rivals.Contains(run.Pack.cards[i].Id)) { outlook.Packs.Add(run.Opened + 1); break; }
                OpenNext(run);
            }
            int foil = run.Foil == 0 ? NotFound : run.Foil, copy = run.NextCopy == 0 ? NotFound : run.NextCopy;
            outlook.Score = (outlook.NeedsFoil ? foil * 1000 : 0) + copy;

            // The quick way must agree with the full one, or nothing based on it can be trusted.
            int quick = ScoreOf(outlook, outlook.Copies, MaxForecastPacks);
            if (quick != outlook.Score) throw new Exception("the quick forecast disagrees: " + ScoreText(quick) + " instead of " + ScoreText(outlook.Score));
            return outlook;
        }

        [HideFromIl2Cpp]
        private void CountRivals(Outlook outlook)
        {
            var owned = _cardAlbum._cardInfos;
            outlook.Copies.Clear();
            foreach (int id in outlook.Rivals) outlook.Copies.Add(CopiesOf(owned, id));
            outlook.Points = PointsOf(owned, outlook.Card);
        }

        // A save with only what the roll looks at for this rarity, and the entries that hold the copies of each rival.
        [HideFromIl2Cpp]
        private SessionSave SmallSave(Outlook outlook, IList<int> copies, out CardInfo[] rivals)
        {
            var copy = new SessionSave();
            copy.version = outlook.Save.version;
            copy.cardBoxRewardSessionId = outlook.Save.cardBoxRewardSessionId;
            var dropped = outlook.Save.droppedLimitedCardIds;
            if (dropped != null) for (int i = 0; i < dropped.Count; i++) copy.droppedLimitedCardIds.Add(dropped[i]);
            // The limited cards already owned can't come out again: the roll needs to know them.
            var owned = _cardAlbum._cardInfos;
            for (int i = 0; i < owned.Count; i++) if (owned[i].Set == ESetType.Limit) copy.cards.Add(CopyOf(owned[i]));
            rivals = new CardInfo[outlook.Rivals.Count];
            for (int i = 0; i < rivals.Length; i++)
            {
                rivals[i] = new CardInfo();
                rivals[i].Id = outlook.Rivals[i];
                rivals[i].Count = copies[i];
                copy.cards.Add(rivals[i]);
            }
            return copy;
        }

        // For the "forecast" command: for each of the next packs of this rarity, whether any number of copies could make
        // it contain the marked card, and the combination closest to the copies owned now.
        private void LogRivalPacks()
        {
            const int MapPacks = 14, Tries = 3000;
            Outlook outlook = NewOutlook();
            if (outlook == null) return;
            string all = "";
            foreach (int number in outlook.Packs) all += " " + number;
            Plugin.Logger.LogInfo("Coming packs with a card as rare as the marked one:" + all);
            for (int i = 0; i < outlook.Rivals.Count; i++) Plugin.Logger.LogInfo("Rival " + i + ": " + DescribeCard(outlook.Rivals[i]) + ", copies " + outlook.Copies[i]);

            // One number of copies for each row of the odds table.
            var rows = _config.CardsSettings._cardDemotions;
            var samples = new List<int> { 1 };
            for (int i = 0; i + 1 < rows.Length; i++) samples.Add(rows[i].Count);
            var random = new System.Random(1);
            for (int p = 0; p < outlook.Packs.Count && p < MapPacks; p++)
            {
                int number = outlook.Packs[p], sequence = outlook.Save.cardBoxRewards.sequence + number - 1, hits = 0, closest = int.MaxValue;
                string best = "";
                var seen = new Dictionary<int, int>();
                for (int attempt = 0; attempt < Tries; attempt++)
                {
                    // Start from the copies owned now and change more and more of them.
                    var copies = outlook.Copies.ToArray();
                    int changes = attempt == 0 ? 0 : 1 + attempt * copies.Length / Tries;
                    for (int c = 0; c < changes; c++) copies[random.Next(copies.Length)] = samples[random.Next(samples.Count)];
                    CardInfo[] rivals;
                    var pack = CardBoxRewards.CreateNext(SmallSave(outlook, copies, out rivals), _config, sequence);
                    int found = -1;
                    for (int i = 0; i < pack.cards.Count; i++) if (outlook.Rivals.Contains(pack.cards[i].Id)) found = outlook.Rivals.IndexOf(pack.cards[i].Id);
                    int count;
                    seen.TryGetValue(found, out count);
                    seen[found] = count + 1;
                    if (found < 0 || outlook.Rivals[found] != outlook.Card) continue;
                    hits++;
                    int distance = 0;
                    string text = "";
                    for (int i = 0; i < copies.Length; i++)
                        if (copies[i] != outlook.Copies[i]) { distance++; text += " " + i + ":" + outlook.Copies[i] + "->" + copies[i]; }
                    if (distance < closest) { closest = distance; best = text; }
                }
                string cards = "";
                foreach (var pair in seen) cards += " " + pair.Key + "=" + pair.Value;
                Plugin.Logger.LogInfo("Pack " + number + ": marked card in " + hits + " of " + Tries + ", closest" + (hits == 0 ? " none" : best == "" ? " as it is" : best) + " | rivals seen" + cards);
            }
        }

        // The score with these copies, looking no further than the last pack given.
        [HideFromIl2Cpp]
        private int ScoreOf(Outlook outlook, IList<int> copies, int lastPack)
        {
            CardInfo[] rivals;
            SessionSave copy = SmallSave(outlook, copies, out rivals);

            int points = outlook.Points, nextCopy = NotFound, foil = NotFound;
            foreach (int number in outlook.Packs)
            {
                if (number > lastPack) break;
                var next = outlook.Save.cardBoxRewards;
                var pack = number == 1 ? next : CardBoxRewards.CreateNext(copy, _config, next.sequence + number - 1);
                for (int i = 0; i < pack.cards.Count; i++)
                {
                    CardInfo card = pack.cards[i];
                    int rival = outlook.Rivals.IndexOf(card.Id);
                    if (rival < 0) continue;
                    rivals[rival].Count++;
                    if (card.Id != outlook.Card) continue;
                    if (nextCopy == NotFound) nextCopy = number;
                    int worth = 1;
                    for (int q = 0; q < (int)card.Quality; q++) worth *= CopiesPerSwap;
                    points += worth;
                }
                if (nextCopy != NotFound && foil == NotFound && points >= FoilPoints) foil = number;
                if (nextCopy != NotFound && (foil != NotFound || !outlook.NeedsFoil)) break;
            }
            return (outlook.NeedsFoil ? foil * 1000 : 0) + nextCopy;
        }

        // --- Upgrading ---

        // Prepares the search. Without a marked card, or if it already has enough points, everything is upgraded.
        private void StartPlan()
        {
            _planning = false;
            _planComplete = true;
            _swapsAllowed.Clear();
            ForgetSales();
            _plan = NewOutlook();
            if (_plan == null || _plan.NeedsFoil && _plan.Points >= FoilPoints) { _plan = null; return; }

            _planOptions = new List<int[]>();
            string text = "";
            for (int i = 0; i < _plan.Rivals.Count; i++)
            {
                _planOptions.Add(SwapOptions(_plan.Rivals[i], _plan.Copies[i]));
                text += " " + _plan.Copies[i] + (_planOptions[i].Length > 1 ? "(" + (_planOptions[i].Length - 1) + " swaps)" : "");
            }
            Plugin.Logger.LogInfo("Copies of the cards as rare as the marked one:" + text);
            _planChoice = new int[_planOptions.Count];
            _planBest = new int[_planOptions.Count];
            _planScore = _plan.Score;       // with no swaps at all
            _planTried = 1;
            _planClock.Reset();
            _planning = true;
        }

        // The numbers of swaps that can make a difference for a card. Each swap leaves two copies less.
        // Above a certain number of copies the odds never change again, so those swaps are all the same;
        // below it every copy counts: if not for the odds now, for how soon they change in the packs to come.
        [HideFromIl2Cpp]
        private int[] SwapOptions(int id, int copies)
        {
            var byQuality = new int[(int)EQualityType.Foil + 1];
            var owned = _cardAlbum._cardInfos;
            for (int i = 0; i < owned.Count; i++) if (owned[i].Id == id) byQuality[(int)owned[i].Quality] += owned[i].Count;
            int most = 0;
            for (int q = 0; q < (int)EQualityType.Foil; q++)
            {
                int swaps = byQuality[q] / CopiesPerSwap;
                most += swaps;
                byQuality[q + 1] += swaps;
            }

            var options = new List<int> { 0 };
            for (int swaps = 1; swaps <= most; swaps++)
                if (copies - swaps * (CopiesPerSwap - 1) < LastOddsChange()) options.Add(swaps);
            return options.ToArray();
        }

        // The number of copies from which the odds stay the same. The table's last row only stands for "any number".
        private int LastOddsChange()
        {
            var rows = _config.CardsSettings._cardDemotions;
            return rows.Length < 2 ? 0 : rows[rows.Length - 2].Count;
        }

        // Tries the combinations one after the other, a few on every frame. Returns true when it has finished.
        private bool PlanTick()
        {
            var frame = System.Diagnostics.Stopwatch.StartNew();
            _planClock.Start();
            while (frame.ElapsedMilliseconds < PlanWorkPerFrame)
            {
                if (_planClock.ElapsedMilliseconds > MaxPlanWork) { _planComplete = false; _planning = false; break; }
                if (!NextChoice()) { _planning = false; break; }
                _planTried++;
                var copies = new int[_planChoice.Length];
                for (int i = 0; i < copies.Length; i++) copies[i] = _plan.Copies[i] - SwapsChosen(_planChoice, i) * (CopiesPerSwap - 1);
                int score = ScoreOf(_plan, copies, PacksExpected(_planScore));
                if (PacksExpected(score) >= PacksExpected(_planScore)) continue;
                _planScore = score;
                Array.Copy(_planChoice, _planBest, _planChoice.Length);
            }
            _planClock.Stop();
            if (_planning) return false;

            int swaps = 0;
            for (int i = 0; i < _planBest.Length; i++)
            {
                int chosen = SwapsChosen(_planBest, i);
                _swapsAllowed[_plan.Rivals[i]] = chosen;
                swaps += chosen;
            }
            Plugin.Logger.LogInfo("Best upgrade for the marked card: " + ScoreText(_plan.Score) + " -> " + ScoreText(_planScore) + ", swaps among its rivals " + swaps
                + ", combinations " + _planTried + (_planComplete ? "" : " (not all)") + ", " + _planClock.ElapsedMilliseconds + " ms");
            return true;
        }

        [HideFromIl2Cpp]
        private int SwapsChosen(int[] choice, int rival) { return _planOptions[rival][choice[rival]]; }

        // The next combination, like a counter whose digits have different sizes. False after the last one.
        private bool NextChoice() { return NextChoice(_planChoice, _planOptions); }

        [HideFromIl2Cpp]
        private static bool NextChoice(int[] choice, List<int[]> options)
        {
            for (int i = 0; i < choice.Length; i++)
            {
                if (++choice[i] < options[i].Length) return true;
                choice[i] = 0;
            }
            return false;
        }

        private bool IsSwapAllowed(int id)
        {
            int left;
            return !_swapsAllowed.TryGetValue(id, out left) || left > 0;
        }

        private void CountSwap(int id)
        {
            if (_swapsAllowed.ContainsKey(id)) _swapsAllowed[id]--;
        }

        // --- Cleaning ---

        private const int MaxQuickTries = 300;      // while cleaning, not to make the game stutter
        private int _cleanStartScore;

        // The best score within reach: with the cards as they are, or after the swaps that F11 would choose.
        [HideFromIl2Cpp]
        private int BestWithinReach(Outlook outlook)
        {
            int best = ScoreOf(outlook, outlook.Copies, MaxForecastPacks);
            var options = new List<int[]>();
            for (int i = 0; i < outlook.Rivals.Count; i++) options.Add(SwapOptions(outlook.Rivals[i], outlook.Copies[i]));
            var choice = new int[options.Count];
            var copies = new int[options.Count];
            for (int tries = 0; tries < MaxQuickTries && NextChoice(choice, options); tries++)
            {
                for (int i = 0; i < copies.Length; i++) copies[i] = outlook.Copies[i] - options[i][choice[i]] * (CopiesPerSwap - 1);
                int score = ScoreOf(outlook, copies, PacksExpected(best));
                if (PacksExpected(score) < PacksExpected(best)) best = score;
            }
            return best;
        }

        // Notes how far the marked card is before cleaning.
        private void StartWatchingCleaning()
        {
            _plan = null;
            try
            {
                _plan = NewOutlook();
                if (_plan != null) _cleanStartScore = BestWithinReach(_plan);
            }
            catch (Exception e) { Plugin.Logger.LogError("The cleaning won't stop for the marked card: " + e); }
        }

        // True if the cards cleaned so far have brought the next copy or the Foil closer.
        private bool IsMarkedCardCloser()
        {
            if (_plan == null) return false;
            CountRivals(_plan);
            int score = BestWithinReach(_plan);
            if (score / 1000 >= _cleanStartScore / 1000 && score % 1000 >= _cleanStartScore % 1000) return false;
            bool upgrading = score != ScoreOf(_plan, _plan.Copies, MaxForecastPacks);
            Plugin.Logger.LogInfo("The marked card is closer: " + ScoreText(_cleanStartScore) + " -> " + ScoreText(score) + (upgrading ? ", after upgrading with F11" : ""));
            return true;
        }
    }
}