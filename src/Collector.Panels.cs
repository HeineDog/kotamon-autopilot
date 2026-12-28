namespace KotamonAutopilot
{
    // The panels on the right of the screen, and the language they are shown in.
    // All texts are written in English here and translated by Texts.ForPanel when they are drawn.
    public partial class Collector
    {
        private static readonly string[] Help =
        {
            "MOD CONTROLS",
            "F4   Sell spare cards",
            "F5   Show / hide controls",
            "F6   Buy and open packs",
            "F7   Collect around you",
            "F8   Autopilot",
            "F9   Mark the garage or an album card",
            "F10  Clean cards",
            "F11  Upgrade cards"
        };

        private GUIStyle _style;
        private float _scale;               // 1 on a 1080p screen, more on larger ones
        private float _panelUntil;          // the packs and upgrade panels stay a while after they end
        private bool _showPacksPanel;       // packs instead of upgrade; the sale has its own
        private bool _panelsBroken;         // it failed once: don't try again
        private bool _languageBroken;
        private float _nextLanguageCheck;

        // Called by Unity to draw the interface.
        public void OnGUI()
        {
            if (_panelsBroken) return;
            bool lingering = !_collecting && !_cleaning && Time.unscaledTime < _panelUntil;
            bool sale = _showSalePanel && !_buyingPacks && !_upgrading && (_selling || lingering);
            bool packs = !sale && _showPacksPanel && (_buyingPacks || lingering && !_upgrading);
            bool upgrade = !sale && !packs && (_upgrading || lingering);
            bool active = _collecting || _cleaning || sale || packs || upgrade;
            bool card = ShowCardPanel();
            if (!active && !card && !Plugin.ShowHelp.Value) return;
            try
            {
                _scale = Mathf.Max(1f, Screen.height / 1080f);
                if (_style == null)
                {
                    _style = new GUIStyle(GUI.skin.label);
                    _style.fontStyle = FontStyle.Bold;
                    _style.wordWrap = true;
                }
                // Each panel goes below the previous one.
                float y = 20f * _scale;
                if (active) y = DrawPanel(StatusLines(sale, packs, upgrade), y, 24, 560f, true);
                if (card) y = DrawPanel(_cardLines, y, 20, 620f, true);
                if (_autopilot && _missing != null) y = DrawPanel(_missing, y, 18, 460f, false);
                if (Plugin.ShowHelp.Value) DrawPanel(new List<string>(Help), y, 18, 400f, false);
            }
            catch (Exception e)
            {
                _panelsBroken = true;
                Plugin.Logger.LogWarning("On-screen panel not available: " + e.Message);
            }
        }

        // The main panel: title, what is being done, last result and totals.
        [HideFromIl2Cpp]
        private List<string> StatusLines(bool sale, bool packs, bool upgrade)
        {
            string title, total;
            if (sale) { title = "SELLING CARDS  -  F4 to stop"; total = "Cards sold: " + _sold; }
            else if (packs) { title = "CARD PACKS  -  F6 to stop"; total = "Packs opened: " + _packsOpened; }
            else if (upgrade) { title = "UPGRADING CARDS  -  F11 to stop"; total = "Swaps done: " + _swaps; }
            else if (_cleaning) { title = "CLEANING CARDS  -  F10 to stop"; total = "Cards done: " + _cleaned; }
            else if (_autopilot) { title = "AUTOPILOT  -  F8 to stop"; total = "Items: " + _taken + "   Bags: " + _bags + "   Beers: " + _beers; }
            else { title = "COLLECTING  -  F7 to stop"; total = "Items: " + _taken; }

            var lines = new List<string> { title, _status, _detail, total };
            if (_autopilot) lines.Add("Cards: " + _cards + "   Rares: " + _rares + "   Piles: " + _pilesOpened);
            if (_autopilot && _throwBonus > 0) lines.Add("Throw bonus: " + _throwBonus);
            return lines;
        }

        // Draws a panel and returns the position just below it. Sizes are for a 1080p screen.
        // Lines that are too long continue on the next row; after a key such as F9, below the text and not the key.
        [HideFromIl2Cpp]
        private float DrawPanel(List<string> lines, float y, int fontSize, float width, bool highlightSecond)
        {
            _style.fontSize = (int)(fontSize * _scale);
            float lineHeight = fontSize * 1.42f * _scale;
            float textWidth = (width - 28f) * _scale, keyWidth = fontSize * 2.3f * _scale;

            // First measure every line, to know how tall the panel is.
            var texts = new string[lines.Count];
            var keys = new string[lines.Count];
            var heights = new float[lines.Count];
            float height = 16f * _scale;
            for (int i = 0; i < lines.Count; i++)
            {
                texts[i] = Texts.ForPanel(lines[i]);
                keys[i] = TakeKey(ref texts[i]);
                float room = keys[i] == null ? textWidth : textWidth - keyWidth;
                heights[i] = Mathf.Max(lineHeight, _style.CalcHeight(new GUIContent(texts[i]), room));
                height += heights[i];
            }

            float x = Screen.width - (width + 20f) * _scale;
            GUI.color = new Color(0f, 0f, 0f, 0.72f);
            GUI.DrawTexture(new Rect(x, y, width * _scale, height), Texture2D.whiteTexture);
            float lineX = x + 14f * _scale, lineY = y + 8f * _scale;
            for (int i = 0; i < lines.Count; i++)
            {
                GUI.color = i == 0 ? new Color(0.55f, 0.85f, 1f)                            // title: light blue
                    : i == 1 && highlightSecond ? new Color(1f, 0.85f, 0.3f)                // status: yellow
                    : Color.white;
                float indent = keys[i] == null ? 0f : keyWidth;
                if (indent > 0f) GUI.Label(new Rect(lineX, lineY, keyWidth, lineHeight), keys[i], _style);
                GUI.Label(new Rect(lineX + indent, lineY, textWidth - indent, heights[i]), texts[i], _style);
                lineY += heights[i];
            }
            GUI.color = Color.white;
            return y + height + 10f * _scale;
        }

        // Splits "F9   Mark the garage" into the key, which is returned, and the rest. Null if there is no key.
        private static string TakeKey(ref string text)
        {
            int space = text.IndexOf(' ');
            if (space < 2 || space > 3 || text[0] != 'F' || !char.IsDigit(text[1])) return null;
            string key = text.Substring(0, space);
            text = text.Substring(space).TrimStart();
            return key;
        }

        // Follows the language set in the game's options, even while playing.
        private void FollowLanguage(float now)
        {
            if (_languageBroken || now < _nextLanguageCheck) return;
            _nextLanguageCheck = now + 1f;
            try
            {
                string code = I2.Loc.LocalizationManager.CurrentLanguageCode, name = I2.Loc.LocalizationManager.CurrentLanguage;
                if (string.IsNullOrEmpty(code) && string.IsNullOrEmpty(name)) return;
                if (!Texts.Use(Texts.Pick(code, name))) return;
                Plugin.Logger.LogInfo("Game language: " + name + " (" + code + "), mod texts: " + Texts.Current);
                ClearMissing();     // it contains names in the old language
            }
            catch (Exception e)
            {
                _languageBroken = true;
                Plugin.Logger.LogWarning("Can't read the game's language: " + e.Message);
            }
        }
    }
}
