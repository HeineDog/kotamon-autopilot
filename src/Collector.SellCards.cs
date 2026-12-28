namespace KotamonAutopilot
{
    // F4: sells the spare copies of the cards whose Foil is already owned. It must be pressed twice, because
    // sales can't be undone: the first time it only shows how many cards there are and how much they are worth.
    //
    // What is never sold: the last Foil copy of a card, any copy of a card without a Foil, the limited and special
    // cards and, while a card is marked, the cards as rare as it, which are needed to bring it closer.
    public partial class Collector
    {
        private PlayerCollectionController _saleAlbum;
        private bool _selling, _showSalePanel;
        private int _sold, _soldFor;
        private float _saleConfirmUntil;        // a second F4 before this time confirms

        private void AskOrStartSelling(float now)
        {
            if (now < _saleConfirmUntil) { StartSelling(); return; }
            _showSalePanel = true;
            _sold = _soldFor = 0;
            _panelUntil = now + 8f;
            _detail = "";
            if (!CanSell()) return;
            int cards, money;
            CountSpares(out cards, out money);
            if (cards == 0) { _status = "no spare cards to sell"; return; }
            _saleConfirmUntil = now + 8f;
            _status = "press F4 again to sell";
            _detail = "Cards: " + cards + "   Money: +" + money;
            Plugin.Logger.LogInfo("Spare cards: " + cards + ", worth " + money);
        }

        // Finds the album; if something prevents selling, says what in the status.
        private bool CanSell()
        {
            _saleAlbum = UnityObject.FindObjectOfType<PlayerCollectionController>();
            _player = UnityObject.FindObjectOfType<PlayerPickupController>();
            if (_saleAlbum == null || _saleAlbum._cardInfos == null || _player == null || !LoadConfig()) { _status = "collection not found"; return false; }
            if (_saleAlbum._isOpen || _saleAlbum._isClosing) { _status = "close the album first"; return false; }
            return true;
        }

        private void StartSelling()
        {
            _saleConfirmUntil = 0f;
            _showSalePanel = true;
            _panelUntil = Time.unscaledTime + 10f;
            _sold = _soldFor = 0;
            _detail = "";
            if (!CanSell()) return;
            StopCollecting();
            _status = "selling spare cards";
            _selling = true;
            Plugin.Logger.LogInfo("Selling started, money " + _player._parametersService.GetValue(ParameterType.Money));
        }

        private void StopSelling(string why)
        {
            _selling = false;
            _panelUntil = Time.unscaledTime + 20f;
            _status = "DONE: " + why;
            _commandResult = why + ", cards " + _sold + ", money +" + _soldFor;
            Plugin.Logger.LogInfo("Selling finished (" + why + "): cards " + _sold + ", earned " + _soldFor + ", money " + _player._parametersService.GetValue(ParameterType.Money));
        }

        // Sells a few cards on every frame.
        private void SellTick()
        {
            if (_saleAlbum == null || _player == null) { _selling = false; _status = "collection not available"; return; }
            if (_saleAlbum._isOpen || _saleAlbum._isClosing) { StopSelling("album open"); return; }
            var frame = System.Diagnostics.Stopwatch.StartNew();
            while (_selling && frame.ElapsedMilliseconds < WorkPerFrame)
            {
                CardInfo card = FindSpare();
                if (card == null) { StopSelling("no spare cards to sell"); return; }
                SellOne(card);
            }
            if (_selling) _detail = "Money: +" + _soldFor;
        }

        // The game takes the card away but leaves the payment to its album screen, so it is paid from here:
        // only if the copy is really gone, even when the game reports an error afterwards.
        private void SellOne(CardInfo card)
        {
            int id = card.Id;
            EQualityType quality = card.Quality;
            int before = SpareAlbumCopies(id, quality), price = PriceOf(card), gamePrice;
            string error = null;
            bool accepted = false;
            try { accepted = _saleAlbum.TrySellCard(card, out gamePrice); }
            catch (Exception e) { error = e.ToString(); }

            if (SpareAlbumCopies(id, quality) == before - 1)
            {
                _player._parametersService.SumParameter(ParameterType.Money, price);
                _sold++;
                _soldFor += price;
            }
            else if (error == null) error = "card " + id + " " + quality + ", accepted " + accepted + ", copies " + before + " -> " + SpareAlbumCopies(id, quality);
            if (error == null) return;
            Plugin.Logger.LogError("Sale not completed: " + error);
            StopSelling("error");
        }

        private int SpareAlbumCopies(int id, EQualityType quality)
        {
            int copies = 0;
            var cards = _saleAlbum._cardInfos;
            for (int i = 0; i < cards.Count; i++) if (cards[i].Id == id && cards[i].Quality == quality) copies += cards[i].Count;
            return copies;
        }

        private int PriceOf(CardInfo card)
        {
            return _config.CardsSettings.GetPrice(_config.CardsSettings.GetCardData(card.Id)._cardData.Rarity, card.Quality);
        }

        private CardInfo FindSpare()
        {
            var cards = _saleAlbum._cardInfos;
            for (int i = 0; i < cards.Count; i++) if (SpareCopies(cards[i]) > 0) return cards[i];
            return null;
        }

        // How many copies of this entry, which is one card in one quality, can be sold.
        private int SpareCopies(CardInfo card)
        {
            if (card == null || card.Count <= 0 || card.Set == ESetType.Limit) return 0;
            if (SpareAlbumCopies(card.Id, EQualityType.Foil) < 1) return 0;
            var settings = _config.CardsSettings;
            PickupData data = settings.GetCardData(card.Id);
            if (data == null || data._cardData == null || settings.IsSpecialCard(card.Id)) return 0;
            if (Plugin.Card.Value != 0)
            {
                PickupData marked = settings.GetCardData(Plugin.Card.Value);
                if (card.Id == Plugin.Card.Value || marked == null || marked._cardData == null || marked._cardData.Rarity == data._cardData.Rarity) return 0;
            }
            return card.Quality == EQualityType.Foil ? card.Count - 1 : card.Count;
        }

        private void CountSpares(out int count, out int money)
        {
            count = money = 0;
            var cards = _saleAlbum._cardInfos;
            for (int i = 0; i < cards.Count; i++)
            {
                int spare = SpareCopies(cards[i]);
                if (spare == 0) continue;
                count += spare;
                money += spare * PriceOf(cards[i]);
            }
        }

        // The "sell value" command: what F4 would sell, and the prices, without selling anything.
        private string SaleValue()
        {
            if (!CanSell()) return "not started: " + _status;
            for (int rarity = (int)ERarityType.Common; rarity <= (int)ERarityType.Legendary; rarity++)
            {
                string text = "";
                for (int quality = (int)EQualityType.Torn; quality <= (int)EQualityType.Foil; quality++)
                    text += " " + (EQualityType)quality + "=" + _config.CardsSettings.GetPrice((ERarityType)rarity, (EQualityType)quality);
                Plugin.Logger.LogInfo("Prices, " + (ERarityType)rarity + ":" + text);
            }
            int cards, money;
            CountSpares(out cards, out money);
            return "spare cards " + cards + ", worth " + money;
        }
    }
}