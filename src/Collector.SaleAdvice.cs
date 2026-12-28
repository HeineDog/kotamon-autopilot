namespace KotamonAutopilot
{
    // The last part of F11 with a marked card: which duplicates to sell to bring it closer.
    //
    // Selling a copy changes the packs to come just like a swap does, and it can be worked out in advance.
    // The mod only gives advice: it never sells anything. At least one copy of each card always stays,
    // because the game takes a Foil out of the collection when its last copy is sold.
    public partial class Collector
    {
        private IEnumerator<int[]> _saleChoices;    // the combinations still to try, starting from the fewest sales
        private int[] _saleCopies;                  // the copies to keep of each rival, in the best one; null if none helps
        private Outlook _salePlan;                  // what the advice is about; null without advice
        private int _saleScore, _saleTried;
        private int _saleSequence;                  // the number of the next pack when the advice was given
        private bool _saleSearching, _saleSearched, _saleComplete;

        private void ForgetSales()
        {
            _saleChoices = null;
            _saleCopies = null;
            _salePlan = null;
            _saleSearching = _saleSearched = false;
        }

        // Tries the combinations, a few on every frame. Returns true when it has finished.
        private bool SaleTick()
        {
            if (!_saleSearching)
            {
                _plan = NewOutlook();
                _saleSearched = true;
                if (_plan == null) return true;
                _saleScore = _plan.Score;
                _saleTried = 0;
                _saleComplete = true;
                _saleCopies = null;
                _saleChoices = SaleChoices(_plan).GetEnumerator();
                _planClock.Reset();
                _saleSearching = true;
            }

            var frame = System.Diagnostics.Stopwatch.StartNew();
            _planClock.Start();
            while (_saleSearching && frame.ElapsedMilliseconds < PlanWorkPerFrame)
            {
                if (_planClock.ElapsedMilliseconds > MaxPlanWork) { _saleComplete = false; _saleSearching = false; break; }
                if (!_saleChoices.MoveNext()) { _saleSearching = false; break; }
                _saleTried++;
                int[] copies = _saleChoices.Current;
                int score = ScoreOf(_plan, copies, PacksExpected(_saleScore));
                if (PacksExpected(score) >= PacksExpected(_saleScore)) continue;
                _saleScore = score;
                _saleCopies = (int[])copies.Clone();
            }
            _planClock.Stop();
            if (_saleSearching) return false;

            _saleChoices = null;
            if (_saleCopies != null) { _salePlan = _plan; _saleSequence = _plan.Save.cardBoxRewards.sequence; }
            string text = "";
            for (int i = 0; _saleCopies != null && i < _saleCopies.Length; i++)
                if (_saleCopies[i] < _plan.Copies[i]) text += ", " + DescribeCard(_plan.Rivals[i]) + " x" + (_plan.Copies[i] - _saleCopies[i]);
            Plugin.Logger.LogInfo("Best sales for the marked card: " + ScoreText(_plan.Score) + " -> " + ScoreText(_saleScore) + (text == "" ? ", nothing to sell" : text)
                + ", combinations " + _saleTried + (_saleComplete ? "" : " (not all)") + ", " + _planClock.ElapsedMilliseconds + " ms");
            return true;
        }

        // All the ways of selling, from one copy in total upwards: the same result with fewer sales comes first.
        [HideFromIl2Cpp]
        private static IEnumerable<int[]> SaleChoices(Outlook plan)
        {
            var most = new int[plan.Rivals.Count];
            int total = 0;
            for (int i = 0; i < most.Length; i++)
            {
                most[i] = plan.Rivals[i] == plan.Card ? 0 : Math.Max(0, plan.Copies[i] - 1);     // the marked card is never sold
                total += most[i];
            }
            var copies = plan.Copies.ToArray();
            for (int sales = 1; sales <= total; sales++)
                foreach (var choice in Share(copies, most, 0, sales)) yield return choice;
        }

        // Shares a number of sales among the cards from the given one on. The same array is reused for every result.
        [HideFromIl2Cpp]
        private static IEnumerable<int[]> Share(int[] copies, int[] most, int from, int sales)
        {
            if (sales == 0) { yield return copies; yield break; }
            if (from == copies.Length) yield break;
            int owned = copies[from];
            for (int sold = 0; sold <= most[from] && sold <= sales; sold++)
            {
                copies[from] = owned - sold;
                foreach (var choice in Share(copies, most, from + 1, sales - sold)) yield return choice;
            }
            copies[from] = owned;
        }

        // Adds the advice to the marked card's panel, with what is left to sell. If the cards have changed
        // in any other way the advice is no longer valid, and it goes away.
        [HideFromIl2Cpp]
        private void AddSaleLines(List<string> lines)
        {
            if (_salePlan == null) return;
            SessionSave save = SaveForForecast();
            if (save == null || _salePlan.Card != Plugin.Card.Value || save.cardBoxRewards.sequence != _saleSequence) { ForgetSales(); return; }
            var left = new List<string>();
            for (int i = 0; i < _saleCopies.Length; i++)
            {
                int owned = CopiesOf(_cardAlbum._cardInfos, _salePlan.Rivals[i]);
                if (owned > _salePlan.Copies[i] || owned < _saleCopies[i]) { ForgetSales(); return; }
                if (owned > _saleCopies[i]) left.Add("      " + DescribeCard(_salePlan.Rivals[i]) + ": " + (owned - _saleCopies[i]));
            }
            if (left.Count == 0) { ForgetSales(); return; }
            lines.Add("Copies to sell to get it in " + _saleScore % 1000 + " packs");
            lines.AddRange(left);
            lines.Add("always keep one Foil copy");
        }
    }
}