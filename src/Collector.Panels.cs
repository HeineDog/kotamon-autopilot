namespace KotamonAutopilot
{
    // The panels on the right of the screen, and the language they are shown in.
    // All texts are written in English here and translated by Texts.Tr when they are drawn.
    public partial class Collector
    {
        private static readonly string[] Help =
        {
            "MOD CONTROLS",
            "F5   Show / hide controls",
            "F6   Buy and open packs",
            "F7   Collect around you",
            "F8   Autopilot",
            "F9   Mark the garage",
            "F10  Clean cards",
            "F11  Upgrade cards"
        };

        private GUIStyle _style;
        private float _scale;               // 1 on a 1080p screen, more on larger ones
        private float _panelUntil;          // the packs and upgrade panels stay a while after they end
        private bool _showPacksPanel;       // which of those two
        private bool _panelsBroken;         // it failed once: don't try again
        private bool _languageBroken;
        private float _nextLanguageCheck;

        // Called by Unity to draw the interface.
        public void OnGUI()
        {
            if (_panelsBroken) return;
            bool lingering = !_collecting && !_cleaning && Time.unscaledTime < _panelUntil;
            bool packs = _showPacksPanel && (_buyingPacks || lingering && !_upgrading);
            bool upgrade = !packs && (_upgrading || lingering);
            bool active = _collecting || _cleaning || packs || upgrade;
            if (!active && !Plugin.ShowHelp.Value) return;
            try
            {
                _scale = Mathf.Max(1f, Screen.height / 1080f);
                if (_style == null)
                {
                    _style = new GUIStyle(GUI.skin.label);
                    _style.fontStyle = FontStyle.Bold;
                    _style.wordWrap = false;
                }
                // Each panel goes below the previous one.
                float y = 20f * _scale;
                if (active) y = DrawPanel(StatusLines(packs, upgrade), y, 24, 560f, true);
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
        private List<string> StatusLines(bool packs, bool upgrade)
        {
            string title, total;
            if (packs) { title = "CARD PACKS  -  F6 to stop"; total = "Packs opened " + _packsOpened; }
            else if (upgrade) { title = "UPGRADING CARDS  -  F11"; total = "Swaps done " + _swaps; }
            else if (_cleaning) { title = "CLEANING CARDS  -  F10 to stop"; total = "Cards done " + _cleaned; }
            else if (_autopilot) { title = "AUTOPILOT  -  F8 to stop"; total = "Items " + _taken + "   Bags " + _bags + "   Beers " + _beers; }
            else { title = "COLLECTING  -  F7 to stop"; total = "Items " + _taken; }

            var lines = new List<string> { title, _status, _detail, total };
            if (_autopilot) lines.Add("Cards " + _cards + "   Rares " + _rares + "   Piles " + _pilesOpened);
            if (_autopilot && _throwBonus > 0) lines.Add("Throw bonus " + _throwBonus);
            return lines;
        }

        // Draws a panel and returns the position just below it. Sizes are for a 1080p screen.
        [HideFromIl2Cpp]
        private float DrawPanel(List<string> lines, float y, int fontSize, float width, bool highlightSecond)
        {
            _style.fontSize = (int)(fontSize * _scale);
            float lineHeight = fontSize * 1.42f * _scale;
            float height = lineHeight * lines.Count + 16f * _scale;
            float x = Screen.width - (width + 20f) * _scale;
            GUI.color = new Color(0f, 0f, 0f, 0.72f);
            GUI.DrawTexture(new Rect(x, y, width * _scale, height), Texture2D.whiteTexture);
            for (int i = 0; i < lines.Count; i++)
            {
                GUI.color = i == 0 ? new Color(0.55f, 0.85f, 1f)                            // title: light blue
                    : i == 1 && highlightSecond ? new Color(1f, 0.85f, 0.3f)                // status: yellow
                    : Color.white;
                GUI.Label(new Rect(x + 14f * _scale, y + 8f * _scale + lineHeight * i, (width - 20f) * _scale, lineHeight), Texts.Tr(lines[i]), _style);
            }
            GUI.color = Color.white;
            return y + height + 10f * _scale;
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
