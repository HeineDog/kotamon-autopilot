namespace KotamonAutopilot
{
    // F9 on a card opened in the album: how many packs until that card comes out, and how rare it is in general.
    // While a card is marked its panel stays on screen and follows every change. F9 again removes the mark.
    // How it guides cleaning and upgrading is in Collector.BestUpgrade.cs.
    //
    // The game rolls each pack from the save's own ID and the pack's number, so the next ones can be worked out.
    // The roll also looks at how many copies of each card are owned: the result changes if other cards arrive first.
    // Everything here works on a copy: the real save, the money and the packs are never touched.
    public partial class Collector
    {
        private const int MaxForecastPacks = 400;
        private const int RarityTrials = 4000;  // random packs opened to measure how rare the card is
        private const int FoilPoints = 81;      // a Foil card is worth 81 Torn ones: 3 x 3 x 3 x 3
        private const long WorkPerFrame = 8;    // milliseconds: more would make the game stutter

        // Opens the next packs of the real sequence, on a copy, one step at a time.
        private class PackRun
        {
            public SessionSave Copy;
            public CardBoxRewardsSave Pack;     // the next one to open
            public int Card, First, Opened, Limit;
            public bool UpgradeFirst;           // swap the copies before every pack
            public bool UntilFoil;              // go on after the next copy, until there is enough for a Foil
            public int NextCopy, Foil;          // after how many packs; 0 if not within the limit
            public bool Done;
            public readonly Dictionary<int, string> Contents = new Dictionary<int, string>();
        }

        private List<string> _cardLines;        // the marked card's panel
        private float _cardPanelUntil;          // for the messages that go away by themselves
        private int _affordablePacks;
        private bool _forecastBroken;           // it failed once: don't try again until a card is marked
        private PlayerCollectionController _cardAlbum;

        // The update in progress: first the packs to open now, then the same after upgrading, then how rare the card is.
        private PackRun _runNow, _runUpgraded;
        private SessionSave _owned;
        private int _trials, _found;
        private UnityEngine.Random.State _trialRandom;  // the trials' own random numbers, separate from the game's
        private bool _refreshing;
        private long _cardsSeen;                // stands for the cards and the pack number of the last update
        private float _nextCardCheck, _nextPackCount;
        private string _copyText, _foilText;
        private string _copyUpgraded, _foilUpgraded;    // the same after upgrading; null while not known
        private int _averagePacks;              // the card comes out once every so many packs; 0 if not known

        // The packs expected by the last forecast, by number, to compare them with the real ones.
        private Dictionary<int, string> _expectedPacks = new Dictionary<int, string>();
        private int _packsAsExpected, _packsUnexpected;

        // Marks the card opened in the album. Returns false if the album is closed: F9 then marks the garage.
        private bool MarkAlbumCard()
        {
            var album = UnityObject.FindObjectOfType<PlayerCollectionController>();
            if (album == null || !album._isOpen) return false;
            var shown = album.IsCardDetailActive ? album._view._cardDetailWidget._cardInfos : null;
            if (shown == null || shown.Count == 0)
            {
                ShowCardMessage("open a card in the album and press F9");
                return true;
            }
            bool unmark = Plugin.Card.Value == shown[0].Id;
            Plugin.Card.Value = unmark ? 0 : shown[0].Id;
            Plugin.Logger.LogInfo(unmark ? "Card unmarked" : "Card marked: " + shown[0].Id);
            _forecastBroken = _refreshing = false;
            _cardsSeen = 0;
            _nextCardCheck = _nextPackCount = 0f;
            _copyText = _foilText = "...";
            _copyUpgraded = _foilUpgraded = null;
            _averagePacks = 0;
            ShowCardMessage(unmark ? "card unmarked" : "...");
            if (!unmark && LoadConfig()) LogPackOdds();
            return true;
        }

        [HideFromIl2Cpp]
        private void ShowCardMessage(string text)
        {
            _cardLines = new List<string> { "MARKED CARD", text };
            _cardPanelUntil = Time.unscaledTime + 10f;
        }

        private bool ShowCardPanel()
        {
            return _cardLines != null && (Plugin.Card.Value != 0 || Time.unscaledTime < _cardPanelUntil);
        }

        // Called on every frame: notices the changes and works out the new numbers a little at a time.
        private void FollowMarkedCard(float now)
        {
            if (Plugin.Card.Value == 0 || _forecastBroken || _selling || _upgrading && (_planning || _saleSearching)) return;
            try
            {
                // Let the first part finish, or many quick changes in a row would never show a number.
                if (now >= _nextCardCheck && (!_refreshing || _runNow.Done))
                {
                    _nextCardCheck = now + 0.3f;
                    SessionSave save = SaveForForecast();
                    if (save == null) { _cardLines = null; _refreshing = false; _cardsSeen = 0; return; }
                    if (now >= _nextPackCount)
                    {
                        _nextPackCount = now + 3f;
                        int packs = CountAffordablePacks();
                        if (packs != _affordablePacks) { _affordablePacks = packs; BuildCardLines(); }
                    }
                    long seen = CardsSignature(save);
                    if (seen != _cardsSeen) { _cardsSeen = seen; StartRefresh(save); }
                }
                if (!_refreshing) return;
                var clock = System.Diagnostics.Stopwatch.StartNew();
                while (_refreshing && clock.ElapsedMilliseconds < WorkPerFrame) RefreshStep();
            }
            catch (Exception e)
            {
                _forecastBroken = true;
                _cardLines = null;
                Plugin.Logger.LogError("Forecast not available: " + e);
            }
        }

        // The save, or null if none is loaded.
        private SessionSave SaveForForecast()
        {
            if (_cardAlbum == null) _cardAlbum = UnityObject.FindObjectOfType<PlayerCollectionController>();
            if (_cardAlbum == null || _cardAlbum._cardInfos == null || !LoadConfig()) return null;
            SessionSave save = AchievementsService.GetSave();
            return save == null || save.cardBoxRewards == null || save.cardBoxRewards.cards == null ? null : save;
        }

        // A number that changes whenever a card is gained, lost or swapped, or a pack is opened.
        private long CardsSignature(SessionSave save)
        {
            long signature = 17 + save.cardBoxRewards.sequence;
            var owned = _cardAlbum._cardInfos;
            unchecked
            {
                for (int i = 0; i < owned.Count; i++)
                {
                    CardInfo card = owned[i];
                    signature = ((signature * 31 + card.Id) * 31 + (int)card.Quality) * 31 + card.Count;
                }
            }
            return signature;
        }

        private void StartRefresh(SessionSave save)
        {
            int id = Plugin.Card.Value;
            _runNow = NewRun(save, id, false, MaxForecastPacks, true);
            _runUpgraded = NewRun(save, id, true, MaxForecastPacks, true);
            _owned = CopyForForecast(save);
            _trials = _found = 0;
            _trialRandom = UnityEngine.Random.state;
            _refreshing = true;
        }

        // One small piece of the update. The old numbers stay on screen until the new ones are ready.
        private void RefreshStep()
        {
            if (!_runNow.Done)
            {
                OpenNext(_runNow);
                if (!_runNow.Done) return;
                Remember(_runNow);
                _copyText = PackCount(_runNow.NextCopy);
                _foilText = PackCount(_runNow.Foil);
                _copyUpgraded = _foilUpgraded = null;
                Plugin.Logger.LogInfo("Marked card " + DescribeCard(_runNow.Card) + ": next copy in " + _copyText + ", Foil in " + _foilText + ", can open " + _affordablePacks);
            }
            else if (!_runUpgraded.Done)
            {
                OpenNext(_runUpgraded);
                if (!_runUpgraded.Done) return;
                _copyUpgraded = PackCount(_runUpgraded.NextCopy);
                _foilUpgraded = PackCount(_runUpgraded.Foil);
            }
            else
            {
                if (RandomPackHas(_owned, _runNow.Card)) _found++;
                if (++_trials < RarityTrials) return;
                _averagePacks = _found == 0 ? 0 : Mathf.RoundToInt((float)RarityTrials / _found);
                Plugin.Logger.LogInfo("Marked card, found in " + _found + " random packs out of " + RarityTrials);
                _refreshing = false;
            }
            BuildCardLines();
        }

        private void BuildCardLines()
        {
            int id = Plugin.Card.Value;
            SessionSave save = SaveForForecast();
            if (id == 0 || save == null || _runNow == null || _runNow.Card != id) return;
            var lines = new List<string> { "MARKED CARD" };
            AddPackLines(lines, "Packs until next copy: ", _copyText, _copyUpgraded);
            if (save.foilCardIds == null || !save.foilCardIds.Contains(id)) AddPackLines(lines, "Packs until Foil: ", _foilText, _foilUpgraded);
            AddSaleLines(lines);
            lines.Add("Packs you can open now: " + _affordablePacks);
            if (_runNow.NextCopy > 0 && _runNow.NextCopy <= _affordablePacks) lines.Add("buy and open packs with F6");
            lines.Add(CardInAlbum(id));
            lines.Add("Points: " + PointsOf(_cardAlbum._cardInfos, id) + "/" + FoilPoints + "   Copies: " + CopiesOf(_cardAlbum._cardInfos, id));
            // Unlike the numbers above, this is not about the packs to come: it tells whether they are lucky.
            if (_averagePacks > 0) lines.Add("On average it comes out every " + _averagePacks + " packs");
            _cardLines = lines;
        }

        // Upgrading is mentioned only when it makes a difference, on a line of its own.
        [HideFromIl2Cpp]
        private static void AddPackLines(List<string> lines, string label, string now, string upgraded)
        {
            lines.Add(label + now);
            if (upgraded != null && upgraded != now) lines.Add("      upgrading first: " + upgraded);
        }

        // The "forecast" command: the same numbers, all at once.
        private string Forecast()
        {
            if (Plugin.Card.Value == 0) return "not started: no card marked";
            SessionSave save = SaveForForecast();
            if (save == null) return "not started: save not ready";
            _affordablePacks = CountAffordablePacks();
            _cardsSeen = CardsSignature(save);
            StartRefresh(save);
            while (_refreshing) RefreshStep();
            LogRivalPacks();
            return string.Join(" | ", _cardLines.GetRange(1, _cardLines.Count - 1));
        }

        // True if the marked card is certain to come out of the packs that can be opened now, before cleaning
        // or upgrading anything else.
        private bool MarkedCardIsComing()
        {
            if (Plugin.Card.Value == 0 || _affordablePacks <= 0 || _forecastBroken) return false;
            try
            {
                SessionSave save = SaveForForecast();
                if (save == null) return false;
                PackRun run = NewRun(save, Plugin.Card.Value, false, _affordablePacks, false);
                while (!run.Done) OpenNext(run);
                if (run.NextCopy == 0) return false;
                Remember(run);
                Plugin.Logger.LogInfo("Marked card " + DescribeCard(run.Card) + " comes out in " + run.NextCopy + " packs, affordable " + _affordablePacks);
                return true;
            }
            catch (Exception e)
            {
                _forecastBroken = true;
                Plugin.Logger.LogError("Forecast not available: " + e);
                return false;
            }
        }

        // The packs already lying around plus those the money can buy.
        private int CountAffordablePacks()
        {
            var player = UnityObject.FindObjectOfType<PlayerPickupController>();
            if (Plugin.Card.Value == 0 || player == null || player._parametersService == null || !LoadConfig()) return 0;
            int money = player._parametersService.GetValue(ParameterType.Money) - Plugin.Reserve.Value;
            // The shop applies the discount of the collectibles found, if any.
            var bonus = AllServices.Get<CollectibleBonusService>();
            int price = bonus == null ? _config.CardBox.Price : Mathf.CeilToInt(bonus.GetShopPrice(_config.CardBox.Price));
            return FindLoosePacks().Count + (price > 0 && money > 0 ? money / price : 0);
        }

        private static string PackCount(int packs) { return packs == 0 ? "> " + MaxForecastPacks : packs.ToString(); }

        // Only what the roll looks at: the cards, the limited ones already found and the save's ID.
        // The cards come from the album: the list in the save is up to date only after the game has saved.
        private SessionSave CopyForForecast(SessionSave save)
        {
            var copy = new SessionSave();
            copy.version = save.version;
            copy.cardBoxRewardSessionId = save.cardBoxRewardSessionId;
            var owned = _cardAlbum._cardInfos;
            for (int i = 0; i < owned.Count; i++) copy.cards.Add(CopyOf(owned[i]));
            if (save.droppedLimitedCardIds != null)
                for (int i = 0; i < save.droppedLimitedCardIds.Count; i++) copy.droppedLimitedCardIds.Add(save.droppedLimitedCardIds[i]);
            return copy;
        }

        // Rolls a random pack with the game's own function. The game's random numbers are put back afterwards,
        // while the trials go on from where the last one ended: otherwise they would all roll the same pack.
        private bool RandomPackHas(SessionSave owned, int id)
        {
            var random = UnityEngine.Random.state;
            UnityEngine.Random.state = _trialRandom;
            try { return Contains(_config.CardsSettings.GetBoxCards(_config.CardBox, owned.cards, owned.droppedLimitedCardIds), id); }
            finally
            {
                _trialRandom = UnityEngine.Random.state;
                UnityEngine.Random.state = random;
            }
        }

        [HideFromIl2Cpp]
        private PackRun NewRun(SessionSave save, int id, bool upgradeFirst, int limit, bool untilFoil)
        {
            var run = new PackRun();
            run.Copy = CopyForForecast(save);
            run.Pack = save.cardBoxRewards;     // the next pack is already decided
            run.First = run.Pack.sequence;
            run.Card = id;
            run.UpgradeFirst = upgradeFirst;
            run.Limit = limit;
            run.UntilFoil = untilFoil;
            return run;
        }

        // Opens one imaginary pack and rolls the one after it.
        [HideFromIl2Cpp]
        private void OpenNext(PackRun run)
        {
            run.Opened++;
            run.Contents[run.Pack.sequence] = DescribePack(run.Pack);
            if (run.UpgradeFirst) SwapAll(run.Copy.cards);
            for (int i = 0; i < run.Pack.cards.Count; i++) AddCard(run.Copy.cards, run.Pack.cards[i]);
            if (run.NextCopy == 0 && Contains(run.Pack.cards, run.Card)) run.NextCopy = run.Opened;
            if (run.Foil == 0 && PointsOf(run.Copy.cards, run.Card) >= FoilPoints) run.Foil = run.Opened;
            run.Done = run.Opened >= run.Limit || run.NextCopy != 0 && (run.Foil != 0 || !run.UntilFoil);
            if (!run.Done) run.Pack = CardBoxRewards.CreateNext(run.Copy, _config, run.First + run.Opened);
        }

        // Keeps the expected packs for the check, but not while opening them: it would compare each pack with itself.
        [HideFromIl2Cpp]
        private void Remember(PackRun run)
        {
            if (!_buyingPacks) _expectedPacks = run.Contents;
        }

        private static bool Contains(Il2CppSystem.Collections.Generic.List<CardInfo> cards, int id)
        {
            for (int i = 0; i < cards.Count; i++) if (cards[i].Id == id) return true;
            return false;
        }

        // Adds a card to a list of the copy, never sharing objects with the real save.
        private static void AddCard(Il2CppSystem.Collections.Generic.List<CardInfo> cards, CardInfo card)
        {
            for (int i = 0; i < cards.Count; i++)
                if (cards[i].Id == card.Id && cards[i].Quality == card.Quality) { cards[i].Count += card.Count; return; }
            cards.Add(CopyOf(card));
        }

        private static CardInfo CopyOf(CardInfo card)
        {
            var copy = new CardInfo();
            copy.Id = card.Id;
            copy.Set = card.Set;
            copy.Quality = card.Quality;
            copy.Count = card.Count;
            return copy;
        }

        // The same swaps as F11, on the copy.
        private static void SwapAll(Il2CppSystem.Collections.Generic.List<CardInfo> cards)
        {
            for (int quality = (int)EQualityType.Torn; quality < (int)EQualityType.Foil; quality++)
                for (int i = cards.Count - 1; i >= 0; i--)
                {
                    CardInfo card = cards[i];
                    if ((int)card.Quality != quality || card.Count < CopiesPerSwap) continue;
                    var better = new CardInfo();
                    better.Id = card.Id;
                    better.Set = card.Set;
                    better.Quality = (EQualityType)(quality + 1);
                    better.Count = card.Count / CopiesPerSwap;
                    card.Count %= CopiesPerSwap;
                    if (card.Count == 0) cards.RemoveAt(i);
                    AddCard(cards, better);
                }
        }

        private static int PointsOf(Il2CppSystem.Collections.Generic.List<CardInfo> cards, int id)
        {
            int points = 0;
            for (int i = 0; i < cards.Count; i++)
            {
                if (cards[i].Id != id) continue;
                int worth = 1;
                for (int q = 0; q < (int)cards[i].Quality; q++) worth *= CopiesPerSwap;
                points += worth * cards[i].Count;
            }
            return points;
        }

        private static int CopiesOf(Il2CppSystem.Collections.Generic.List<CardInfo> cards, int id)
        {
            int copies = 0;
            for (int i = 0; i < cards.Count; i++) if (cards[i].Id == id) copies += cards[i].Count;
            return copies;
        }

        // For the log: the colour and the number inside the game, which starts from 0.
        private string DescribeCard(int id)
        {
            PickupData data = _config.CardsSettings.GetCardData(id);
            return data == null || data._cardData == null ? id.ToString() : data._cardData.SetType + " #" + data._cardData.Index + " (" + data._cardData.Rarity + ")";
        }

        // For the screen: the name written on the card and its place in the album, counting from 1.
        private string CardInAlbum(int id)
        {
            PickupData data = _config.CardsSettings.GetCardData(id);
            if (data == null || data._cardData == null) return id.ToString();
            // The album's own list: each page shows its cards in this order.
            var page = _config.CardsSettings.GetCardsByRarity(data._cardData.SetType);
            int place = 0;
            for (int i = 0; page != null && i < page.Length; i++) if (page[i] != null && page[i].Id == id) place = i + 1;
            string where = place == 0 ? "" : ", card " + place + " of " + page.Length;
            return CardName(data) + " (" + data._cardData.SetType + where + ")";
        }

        // The Blue Edition gives some cards a name of their own.
        private static string CardName(PickupData data)
        {
            CardData card = data._cardData;
            var saves = AllServices.Get<SaveService>();
            bool blue = saves != null && saves.Mode == ContentMode.BlueEdition && card.BlueStats != null && !string.IsNullOrEmpty(card.BlueName);
            string key = blue ? card.BlueName : data.Name, name = null;
            try { name = I2.Loc.LocalizationManager.GetTranslation(key, true, 0, true, false, null, null, true); }
            catch { }
            return string.IsNullOrWhiteSpace(name) ? key : name.Replace("\n", " ").Trim();
        }

        private static string DescribePack(CardBoxRewardsSave pack)
        {
            string text = "";
            for (int i = 0; i < pack.cards.Count; i++) text += pack.cards[i].Id + ":" + pack.cards[i].Quality + " ";
            return text;
        }

        // How the number of copies owned changes the odds: the first row whose count is above the copies owned applies.
        private void LogPackOdds()
        {
            string text = "";
            var settings = _config.CardsSettings;
            foreach (var row in settings._cardDemotions) text += " [below " + row.Count + " copies: -" + row.Weight + "%]";
            text += " | rarity";
            foreach (var row in settings._cardBoxRarityChance) text += " " + row.Type + "=" + row.Chance;
            text += " | quality";
            foreach (var row in settings._cardBoxQualityChance) text += " " + row.Type + "=" + row.Chance;
            text += " | groups";
            foreach (var group in _config.CardBox._rarityGroups) text += " " + group.Count + "x" + group.MinRarity + "-" + group.MaxRarity;
            Plugin.Logger.LogInfo("Pack odds:" + text);
        }

        // Called when a pack is finished: the save already holds the next one, to compare with the forecast.
        private void CheckForecast()
        {
            var next = AchievementsService.GetSave()?.cardBoxRewards;
            string expected;
            if (next == null || next.cards == null || !_expectedPacks.TryGetValue(next.sequence, out expected)) return;
            if (expected == DescribePack(next)) _packsAsExpected++; else _packsUnexpected++;
        }
    }
}