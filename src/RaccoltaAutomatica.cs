using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Il2CppInterop.Runtime.Injection;
using Project.Code.Core.Player.Controllers;
using Project.Code.Core.Player.Movement;
using Project.Code.Core.Saves;
using Project.Code.Gameplay.Controllers;
using Project.Code.Gameplay.Data;
using Project.Code.Gameplay.Interactions;
using Project.Code.Gameplay.Interactions.Pickups;
using Project.Code.Gameplay.Player;
using Project.Code.Gameplay.Player.Controllers;
using Project.Code.Gameplay.Services;
using Project.Code.Gameplay.UI.Card;
using UnityEngine;

namespace RaccoltaAutomatica
{
    [BepInPlugin("locale.kotamon.raccolta", "Raccolta Automatica", "3.8.2")]
    public class Plugin : BasePlugin
    {
        internal static ManualLogSource L;
        internal static ConfigEntry<float> Radius;
        internal static ConfigEntry<int> Target;
        internal static ConfigEntry<bool> ShowHelp;
        internal static ConfigEntry<bool> ThrowBags;
        internal static ConfigEntry<string> Garage;
        internal static ConfigEntry<int> Reserve;

        public override void Load()
        {
            L = Log;
            Radius = Config.Bind("Raccolta", "Raggio", 4f, "Distanza massima dal giocatore, in metri");
            Target = Config.Bind("Raccolta", "Obiettivo", 1000, "Pezzi per tipo richiesti dal trofeo");
            ShowHelp = Config.Bind("Schermo", "MostraComandi", true, "Mostra l elenco dei comandi (F6 in gioco)");
            ThrowBags = Config.Bind("Pilota", "LanciaSacchi", true, "Lancia i sacchi dal punto con il bonus migliore invece di consegnarli");
            Garage = Config.Bind("Pilota", "Garage", "", "Punto dove lasciare gli oggetti rari (F9 in gioco)");
            Reserve = Config.Bind("Pilota", "RiservaSoldi", 0, "Soldi da non spendere in birra");
            AddComponent<Collector>();
            L.LogInfo("Pronta: F6 elenco comandi, F7 raccolta, F8 pilota automatico, F9 segna il garage, F10 pulisce le carte, F11 le potenzia");
        }
    }

    public class Collector : MonoBehaviour
    {
        public Collector(IntPtr ptr) : base(ptr) { }

        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);

        private bool _auto, _f8, _f9, _background;
        private int _step, _dropTries, _cards, _rares, _opened, _openTries;
        private float _stepSince, _nextShop, _nextLock, _nextView;
        private JunkPickup _carry;
        private Vending _vending;
        private GUIStyle _style;
        private readonly List<JunkPickup> _cardList = new List<JunkPickup>(), _rareList = new List<JunkPickup>();
        private readonly Dictionary<IntPtr, int> _pickTries = new Dictionary<IntPtr, int>();
        private class TrashType { public int Id; public string Name; public bool Counts; }
        private readonly Dictionary<IntPtr, TrashType> _types = new Dictionary<IntPtr, TrashType>();
        private List<string> _missing;
        private float _nextMissing;
        private bool _missingBroken;
        private Project.Code.Gameplay.Configs.GameConfig _config;
        private bool _upgrading, _f11;
        private int _upgraded;
        private float _upgradeWait, _panelUntil;
        private PlayerCollectionController _album;
        private readonly Dictionary<string, int> _byQuality = new Dictionary<string, int>();
        private bool _cleaning, _f10;
        private int _cleaned, _cleanMoney;
        private float _cleanWait, _cleanSince;
        private CleanTable _table;
        private int _throwStep, _throwMisses, _throwReward, _bonus;
        private bool _throwOff;
        private float _retryThrows;
        private string _loggedSpot = "";
        private float _throwEnd, _throwAngle, _throwArrive, _throwSpeed, _nextTrail, _closest;
        private string _trail = "";
        private Vector3 _throwFeet, _throwAim;
        private int _bagLayer = -1;
        private float _bagOffset = 0.6f;      // il gioco misura dal sacco in mano, non dai piedi: corretto al primo lancio
        private readonly List<KeyValuePair<float, Vector3>> _badSpots = new List<KeyValuePair<float, Vector3>>();      // scadenza e punto
        private readonly Dictionary<string, int> _blockers = new Dictionary<string, int>();
        private BagPickup _thrown;
        private float _nextLanguage;
        private bool _languageBroken;
        private bool _faced;
        private PlayerCameraController _look;
        private bool _mapped;
        private int _resets, _takenAtReset;
        private float _nextReport;
        private float _wait, _lastPick, _stuckSince, _nextList, _nextForget;
        private int _dumpTries, _bags, _beers, _hopTries;
        private IntPtr _hopTarget;
        private Vector3 _home;
        private CharacterControllerMotor _motor;
        private TrashCan _can;
        private readonly List<JunkPickup> _world = new List<JunkPickup>();
        private readonly HashSet<IntPtr> _skip = new HashSet<IntPtr>();
        private bool _on, _collectKey, _helpKey, _physicsBroken, _hudBroken;
        private float _nextFind, _nextScan, _nextDiag;
        private string _loggedStatus = "";
        private int _errors, _taken;
        private string _status = "", _last = "";
        private PlayerPickupController _player;
        private PlayerRaycastController _ray;
        private AchievementsService _achievements;
        private readonly List<JunkPickup> _queue = new List<JunkPickup>();

        private static bool Pressed(int key, ref bool was)
        {
            bool now = (GetAsyncKeyState(key) & 0x8000) != 0;
            bool hit = now && !was;
            was = now;
            return hit;
        }

        public void Update()
        {
            FollowLanguage(Time.unscaledTime);
            bool collect = Pressed(0x76, ref _collectKey), help = Pressed(0x75, ref _helpKey), f8 = Pressed(0x77, ref _f8), f9 = Pressed(0x78, ref _f9), f10 = Pressed(0x79, ref _f10), f11 = Pressed(0x7A, ref _f11);
            if (!Application.isFocused) { collect = false; help = false; f8 = false; f9 = false; f10 = false; f11 = false; if (!_auto && !_cleaning && !_upgrading) return; }
            if (help) Plugin.ShowHelp.Value = !Plugin.ShowHelp.Value;
            if (f11 && !_cleaning) { if (_upgrading) StopUpgrade("fermato da te"); else StartUpgrade(); }
            if (_upgrading)
            {
                try { UpgradeTick(Time.unscaledTime); }
                catch (Exception e) { Plugin.L.LogError(e); StopUpgrade("errore"); }
                return;
            }
            if (f10) SetCleaning(!_cleaning, "fermata da te");
            if (_cleaning)
            {
                if (collect || f8) SetCleaning(false, "fermata da te");
                else
                {
                    try { CleanTick(Time.unscaledTime); }
                    catch (Exception e) { Plugin.L.LogError(e); SetCleaning(false, "errore"); }
                    return;
                }
            }
            if (f9) MarkGarage();
            if (f8) SetAuto(!_auto);
            if (collect && _auto) { SetAuto(false); collect = false; }
            if (collect)
            {
                _on = !_on;
                _errors = 0;
                _queue.Clear();
                Plugin.L.LogInfo(_on ? "Raccolta accesa" : "Raccolta spenta, presi " + _taken);
            }
            if (!_on) return;

            try
            {
                Tick();
                if (_status != _loggedStatus) { _loggedStatus = _status; Plugin.L.LogInfo("Stato: " + _status); }
            }
            catch (Exception e)
            {
                Plugin.L.LogError(e);
                _queue.Clear();
                if (++_errors >= 5) { SetAuto(false); _on = false; Plugin.L.LogError("Troppi errori: raccolta spenta"); }
            }
        }

        private void SetAuto(bool on)
        {
            if (on == _auto) return;
            _auto = on;
            _on = on;
            _errors = _dumpTries = _hopTries = 0;
            _wait = _nextList = 0f;
            _stuckSince = -1f;
            _hopTarget = IntPtr.Zero;
            _step = _openTries = _resets = 0;
            _nextReport = 0f;
            _missing = null;
            _nextMissing = 0f;
            _types.Clear();
            _throwStep = 0;
            ResetThrows();
            _thrown = null;
            _nextShop = _nextLock = 0f;
            _carry = null;
            _pickTries.Clear(); _cardList.Clear(); _rareList.Clear();
            _queue.Clear(); _world.Clear(); _skip.Clear();
            if (on)
            {
                _background = Application.runInBackground;
                Application.runInBackground = true;
                if (_player != null && _ray != null) _home = Origin();
                else _home = Vector3.zero;
            }
            else Application.runInBackground = _background;
            Plugin.L.LogInfo(on ? "Pilota acceso" : "Pilota spento: presi " + _taken + ", sacchi " + _bags + ", birre " + _beers + ", carte " + _cards + ", rari " + _rares + ", cumuli " + _opened);
        }

        // Ritorna true se in questo fotogramma non si deve raccogliere.
        private bool Autopilot(float now)
        {
            if (_motor == null) _motor = UnityEngine.Object.FindObjectOfType<CharacterControllerMotor>();
            if (_motor == null) { _status = "personaggio non trovato"; return true; }
            if (_home == Vector3.zero) _home = Origin();
            if (Origin().y < _home.y - 15f) { Plugin.L.LogWarning("Caduto fuori mappa: torno alla partenza"); Teleport(_home); _wait = now + 1f; return true; }
            if (now < _wait) return true;
            if (_throwStep > 0)
            {
                try { ThrowTick(now); }
                catch (Exception e) { Plugin.L.LogError("Errore nel lancio: " + e); TakeBagBack(now); }
                return true;
            }

            if (!_player.CanCollectCommonJunk())
            {
                // Sta bevendo o aspettando il sacco nuovo; se non arriva lo si chiede al gioco.
                _status = "attendo il sacco";
                if (_stuckSince < 0f) _stuckSince = now;
                if (now - _stuckSince > 4f && _player._pickup == null && !_player._cantDrink)
                {
                    _player.EnsureBagInHands();
                    _stuckSince = now;
                }
                return true;
            }
            _stuckSince = -1f;

            var bag = _player._activeBag;
            if (bag != null && !bag.HaveSpace)
            {
                _status = "butto il sacco";
                if (now - _lastPick < 1.5f) return true;      // lascia arrivare gli ultimi pezzi nel sacco
                if (_dumpTries >= 4) { Plugin.L.LogError("Il compattatore non prende il sacco: pilota spento"); SetAuto(false); return true; }
                if (_can == null || !_can.gameObject.activeInHierarchy) _can = UnityEngine.Object.FindObjectOfType<TrashCan>();
                if (_can == null) { Plugin.L.LogError("Compattatore non trovato: pilota spento"); SetAuto(false); return true; }
                if (_throwOff && now >= _retryThrows) ResetThrows();
                if (Plugin.ThrowBags.Value && !_throwOff && StartThrow(now)) return true;
                Vector3 can = _can.transform.position;
                Vector3 side = Origin() - can;
                side.y = 0f;
                if (side.magnitude > 5f)
                {
                    Teleport(Ground(can + side.normalized * 3f, can.y));
                    _wait = now + 0.7f;
                    return true;
                }
                if (!_faced)
                {
                    _faced = true;
                    Transform entry = _can._bagEntryPoint;
                    LookAt(entry != null ? entry.position : can + Vector3.up, 0.35f);
                    _wait = now + 0.5f;
                    return true;
                }
                _faced = false;
                _dumpTries++;
                _bags++;
                _can.DestroyInteract(_player.Cast<IPickupControllerCC>());
                Plugin.L.LogInfo("Sacco consegnato n." + _bags + " (tentativo " + _dumpTries + ")");
                _wait = now + 3f;
                return true;
            }
            _dumpTries = 0;
            _faced = false;

            var pars = _player._parametersService;
            if (Shop(pars, now)) return true;
            if (pars.GetValue(ParameterType.Energy) <= 0)
            {
                if (_player._cantDrink) { _status = "sta bevendo"; return true; }
                if (pars.GetValue(ParameterType.EnergyBottle) > 0)
                {
                    _status = "bevo una birra";
                    _beers++;
                    _player.DrinkEnergy();
                    Plugin.L.LogInfo("Birra n." + _beers + ", rimaste " + pars.GetValue(ParameterType.EnergyBottle));
                    _wait = now + 2.5f;
                    return true;
                }
                _status = "BIRRE FINITE: aspetto che torni energia";
                _wait = now + 5f;
                return true;
            }
            return false;
        }

        private TrashType TypeOf(PickupData data, SessionSave save)
        {
            TrashType type;
            if (_types.TryGetValue(data.Pointer, out type)) return type;
            // Alcune varianti contano per un altro oggetto della galleria.
            PickupData target = data._galleryCountTarget;
            if (target == null) target = data;
            string name = null;
            try { name = I2.Loc.LocalizationManager.GetTranslation(target.Name, true, 0, true, false, null, null, true); } catch { }
            if (string.IsNullOrEmpty(name)) name = target.name;
            type = new TrashType();
            type.Id = data.GalleryCountId;
            type.Name = name.Replace("\n", " ").Trim();
            type.Counts = !AchievementsService.IsGalleryExcluded(_config, target)
                && target.TrashAchievementCatalogVersion <= save.trashAchievementCatalogVersion;
            _types[data.Pointer] = type;
            return type;
        }

        // Elenco dei tipi sotto l obiettivo ancora presenti nei cumuli aperti.
        private void RefreshMissing(SessionSave save, float now)
        {
            if (_missingBroken || now < _nextMissing || !_mapped) return;
            _nextMissing = now + 3f;
            try
            {
                if (!LoadConfig()) return;

                var here = new Dictionary<int, int>();
                var names = new Dictionary<int, string>();
                foreach (var p in _world)
                {
                    if (!IsCommon(p)) continue;
                    TrashType type = TypeOf(p.Data, save);
                    if (!type.Counts) continue;
                    int n;
                    here.TryGetValue(type.Id, out n);
                    here[type.Id] = n + 1;
                    names[type.Id] = type.Name;
                }

                var rows = new List<KeyValuePair<int, string>>();
                var counts = save.galleryPickupCounts;
                foreach (var kv in here)
                {
                    int have = counts.ContainsKey(kv.Key) ? counts[kv.Key] : 0;
                    if (have >= Plugin.Target.Value) continue;
                    string name = names[kv.Key];
                    if (name.Length > 24) name = name.Substring(0, 23) + "...";
                    rows.Add(new KeyValuePair<int, string>(have, name + "  " + have + "/" + Plugin.Target.Value + "  (qui " + kv.Value + ")"));
                }
                rows.Sort((a, b) => a.Key.CompareTo(b.Key));

                var lines = new List<string>();
                lines.Add("SOTTO I " + Plugin.Target.Value + " NEI CUMULI: " + rows.Count);
                for (int i = 0; i < rows.Count && i < 10; i++) lines.Add(rows[i].Value);
                if (rows.Count > 10) lines.Add("e altri " + (rows.Count - 10));
                _missing = rows.Count > 0 ? lines : null;      // niente da segnalare: riquadro nascosto
            }
            catch (Exception e)
            {
                _missingBroken = true;
                _missing = null;
                Plugin.L.LogWarning("Elenco dei mancanti non disponibile: " + e);
            }
        }

        private void StartUpgrade()
        {
            SetAuto(false);
            _on = false;
            _panelUntil = Time.unscaledTime + 10f;
            _last = "";
            _upgraded = 0;
            _byQuality.Clear();
            _album = UnityEngine.Object.FindObjectOfType<PlayerCollectionController>();
            if (_album == null || _album._cardInfos == null || _album._cardsSettings == null) { _status = "collezione non trovata"; return; }
            if (_album._isOpen || _album._isClosing) { _status = "chiudi prima l album"; return; }
            _upgrading = true;
            _upgradeWait = 0f;
            Plugin.L.LogInfo("Potenziamento avviato, gruppi di carte: " + _album._cardInfos.Count);
        }

        private void StopUpgrade(string why)
        {
            _upgrading = false;
            _panelUntil = Time.unscaledTime + 20f;
            string s = "";
            foreach (var kv in _byQuality) s += (s == "" ? "" : ", ") + kv.Value + " " + kv.Key;
            _status = "FINITO: " + why;
            _last = s;
            Plugin.L.LogInfo("Potenziamento finito (" + why + "): " + _upgraded + " scambi" + (s == "" ? "" : ", ottenute " + s));
        }

        private int Owned(int id, EQualityType quality)
        {
            int n = 0;
            var list = _album._cardInfos;
            for (int i = 0; i < list.Count; i++)
                if (list[i] != null && list[i].Id == id && list[i].Quality == quality) n += list[i].Count;
            return n;
        }

        // Come il pulsante di scambio dell album: 3 copie uguali diventano 1 della qualita successiva.
        private void UpgradeTick(float now)
        {
            if (now < _upgradeWait) return;
            _upgradeWait = now + 0.12f;
            if (_album == null) { StopUpgrade("collezione non disponibile"); return; }
            if (_album._isOpen || _album._isClosing) { StopUpgrade("album aperto"); return; }

            var cards = _album._cardInfos;
            CardInfo card = null;
            for (int i = 0; i < cards.Count && card == null; i++)
                if (_album.IsSwapAvailable(cards[i])) card = cards[i];
            if (card == null) { _album.RefreshSwapAvailability(); StopUpgrade("nessun altra carta potenziabile"); return; }

            var next = (EQualityType)((int)card.Quality + 1);
            int id = card.Id, before = Owned(id, next);
            var better = new CardInfo();
            better.Id = id;
            better.Set = card.Set;
            better.Quality = next;
            better.Count = 1;

            card.Count -= 3;
            bool removed = card.Count <= 0;
            if (removed) cards.Remove(card);
            string error = null;
            try { Project.Code.Core.Services.AllServices.Get<GameEventsService>().TakeCard(better); }
            catch (Exception e) { error = e.Message; }
            if (Owned(id, next) <= before)
            {
                card.Count += 3;
                if (removed) cards.Add(card);
                Plugin.L.LogError("Carta " + id + " non aggiunta alla collezione, copie ripristinate. " + error);
                StopUpgrade("scambio non riuscito, copie ripristinate");
                return;
            }
            if (error != null) { Plugin.L.LogError("Scambio riuscito ma con errore: " + error); StopUpgrade("errore dopo lo scambio"); return; }

            _upgraded++;
            string q = next.ToString();
            int had;
            _byQuality.TryGetValue(q, out had);
            _byQuality[q] = had + 1;
            _status = "potenzio le carte";
            _last = "carta " + id + " -> " + q;
        }

        private void SetCleaning(bool on, string why)
        {
            if (on == _cleaning) return;
            if (on)
            {
                SetAuto(false);
                _on = false;
                _player = UnityEngine.Object.FindObjectOfType<PlayerPickupController>();
                _table = UnityEngine.Object.FindObjectOfType<CleanTable>();
                if (_player == null || _table == null) { Plugin.L.LogWarning("Tavolo di pulizia non trovato"); return; }
                _cleaned = 0;
                _cleanMoney = _player._parametersService.GetValue(ParameterType.Money);
                _cleanWait = 0f;
                _cleanSince = Time.unscaledTime;
                _last = "";
                _status = "preparo il tavolo";
                _background = Application.runInBackground;
                Application.runInBackground = true;
                _cleaning = true;
                Plugin.L.LogInfo("Pulizia carte avviata");
                return;
            }
            _cleaning = false;
            Application.runInBackground = _background;
            string money = _player == null ? "?" : _player._parametersService.GetValue(ParameterType.Money).ToString();
            Plugin.L.LogInfo("Pulizia carte finita (" + why + "): carte " + _cleaned + ", soldi " + _cleanMoney + " -> " + money);
        }

        // Usa il tavolo del gioco: pulizia e ricomposizione automatiche, senza il costo dei pulsanti.
        private void CleanTick(float now)
        {
            if (now < _cleanWait) return;
            _cleanWait = now + 0.3f;
            if (_table == null || _player == null) { SetCleaning(false, "tavolo non piu disponibile"); return; }
            var pars = _player._parametersService;
            _last = "da pulire " + pars.GetValue(ParameterType.DirtyCardsCount) + ", pezzi " + pars.GetValue(ParameterType.DirtyPartsCount);
            if (now - _cleanSince > 45f)
            {
                Plugin.L.LogError("Pulizia bloccata: tipo=" + _table._type + " attivo=" + _table._activeType + " aperto=" + _table._isInteractionActive);
                SetCleaning(false, "bloccata");
                return;
            }

            if (!_table._isInteractionActive)
            {
                _status = "apro il tavolo";
                _table.InteractEnter(_player.Character);
                _cleanWait = now + 1.5f;
                return;
            }

            var view = UnityEngine.Object.FindObjectOfType<ShowingCardView>();
            if (view != null && view.gameObject.activeInHierarchy)
            {
                _status = "carta pronta";
                _cleaned++;
                _cleanSince = now;
                view.HandleTakePressed();
                _cleanWait = now + 1f;
                return;
            }

            if (_table._type == ECleanTableType.CleanCard)
            {
                _status = "pulisco una carta";
                if (!_table._cleanCard.CanAutoClean) return;
                var config = _gameConfig();
                if (config == null) { SetCleaning(false, "configurazione non trovata"); return; }
                int price = config._autoCleanPrice;
                config._autoCleanPrice = 0;
                try { _table.AutoClean(); }
                finally { config._autoCleanPrice = price; }
                _cleanWait = now + 1f;
                return;
            }
            if (_table._type == ECleanTableType.ConnectParts)
            {
                _status = "ricompongo una carta";
                var parts = _table._connectParts._activeParts;
                if (parts == null || parts._isAutoConnecting) return;
                _table._connectParts.AutoConnect(0.6f);
                _cleanWait = now + 1f;
                return;
            }
            if (_table._type != ECleanTableType.None) return;

            if (_table._cleanCard.CanStartActivity()) { _table.Clean(); _cleanWait = now + 0.8f; return; }
            if (_table._connectParts.CanStartActivity()) { _table.Connect(); _cleanWait = now + 0.8f; return; }
            _table.InteractClose();
            SetCleaning(false, "niente altro da pulire");
        }

        private static Project.Code.Gameplay.Configs.CleanTableConfig _gameConfig()
        {
            foreach (var c in Resources.FindObjectsOfTypeAll<Project.Code.Gameplay.Configs.GameConfig>())
                if (c != null && c.CleanTable != null) return c.CleanTable;
            return null;
        }

        // Segue la lingua scelta nelle opzioni del gioco, anche a partita in corso.
        private void FollowLanguage(float now)
        {
            if (_languageBroken || now < _nextLanguage) return;
            _nextLanguage = now + 1f;
            try
            {
                string code = I2.Loc.LocalizationManager.CurrentLanguageCode, name = I2.Loc.LocalizationManager.CurrentLanguage;
                if (string.IsNullOrEmpty(code) && string.IsNullOrEmpty(name)) return;
                if (!Testi.Use(Testi.Pick(code, name))) return;
                Plugin.L.LogInfo("Lingua del gioco: " + name + " (" + code + "), testi della mod: " + Testi.Current);
                _types.Clear();
                _missing = null;
                _nextMissing = 0f;
            }
            catch (Exception e)
            {
                _languageBroken = true;
                Plugin.L.LogWarning("Lingua del gioco non leggibile: " + e.Message);
            }
        }

        private bool LoadConfig()
        {
            if (_config == null)
                foreach (var c in Resources.FindObjectsOfTypeAll<Project.Code.Gameplay.Configs.GameConfig>())
                    if (c != null && c.CleanTable != null) { _config = c; break; }
            return _config != null;
        }

        private Vector3 ThrowTarget()
        {
            Collider c = _can._bagCollisionCollider;
            return c != null ? c.bounds.center : _can.transform.position + Vector3.up;
        }

        // Velocita iniziale per colpire il bersaglio con l angolo dato; false se impossibile.
        private static bool Ballistic(Vector3 from, Vector3 to, float degrees, out Vector3 velocity, out float time)
        {
            velocity = Vector3.zero;
            time = 0f;
            Vector3 flat = to - from;
            float dy = flat.y, g = -Physics.gravity.y;
            flat.y = 0f;
            float d = flat.magnitude, a = degrees * Mathf.Deg2Rad, cos = Mathf.Cos(a);
            float k = 2f * cos * cos * (d * Mathf.Tan(a) - dy);
            if (d < 0.5f || k <= 0.01f || g <= 0f) return false;
            float speed = Mathf.Sqrt(g * d * d / k);
            velocity = flat / d * (speed * cos) + Vector3.up * (speed * Mathf.Sin(a));
            time = d / (speed * cos);
            return true;
        }

        private bool ArcClear(Vector3 from, Vector3 to, float degrees, int mask)
        {
            Vector3 v;
            float time;
            if (!Ballistic(from, to, degrees, out v, out time)) return false;
            const int steps = 14;
            Vector3 last = from;
            for (int i = 1; i <= steps; i++)
            {
                float t = time * i / steps;
                Vector3 next = from + v * t + Physics.gravity * (0.5f * t * t);
                Vector3 leg = next - last;
                RaycastHit hit;
                if (Physics.SphereCast(last, 0.35f, leg.normalized, out hit, leg.magnitude, mask, QueryTriggerInteraction.Ignore))
                {
                    if (hit.collider == null || hit.collider.GetComponentInParent<TrashCan>() != null) return true;
                    if (Vector3.Distance(hit.point, to) < 0.8f) return true;      // gia sul bersaglio
                    string who = hit.collider.name + "/" + LayerMask.LayerToName(hit.collider.gameObject.layer) + (i <= 3 ? " (partenza)" : i >= steps - 3 ? " (arrivo)" : " (volo)");
                    int n;
                    _blockers.TryGetValue(who, out n);
                    _blockers[who] = n + 1;
                    return false;
                }
                last = next;
            }
            return true;
        }

        // Gli strati contro cui urta davvero un sacco lanciato.
        private int BagMask()
        {
            var data = _player._junkBagData;
            if (data == null || data.Prefab == null) return _motor._collisionMask.value;
            // Gli strati del solo prefab non bastano: il sacco lanciato ne usa un altro. Si sommano gli ostacoli del personaggio.
            // I rifiuti nei cumuli stanno su strati propri: senza questi un cumulo in mezzo non si vedrebbe.
            int junk = _ray._junkLayerMask.value | _player._pickupLayerMask.value;
            int layer = data.Prefab.gameObject.layer, mask = _motor._collisionMask.value | junk;
            for (int i = 0; i < 32; i++)
                if (!Physics.GetIgnoreLayerCollision(layer, i) || (_bagLayer >= 0 && !Physics.GetIgnoreLayerCollision(_bagLayer, i))) mask |= 1 << i;
            int self = _motor.gameObject.layer;
            return mask & ~(1 << self);
        }

        // Cerca il punto raggiungibile con il bonus piu alto e la traiettoria libera.
        private bool FindThrowSpot()
        {
            _throwReward = 0;
            if (!LoadConfig() || _config.DistanceSettings == null) return false;
            var settings = _config.DistanceSettings;
            string table = "";
            var ranges = settings._rewardRanges;
            for (int i = 0; ranges != null && i < ranges.Length; i++)
                if (ranges[i] != null) table += " [" + ranges[i]._minDistance + "-" + ranges[i]._maxDistance + "m: " + ranges[i]._baseReward + " +" + ranges[i]._rewardPerAdditionalMeter + "/m]";

            // Solo dentro l area della discarica: zone dei cumuli, compattatore e garage.
            Vector3 can = _can.transform.position, garage;
            _blockers.Clear();
            var targets = new List<Vector3>();
            targets.Add(ThrowTarget());
            if (_can._bagEntryPoint != null) targets.Add(_can._bagEntryPoint.position);
            targets.Add(ThrowTarget() + Vector3.up * 0.6f);
            int bagMask = BagMask();
            var area = new Bounds(can, Vector3.one * 6f);
            foreach (var z in UnityEngine.Object.FindObjectsOfType<JunkZoneController>())
                if (z.Collider != null) area.Encapsulate(z.Collider.bounds);
            if (GaragePoint(out garage)) area.Encapsulate(garage);

            int mask = _motor._collisionMask.value, tested = 0;
            float[] angles = { 35f, 45f, 25f, 55f, 65f, 15f, 72f, 8f };
            // Prima le distanze che rendono di piu: ci si ferma alla prima traiettoria libera.
            var distances = new List<float>();
            for (int m = 5; m <= 80; m++) if (settings.GetReward(m + 0.3f) > 0) { distances.Add(m + 0.3f); distances.Add(m + 0.7f); }
            distances.Sort((a, c) => settings.GetReward(c).CompareTo(settings.GetReward(a)));
            var timer = System.Diagnostics.Stopwatch.StartNew();
            foreach (float d in distances)
            {
                if (_throwReward > 0) break;
                for (int i = 0; i < 180 && _throwReward == 0; i++)
                {
                    Vector3 p = can + Quaternion.Euler(0f, i * 2f, 0f) * Vector3.forward * (d + _bagOffset);
                    if (p.x < area.min.x || p.x > area.max.x || p.z < area.min.z || p.z > area.max.z) continue;
                    Vector3 feet = Ground(p, can.y);
                    if (Mathf.Abs(feet.y - can.y) > 2.5f || Physics.CheckSphere(feet + Vector3.up * 1f, 0.35f, mask, QueryTriggerInteraction.Ignore)) continue;
                    bool bad = false;
                    foreach (var s0 in _badSpots) if (Vector3.Distance(s0.Value, feet) < 2.5f) { bad = true; break; }
                    // Serve spazio intorno: uno SphereCast non vede cio che tocca gia in partenza.
                    if (bad || Physics.CheckSphere(feet + Vector3.up * 1.4f, 0.8f, bagMask, QueryTriggerInteraction.Ignore)) continue;
                    int reward = settings.GetReward(Vector3.Distance(feet, can) - _bagOffset);
                    if (reward <= _throwReward) continue;
                    tested++;
                    Vector3 hand = feet + Vector3.up * 1.4f;
                    bool found = false;
                    foreach (Vector3 aim in targets)
                    {
                        foreach (float angle in angles)
                        {
                            if (!ArcClear(hand, aim, angle, bagMask)) continue;
                            _throwReward = reward;
                            _throwFeet = feet;
                            _throwAngle = angle;
                            _throwAim = aim;
                            found = true;
                            break;
                        }
                        if (found) break;
                    }
                }
            }
            string spot = _throwReward + "@" + _throwFeet.ToString();
            if (spot == _loggedSpot) return _throwReward > 0;
            _loggedSpot = spot;
            Plugin.L.LogInfo("Lancio: fasce" + table + " | punti provati " + tested + " in " + timer.ElapsedMilliseconds + " ms | scelto "
                + (_throwReward > 0 ? _throwFeet.ToString() + " " + Vector3.Distance(_throwFeet, can).ToString("0.0") + "m, bonus " + _throwReward + ", angolo " + _throwAngle : "nessuno"));
            var worst = new List<KeyValuePair<string, int>>(_blockers);
            worst.Sort((a, b) => b.Value.CompareTo(a.Value));
            string s = "";
            for (int i = 0; i < worst.Count && i < 8; i++) s += " [" + worst[i].Key + " x" + worst[i].Value + "]";
            Collider box = _can._bagCollisionCollider;
            Plugin.L.LogInfo("Ostacoli:" + s + " | compattatore " + can.ToString() + " bersaglio " + ThrowTarget().ToString()
                + (box != null ? " misure " + box.bounds.size.ToString() : "") + " ingresso " + (_can._bagEntryPoint != null ? _can._bagEntryPoint.position.ToString() : "-"));
            return _throwReward > 0;
        }

        // Cumuli cambiati: gli errori di prima non valgono piu.
        private void ResetThrows()
        {
            _throwOff = false;
            _throwMisses = 0;
            _badSpots.Clear();
        }

        private bool StartThrow(float now)
        {
            var bag = _player._activeBag;
            if (bag == null || !bag.IsAtLeastHalfFull) return false;
            // Si ricalcola a ogni sacco: i cumuli cambiano e possono liberare un punto migliore.
            _badSpots.RemoveAll(s => now >= s.Key);
            if (!FindThrowSpot()) return false;
            Teleport(_throwFeet);
            Vector3 view = _throwAim - (_throwFeet + Vector3.up * 1.5f);
            if (_look == null) _look = UnityEngine.Object.FindObjectOfType<PlayerCameraController>();
            if (_look != null) _look.SnapLookToWorldRotation(Quaternion.LookRotation(view));
            _status = "lancio il sacco";
            _throwStep = 1;
            _wait = now + 0.6f;
            return true;
        }

        private void ThrowFailed(string why)
        {
            _throwMisses++;
            _badSpots.Add(new KeyValuePair<float, Vector3>(Time.unscaledTime + 600f, _throwFeet));
            if (_throwMisses >= 5) { _throwOff = true; _retryThrows = Time.unscaledTime + 600f; }
            Plugin.L.LogWarning("Lancio non riuscito: " + why + (_throwOff ? ". Torno alla consegna a mano" : ""));
        }

        private void ThrowTick(float now)
        {
            _status = "lancio il sacco";
            if (_throwStep == 1)
            {
                _thrown = _player._activeBag;
                if (_thrown == null) { _throwStep = 0; return; }
                IntPtr id = _thrown.Pointer;
                _player.DropByPlayer(0.3f, true);      // con forza zero il gioco lo considera "appoggiato" e lo rifiuta
                Pickup held = _player._pickup;
                if (held != null && held.Pointer == id) { _throwStep = 0; ThrowFailed("il gioco non lascia il sacco da qui"); return; }
                if (!_thrown.HasPlayerThrowStartPosition) _thrown.MarkPlayerThrowStartPosition(_player.transform.position);
                float real = Vector3.Distance(_thrown.PlayerThrowStartPosition, _can.transform.position);
                float offset = Vector3.Distance(_throwFeet, _can.transform.position) - real;
                _throwReward = _config.DistanceSettings.GetReward(real);
                if (Mathf.Abs(offset - _bagOffset) > 0.15f && Mathf.Abs(offset) < 3f)
                {
                    Plugin.L.LogInfo("Distanza misurata dal gioco " + real.ToString("0.00") + "m: scarto " + _bagOffset.ToString("0.00") + " -> " + offset.ToString("0.00") + ", ricalcolo il punto");
                    _bagOffset = offset;
                }
                _throwStep = 2;
                _throwEnd = now + 1f;
                _wait = now + 0.04f;
                return;
            }

            bool consumed = _thrown == null || !_thrown.gameObject.activeInHierarchy || !_thrown.HasPlayerThrowStartPosition;
            if (_throwStep == 2)
            {
                Rigidbody rb = consumed ? null : _thrown.Rigidbody;
                Vector3 v;
                float time;
                if (rb == null || !Ballistic(_thrown.transform.position, _throwAim, _throwAngle, out v, out time))
                {
                    if (now < _throwEnd && !consumed) return;
                    _throwStep = 5;
                    _throwEnd = now;
                    return;
                }
                rb.isKinematic = false;
                rb.useGravity = true;
                rb.linearDamping = 0f;
                rb.linearVelocity = v;
                _throwArrive = now + time;
                _throwSpeed = v.magnitude;
                _nextTrail = now;
                _closest = float.MaxValue;
                _trail = " partenza " + _thrown.transform.position.ToString() + " velocita " + v.ToString() + " tempo " + time.ToString("0.0") + "s |";
                _bags++;
                _throwStep = 3;
                _throwEnd = now + time + 2f;
                return;
            }

            if (consumed)
            {
                _bonus += _throwReward;
                if (_throwStep == 3) _throwMisses = 0;
                Plugin.L.LogInfo("Sacco lanciato n." + _bags + ", bonus " + _throwReward + (_throwStep == 5 ? " (accompagnato)" : ""));
                _thrown = null;
                _throwStep = 0;
                _wait = now + 0.3f;
                return;
            }
            if (_throwStep == 3)
            {
                Vector3 pos = _thrown.transform.position;
                Rigidbody body = _thrown.Rigidbody;
                _closest = Mathf.Min(_closest, Vector3.Distance(pos, _throwAim));
                if (now >= _nextTrail)
                {
                    _nextTrail = now + 0.3f;
                    _bagLayer = _thrown.gameObject.layer;
                    _trail += " " + pos.ToString() + (body != null ? "@" + body.linearVelocity.magnitude.ToString("0") : "");
                }
                // Tiene il sacco sulla parabola che arriva al bersaglio nel tempo previsto.
                float left = _throwArrive - now;
                if (body != null && left > 0.12f)
                {
                    Vector3 v = (_throwAim - pos) / left - Physics.gravity * (0.5f * left);
                    body.linearVelocity = Vector3.ClampMagnitude(v, _throwSpeed * 1.4f);
                }
            }
            if (now < _throwEnd) return;

            if (_throwStep == 3)
            {
                // Mancato: lo fa cadere nel compattatore, cosi il sacco non va perso.
                ThrowFailed("sacco fermo a " + Vector3.Distance(_thrown.transform.position, ThrowTarget()).ToString("0.0") + "m dal bersaglio, strato " + _bagLayer + ", passato a " + _closest.ToString("0.0") + "m;" + _trail);
                Rigidbody rb = _thrown.Rigidbody;
                _thrown.transform.position = ThrowTarget() + Vector3.up * 1.5f;
                if (rb != null) { rb.isKinematic = false; rb.linearVelocity = Vector3.down * 3f; }
                _throwStep = 5;
                _throwEnd = now + 3f;
                return;
            }

            TakeBagBack(now);
        }

        // Ultima risorsa: riprende il sacco in mano e lo consegna normalmente.
        private void TakeBagBack(float now)
        {
            _throwOff = true;
            _retryThrows = now + 600f;
            _throwStep = 0;
            _wait = now + 1.5f;
            if (_thrown == null || !_thrown.gameObject.activeInHierarchy) { _thrown = null; return; }
            Pickup held = _player._pickup;
            if (held != null && held.Pointer == _thrown.Pointer) { _thrown = null; return; }
            Plugin.L.LogWarning("Riprendo il sacco e lo consegno a mano");
            Vector3 at = _thrown.transform.position;
            Teleport(Ground(at, at.y));
            _player.Pick(_thrown, false);
            _thrown = null;
        }

        // Arriva di lato rispetto all oggetto, gia rivolto verso il punto da guardare.
        private void TeleportFacing(Vector3 item, Vector3 away, Vector3 lookAt, float distance)
        {
            away.y = 0f;
            if (away.sqrMagnitude < 0.05f) { away = Origin() - item; away.y = 0f; }
            Vector3 feet = Ground(item, item.y);
            if (away.sqrMagnitude > 0.05f)
            {
                Vector3 dir = away.normalized;
                RaycastHit hit;
                bool blocked = Physics.Raycast(feet + Vector3.up * 1.2f, dir, out hit, distance + 0.4f, _motor._collisionMask.value, QueryTriggerInteraction.Ignore);
                Vector3 side = Ground(item + dir * distance, item.y);
                // Il pezzo deve restare a portata di raccolta.
                if (!blocked && Vector3.Distance(side + Vector3.up * 1.5f, item) < Plugin.Radius.Value - 0.3f) feet = side;
            }
            Teleport(feet);
            try
            {
                if (_look == null) _look = UnityEngine.Object.FindObjectOfType<PlayerCameraController>();
                Vector3 eye = feet + Vector3.up * 1.5f, view = lookAt - eye;
                if (new Vector2(view.x, view.z).magnitude < 0.5f) view = item - eye;
                if (_look != null && view.sqrMagnitude > 0.01f) _look.SnapLookToWorldRotation(Quaternion.LookRotation(view));
            }
            catch (Exception e) { Plugin.L.LogWarning("Sguardo non riuscito: " + e.Message); }
        }

        // Solo estetica: se non riesce, il pilota continua lo stesso.
        private void LookAt(Vector3 point, float duration)
        {
            try
            {
                if (_look == null) _look = UnityEngine.Object.FindObjectOfType<PlayerCameraController>();
                Vector3 dir = point - Origin();
                if (_look != null && dir.sqrMagnitude > 0.01f) _look.AnimateLookToWorldRotation(Quaternion.LookRotation(dir), duration);
            }
            catch (Exception e) { Plugin.L.LogWarning("Sguardo non riuscito: " + e.Message); }
        }

        private void MarkGarage()
        {
            if (_motor == null) _motor = UnityEngine.Object.FindObjectOfType<CharacterControllerMotor>();
            if (_motor == null) return;
            Vector3 p = _motor.transform.position;
            var c = System.Globalization.CultureInfo.InvariantCulture;
            Plugin.Garage.Value = p.x.ToString(c) + "|" + p.y.ToString(c) + "|" + p.z.ToString(c);
            _last = "garage segnato";
            Plugin.L.LogInfo("Garage segnato in " + Plugin.Garage.Value);
        }

        private static bool GaragePoint(out Vector3 p)
        {
            p = Vector3.zero;
            string[] s = (Plugin.Garage.Value ?? "").Split((char)124);
            if (s.Length != 3) return false;
            var c = System.Globalization.CultureInfo.InvariantCulture;
            var f = System.Globalization.NumberStyles.Float;
            float x, y, z;
            if (!float.TryParse(s[0], f, c, out x) || !float.TryParse(s[1], f, c, out y) || !float.TryParse(s[2], f, c, out z)) return false;
            p = new Vector3(x, y, z);
            return true;
        }

        // Quando la scorta e a zero la riempie in un colpo solo, al prezzo del distributore.
        private bool Shop(Project.Code.Core.Services.ParametersService pars, float now)
        {
            int before = pars.GetValue(ParameterType.EnergyBottle);
            if (before > 0 || now < _nextShop) return false;
            if (_vending == null) _vending = UnityEngine.Object.FindObjectOfType<Vending>();
            if (_vending == null) return StopShopping(now, "distributore non trovato");

            float cost = _vending.GetCost();
            int money = pars.GetValue(ParameterType.Money);
            int count = pars.GetUpgradeValueInt(ParameterType.StockLevel) - before;
            if (cost > 0f) count = Math.Min(count, (int)Math.Floor((money - Plugin.Reserve.Value) / cost));
            if (count <= 0) return StopShopping(now, "soldi insufficienti");

            _status = "compro birra";
            int level = pars.GetValue(ParameterType.DrinkLevel);
            var levels = _player._storedDrinkLevels;
            bool aligned = levels != null && levels.Count == before;
            pars.SumParameter(ParameterType.Money, -cost * count);
            pars.SumParameter(ParameterType.EnergyBottle, count);
            if (aligned) for (int i = 0; i < count; i++) levels.Add(level);

            int after = pars.GetValue(ParameterType.EnergyBottle);
            Plugin.L.LogInfo("Comprate " + count + " birre a " + cost + " l una: scorta " + before + " -> " + after
                + ", soldi " + money + " -> " + pars.GetValue(ParameterType.Money));
            if (after <= before) return StopShopping(now, "la scorta non aumenta");
            _wait = now + 0.3f;
            return true;
        }
        private bool StopShopping(float now, string why)
        {
            Plugin.L.LogWarning("Acquisto birra sospeso per 5 minuti: " + why);
            _nextShop = now + 300f;
            return false;
        }

        private static bool IsLoose(JunkPickup p)
        {
            return p != null && !p._isTaken && p.gameObject.activeInHierarchy && p.Data != null && p.Data.Type == EPickupType.Junk;
        }

        private void SetStep(int step, float now, float pause)
        {
            if (step != _step) _stepSince = now;
            _step = step;
            _wait = now + pause;
        }

        // Prende il primo oggetto della lista; false se la lista e vuota.
        private bool StartPick(List<JunkPickup> list, float now, string status)
        {
            while (list.Count > 0)
            {
                JunkPickup p = list[0];
                int tries;
                _pickTries.TryGetValue(p.Pointer, out tries);
                if (!IsLoose(p)) { list.RemoveAt(0); continue; }
                if (tries >= 3)
                {
                    Plugin.L.LogError("Non riesco a prendere " + p.Data.name + " (" + p.Data.JunkType + "): pilota spento, nessun cumulo aperto");
                    SetAuto(false);
                    _last = "oggetto da prendere a mano: " + p.Data.JunkType;
                    return true;
                }
                _pickTries[p.Pointer] = tries + 1;
                _carry = p;
                _dropTries = 0;
                _status = status;
                Vector3 at = p.transform.position;
                TeleportFacing(at, Origin() - at, at, 1.5f);
                // Le carte volano via da sole: basta poco. I rari vanno presi in mano con calma.
                bool quick = p.Data.JunkType == EJunkType.Card || p.Data.JunkType == EJunkType.Part;
                SetStep(1, now, quick ? 0.3f : 0.6f);
                return true;
            }
            return false;
        }

        // Prende carte e rari; i rari vengono portati al garage. Gira anche con l anteprima aperta.
        private void Carry(float now)
        {
            if (now < _wait) return;
            if (now - _stepSince > 20f)
            {
                Plugin.L.LogError("Bloccato al passo " + _step + " con un oggetto: pilota spento");
                SetAuto(false);
                _last = "controlla cosa hai in mano";
                return;
            }
            if (_step == 1)
            {
                if (!IsLoose(_carry)) { SetStep(0, now, 0.2f); return; }
                EJunkType type = _carry.Data.JunkType;
                string name = _carry.Data.name;
                if (!_player.Pick(_carry, false)) { SetStep(0, now, 0.5f); return; }
                Plugin.L.LogInfo("Preso " + type + ": " + name);
                _last = type + ": " + name;
                if (type == EJunkType.Card || type == EJunkType.Part) { _cards++; SetStep(0, now, 0.5f); }
                else SetStep(2, now, 0.8f);
                return;
            }
            if (_step == 2)
            {
                _status = "prendo un oggetto raro";
                if (now >= _nextView)
                {
                    _nextView = now + 0.5f;
                    var view = UnityEngine.Object.FindObjectOfType<ShowingCardView>();
                    if (view != null && view.gameObject.activeInHierarchy) { view.HandleTakePressed(); _wait = now + 1f; return; }
                }
                Pickup held = _player._pickup;
                if (held != null && held.Pointer == _carry.Pointer && _player._pickupReachedHands && !_player._inputService._isUIModeActive)
                    SetStep(3, now, 0.2f);
                return;
            }
            if (_step == 3)
            {
                Vector3 garage;
                if (!GaragePoint(out garage)) { SetAuto(false); _last = "garage non segnato (F9)"; return; }
                _status = "porto in garage";
                _queue.Clear();
                // Prima 8 direzioni dal punto segnato, poi 4 direzioni da ogni posto raggiungibile li intorno.
                Vector3 spot;
                while (!DropSpot(garage, _dropTries, out spot) && _dropTries < MaxDropTries) _dropTries++;
                if (_dropTries >= MaxDropTries) { GarageFull(); return; }
                float yaw = _dropTries < 8 ? _dropTries * 45f : (_dropTries % 4) * 90f + 22f;
                _motor.Teleport(spot + Vector3.up * 0.1f, Quaternion.Euler(0f, yaw, 0f), true);
                SetStep(4, now, _dropTries == 0 ? 0.7f : 0.4f);
                return;
            }
            if (_step == 4)
            {
                _player.DropByPlayer(0.3f, true);
                Pickup held = _player._pickup;
                if (held == null || held.Pointer != _carry.Pointer)
                {
                    _rares++;
                    IntPtr done = _carry.Pointer;
                    _rareList.RemoveAll(p => p == null || p.Pointer == done);
                    _pickTries.Remove(done);
                    Plugin.L.LogInfo("Lasciato in garage: " + _last + (_dropTries > 0 ? " (tentativo " + (_dropTries + 1) + ")" : ""));
                    _carry = null;
                    if (held == null) _player.EnsureBagInHands();
                    SetStep(0, now, 1.2f);
                    return;
                }
                if (++_dropTries >= MaxDropTries) { GarageFull(); return; }
                SetStep(3, now, 0.1f);
            }
        }

        private const int MaxDropTries = 8 + 16 * 4;

        private void GarageFull()
        {
            Plugin.L.LogError("Non c e spazio per posare l oggetto: pilota spento");
            SetAuto(false);
            _last = "garage pieno: posa l oggetto a mano";
        }

        // Punti a 1,3 e 2,6 metri dal garage, solo se non c e un muro o un oggetto in mezzo.
        private bool DropSpot(Vector3 garage, int attempt, out Vector3 spot)
        {
            spot = garage;
            if (attempt < 8) return true;
            int k = (attempt - 8) / 4;
            float radius = k < 8 ? 1.3f : 2.6f;
            Vector3 dir = Quaternion.Euler(0f, (k % 8) * 45f, 0f) * Vector3.forward;
            int mask = _motor._collisionMask.value;
            RaycastHit hit;
            if (Physics.Raycast(garage + Vector3.up * 0.9f, dir, out hit, radius + 0.4f, mask, QueryTriggerInteraction.Ignore)) return false;
            Vector3 above = garage + dir * radius + Vector3.up * 0.9f;
            if (!Physics.Raycast(above, Vector3.down, out hit, 1.6f, mask, QueryTriggerInteraction.Ignore)) return false;
            spot = hit.point;
            return true;
        }

        private static LockZone FindLock()
        {
            foreach (var z in UnityEngine.Object.FindObjectsOfType<LockZone>())
                if (z.gameObject.activeInHierarchy && z.JunkZone != null && !z._isOpen && !z.HasOpenedJunkZone && z.IsAvailable) return z;
            return null;
        }

        // Finita la spazzatura utile: carte, poi rari, poi un nuovo cumulo.
        private void NextJob(float now)
        {
            if (StartPick(_cardList, now, "raccolgo le carte")) return;
            if (_rareList.Count > 0)
            {
                Vector3 garage;
                if (!GaragePoint(out garage)) { _status = "RARI A TERRA: vai in garage e premi F9"; _nextList = now + 5f; return; }
                if (StartPick(_rareList, now, "prendo un oggetto raro")) return;
            }
            if (now < _nextLock) return;
            _nextLock = now + 5f;
            LockZone zone = FindLock();
            if (zone != null)
            {
                if (_openTries >= 3) { Plugin.L.LogError("Il cumulo non si apre: pilota spento"); SetAuto(false); return; }
                _openTries++;
                _status = "apro un nuovo cumulo";
                Plugin.L.LogInfo("Apro il cumulo " + zone.JunkZone.Id);
                _opened++;
                zone.Buy(_player.Character);
                ResetThrows();
                _skip.Clear(); _pickTries.Clear();
                _nextList = now + 6f;
                _wait = now + 6f;
                return;
            }
            RestartPiles(now);
        }

        // Come la porta di Jane: se il gioco considera finiti tutti i cumuli, li rigenera (senza fumetto).
        private void RestartPiles(float now)
        {
            _status = "FINITO: cumuli non ancora rigenerabili";
            var progress = Project.Code.Core.Services.AllServices.Get<JunkZonesProgressService>();
            if (progress == null) return;
            progress.RecalculateZonesCompletion();
            if (progress._hasPendingZonesCompleteComics)
            {
                if (_resets > 0 && _taken == _takenAtReset)
                {
                    Plugin.L.LogError("Cumuli rigenerati ma nessun pezzo raccolto: pilota spento");
                    SetAuto(false);
                    return;
                }
                if (!progress.TryConsumeZonesCompleteComics()) return;
                progress.ResetAllZonesAndLocks();
                ResetThrows();
                _resets++;
                _takenAtReset = _taken;
                _openTries = 0;
                _mapped = false;
                _world.Clear(); _cardList.Clear(); _rareList.Clear(); _skip.Clear(); _pickTries.Clear();
                _nextLock = 0f;
                _nextList = now + 2f;
                _wait = now + 2f;
                _status = "faccio ripartire i cumuli";
                Plugin.L.LogInfo("Cumuli rigenerati, volta n." + _resets);
                return;
            }
            _skip.Clear();
            if (now < _nextReport) return;
            _nextReport = now + 60f;
            string s = "";
            foreach (var z in UnityEngine.Object.FindObjectsOfType<LockZone>(true))
                s += " [" + (z.JunkZone == null ? "?" : z.JunkZone.Id.ToString()) + " aperto=" + z.HasOpenedJunkZone + " pulito=" + z.GetCleanupPercent().ToString("0.0") + "]";
            Plugin.L.LogInfo("Cumuli non rigenerabili:" + s);
        }

        private void Teleport(Vector3 feet)
        {
            _queue.Clear();
            _nextScan = 0f;
            _motor.Teleport(feet, _motor.transform.rotation, true);
        }

        // Cerca la superficie su cui appoggiare i piedi, partendo da poco sopra il punto.
        private Vector3 Ground(Vector3 p, float y)
        {
            RaycastHit hit;
            if (Physics.Raycast(new Vector3(p.x, y + 3f, p.z), Vector3.down, out hit, 8f, _motor._collisionMask.value, QueryTriggerInteraction.Ignore))
                return hit.point + Vector3.up * 0.15f;
            return new Vector3(p.x, y + 0.5f, p.z);
        }

        // Si sposta vicino al prossimo rifiuto utile dentro una zona aperta.
        private void Hop(SessionSave save, float now)
        {
            if (now >= _nextForget) { _nextForget = now + 300f; _skip.Clear(); }
            if (_world.Count == 0)
            {
                if (now < _nextList) { if (_mapped) NextJob(now); else _status = "attendo i cumuli"; return; }
                _nextList = now + 10f;
                _mapped = true;
                _cardList.Clear(); _rareList.Clear();
                int openZones = 0;
                Vector3 garagePoint;
                bool hasGarage = GaragePoint(out garagePoint);
                var areas = new List<Bounds>();
                foreach (var z in UnityEngine.Object.FindObjectsOfType<JunkZoneController>())
                {
                    if (z._isOpening || z._isSpawnInProgress) { _status = "il cumulo si sta aprendo"; _mapped = false; _nextList = now + 2f; return; }
                    if (!z.IsOpen || z.Collider == null) continue;
                    openZones++;
                    Bounds a = z.Collider.bounds;
                    a.Expand(2f);
                    areas.Add(a);
                }
                int total = 0;
                foreach (var p in UnityEngine.Object.FindObjectsOfType<JunkPickup>())
                {
                    if (!IsLoose(p)) continue;
                    total++;
                    Vector3 at = p.transform.position;
                    bool inside = false;
                    foreach (var a in areas) if (a.Contains(at)) { inside = true; break; }
                    if (!inside) continue;
                    EJunkType type = p.Data.JunkType;
                    if (type == EJunkType.Common) { if (!_skip.Contains(p.Pointer)) _world.Add(p); }
                    else if (type == EJunkType.Card || type == EJunkType.Part) _cardList.Add(p);
                    else if (!hasGarage || Vector3.Distance(at, garagePoint) > 6f) _rareList.Add(p);
                }
                Plugin.L.LogInfo("Mappa: zone aperte=" + areas.Count + " rifiuti=" + total + " utili=" + _world.Count + " carte=" + _cardList.Count + " rari=" + _rareList.Count);
                if (_world.Count > 0) _openTries = 0;
                if (_world.Count == 0) { NextJob(now); return; }
            }

            JunkPickup best = null;
            float bestDistance = float.MaxValue;
            Vector3 from = Origin();
            for (int i = _world.Count - 1; i >= 0; i--)
            {
                JunkPickup p = _world[i];
                if (!IsCommon(p) || _skip.Contains(p.Pointer))
                {
                    _world.RemoveAt(i);
                    continue;
                }
                float d = Vector3.Distance(from, p.transform.position);
                if (d < bestDistance) { bestDistance = d; best = p; }
            }
            if (best == null) { _world.Clear(); return; }

            _hopTries = best.Pointer == _hopTarget ? _hopTries + 1 : 1;
            _hopTarget = best.Pointer;
            if (_hopTries > 2) { _skip.Add(best.Pointer); return; }
            _status = "mi sposto";
            Vector3 b = best.transform.position;
            if (_hopTries > 1) Teleport(Ground(b, b.y));      // da lato non ci e arrivato: gli va sopra
            else
            {
                Vector3 center = Vector3.zero;
                int near = 0;
                foreach (var p in _world)
                {
                    Vector3 at = p.transform.position;
                    if (Vector3.Distance(at, b) > 8f) continue;
                    center += at;
                    near++;
                }
                center = near > 0 ? center / near : b;
                TeleportFacing(b, b - center, center, 1.8f);
            }
            _wait = now + 0.35f;
        }

        private void Tick()
        {
            float now = Time.unscaledTime;
            if (_player == null || _ray == null || _achievements == null)
            {
                _status = "in attesa della partita";
                if (now < _nextFind) return;
                _nextFind = now + 2f;
                _player = UnityEngine.Object.FindObjectOfType<PlayerPickupController>();
                _ray = UnityEngine.Object.FindObjectOfType<PlayerRaycastController>();
                _achievements = UnityEngine.Object.FindObjectOfType<AchievementsService>();
                return;
            }

            var input = _player._inputService;
            var pars = _player._parametersService;
            if (input == null || pars == null || Time.timeScale == 0f) return;
            if (_auto && _step > 0) { Carry(now); return; }
            if (!input.CanInput || input._isUIModeActive) { _status = "in pausa (menu)"; return; }
            if (_auto && Autopilot(now)) return;
            if (!_player.CanCollectCommonJunk()) { _status = "prendi in mano un sacco"; return; }
            var bag = _player._activeBag;
            if (bag != null && !bag.HaveSpace) { _status = "SACCO PIENO"; return; }
            if (pars.GetValue(ParameterType.Energy) <= 0) { _status = "ENERGIA FINITA"; return; }
            if (!_player.CanStartCommonPickup()) return;

            SessionSave save = AchievementsService.GetSave();
            if (save == null || save.galleryPickupCounts == null) { _status = "salvataggio non pronto"; return; }
            if (_auto) RefreshMissing(save, now);

            if (_queue.Count == 0)
            {
                if (now < _nextScan) return;
                _nextScan = now + 0.15f;
                Scan(save);
                if (_queue.Count == 0)
                {
                    if (_auto) Hop(save, now); else _status = "niente da raccogliere qui";
                    return;
                }
            }

            JunkPickup item = _queue[0];
            _queue.RemoveAt(0);
            if (!IsCommon(item)) return;
            if (Distance(item) > Plugin.Radius.Value + 1f) return;
            PickupData data = item.Data;
            int before = Count(save, data);
            if (_player.Pick(item, true))
            {
                _taken++;
                _lastPick = now;
                _errors = 0;
                _status = "attiva";
                _last = data.name + ": " + before + " / " + Plugin.Target.Value;
                if (_taken <= 10 || _taken % 100 == 0) Plugin.L.LogInfo("Preso n." + _taken + " " + _last);
            }
        }

        // Solo spazzatura comune: carte, collezionabili, scatole, custodie, parti e cassette restano dove sono.
        private static bool IsCommon(JunkPickup p)
        {
            if (p == null || p._isTaken || !p.gameObject.activeInHierarchy) return false;
            PickupData d = p.Data;
            return d != null && d.Type == EPickupType.Junk && d.JunkType == EJunkType.Common;
        }

        private static int Count(SessionSave save, PickupData data)
        {
            int id = data.GalleryCountId;
            return save.galleryPickupCounts.ContainsKey(id) ? save.galleryPickupCounts[id] : 0;
        }

        private float Distance(JunkPickup p)
        {
            return Vector3.Distance(Origin(), p.transform.position);
        }

        // La telecamera segue sempre il giocatore; il componente potrebbe stare su un oggetto fermo.
        private Vector3 Origin()
        {
            Camera c = _ray._camera;
            if (c == null) c = Camera.main;
            return c != null ? c.transform.position : _player.transform.position;
        }

        private void Scan(SessionSave save)
        {
            string sample = "";
            int rejected = 0, common = 0, hitCount = 0, zones = 0, listed = 0;
            float nearest = float.MaxValue;
            var seen = new HashSet<IntPtr>();
            var found = new List<KeyValuePair<float, JunkPickup>>();
            Action<JunkPickup> consider = p =>
            {
                if (p == null || !seen.Add(p.Pointer)) return;
                if (!IsCommon(p))
                {
                    if (rejected++ < 5 && Time.unscaledTime >= _nextDiag)
                    {
                        PickupData r = p.Data;
                        sample += " [" + p.name + " preso=" + p._isTaken + " tipo=" + (r == null ? "senza dati" : r.JunkType.ToString()) + "]";
                    }
                    return;
                }
                float d = Distance(p);
                if (d < nearest) nearest = d;
                common++;
                if (d > Plugin.Radius.Value) return;
                bool done = Count(save, p.Data) >= Plugin.Target.Value;
                found.Add(new KeyValuePair<float, JunkPickup>(done ? d + 1000f : d, p));
            };

            if (!_physicsBroken)
            {
                try
                {
                    var hits = Physics.OverlapSphere(Origin(), Plugin.Radius.Value, _ray._junkLayerMask.value | _player._pickupLayerMask.value);
                    hitCount = hits.Length;
                    for (int i = 0; i < hits.Length; i++)
                        if (hits[i] != null) consider(hits[i].GetComponentInParent<JunkPickup>());
                }
                catch (Exception e)
                {
                    _physicsBroken = true;
                    Plugin.L.LogWarning("Ricerca fisica non disponibile, uso le liste delle zone: " + e.Message);
                }
            }
            if (found.Count == 0 && !_auto)
            {
                _nextScan = Time.unscaledTime + 1f;
                foreach (var zone in UnityEngine.Object.FindObjectsOfType<JunkZoneController>())
                {
                    if (!zone.IsOpen || zone.JunkPickups == null) continue;
                    var list = zone.JunkPickups;
                    zones++;
                    listed += list.Count;
                    for (int i = 0; i < list.Count; i++) consider(list[i]);
                }
            }

            if (found.Count == 0 && !_auto && Time.unscaledTime >= _nextDiag)
            {
                _nextDiag = Time.unscaledTime + 5f;
                Plugin.L.LogInfo("Diagnosi: colpiti=" + hitCount + " scartati=" + rejected + sample + " comuni=" + common + " zone aperte=" + zones + " in lista=" + listed
                    + " piu vicino=" + (common > 0 ? nearest.ToString("0.0") + "m" : "nessuno")
                    + " telecamera=" + Origin().ToString() + " giocatore=" + _player.transform.position.ToString());
            }

            found.Sort((a, b) => a.Key.CompareTo(b.Key));
            for (int i = 0; i < found.Count && i < 30; i++) _queue.Add(found[i].Value);
        }

        private static readonly string[] Help =
        {
            "COMANDI MOD",
            "F6   Mostra / nascondi comandi",
            "F7   Raccogli intorno a te",
            "F8   Pilota automatico",
            "F9   Segna il garage",
            "F10  Pulisci le carte",
            "F11  Potenzia le carte"
        };

        // Disegna un riquadro a destra e ritorna la posizione subito sotto.
        private float Panel(List<string> lines, float y, float k, int size, float width, bool highlightSecond)
        {
            _style.fontSize = (int)(size * k);
            float h = size * 1.42f * k, x = Screen.width - (width + 20f) * k, height = h * lines.Count + 16f * k;
            GUI.color = new Color(0f, 0f, 0f, 0.72f);
            GUI.DrawTexture(new Rect(x, y, width * k, height), Texture2D.whiteTexture);
            for (int i = 0; i < lines.Count; i++)
            {
                GUI.color = i == 0 ? new Color(0.55f, 0.85f, 1f) : i == 1 && highlightSecond ? new Color(1f, 0.85f, 0.3f) : Color.white;
                GUI.Label(new Rect(x + 14f * k, y + 8f * k + h * i, (width - 20f) * k, h), Testi.Tr(lines[i]), _style);
            }
            GUI.color = Color.white;
            return y + height + 10f * k;
        }

        public void OnGUI()
        {
            if (_hudBroken) return;
            bool upgradePanel = _upgrading || (!_on && !_cleaning && Time.unscaledTime < _panelUntil);
            bool active = _on || _cleaning || upgradePanel;
            if (!active && !Plugin.ShowHelp.Value) return;
            try
            {
                float k = Mathf.Max(1f, Screen.height / 1080f), y = 20f * k;
                if (_style == null)
                {
                    _style = new GUIStyle(GUI.skin.label);
                    _style.fontStyle = FontStyle.Bold;
                    _style.wordWrap = false;
                }
                if (active)
                {
                    var lines = new List<string>();
                    lines.Add(upgradePanel ? "POTENZIAMENTO CARTE  -  F11" : _cleaning ? "PULIZIA CARTE  -  F10 ferma" : _auto ? "PILOTA AUTOMATICO  -  F8 ferma" : "RACCOLTA  -  F7 ferma");
                    lines.Add(_status);
                    lines.Add(_last);
                    if (upgradePanel) lines.Add("Scambi fatti " + _upgraded);
                    else if (_cleaning) lines.Add("Carte finite " + _cleaned);
                    else lines.Add("Pezzi " + _taken + (_auto ? "   Sacchi " + _bags + "   Birre " + _beers : ""));
                    if (_auto) lines.Add("Carte " + _cards + "   Rari " + _rares + "   Cumuli " + _opened);
                    if (_auto && _bonus > 0) lines.Add("Bonus lanci " + _bonus);
                    y = Panel(lines, y, k, 24, 560f, true);
                }
                if (_auto && _missing != null) y = Panel(_missing, y, k, 18, 460f, false);
                if (Plugin.ShowHelp.Value) Panel(new List<string>(Help), y, k, 18, 400f, false);
            }
            catch (Exception e)
            {
                _hudBroken = true;
                Plugin.L.LogWarning("Scritta a schermo non disponibile: " + e.Message);
            }
        }
    }
}