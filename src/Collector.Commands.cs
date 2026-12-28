using System.IO;

namespace KotamonAutopilot
{
    // Commands from the file BepInEx\autopilot-commands.txt, one per line, run one after the other:
    // clean, upgrade, packs, sell, sell value, forecast, autopilot on, autopilot off, stop. See tools\send-command.ps1.
    public partial class Collector
    {
        private const int MaxCommands = 10;

        private readonly Queue<string> _commands = new Queue<string>();     // still to do
        private string _command;            // the current one, or null
        private bool _commandStarted;
        private float _commandSince, _nextCommandCheck;
        private string _commandResult = ""; // written by each job when it ends, for the log

        private void RunCommands(float now)
        {
            if (now >= _nextCommandCheck)
            {
                _nextCommandCheck = now + 1f;
                // Commands must also work while another window is in front.
                if (!Application.runInBackground) Application.runInBackground = true;
                ReadCommandFile();
            }

            if (_command == null)
            {
                if (_commands.Count == 0) return;
                _command = _commands.Dequeue();
                _commandStarted = false;
                _commandSince = now;
            }

            if (!_commandStarted) { if (CanStartCommand(now)) StartCommand(); }
            else if (!IsCommandRunning()) FinishCommand(_commandResult);
        }

        // Reads the file and deletes it, so that each command runs only once.
        private void ReadCommandFile()
        {
            string file = Path.Combine(Paths.BepInExRootPath, "autopilot-commands.txt");
            if (!File.Exists(file)) return;
            string[] lines = File.ReadAllLines(file);
            File.Delete(file);
            foreach (string line in lines)
            {
                string command = line.Trim().ToLowerInvariant();
                if (command == "" || _commands.Count >= MaxCommands) continue;
                switch (command)
                {
                    case "stop":
                        StopEverything();
                        break;
                    case "clean":
                    case "upgrade":
                    case "packs":
                    case "sell":
                    case "sell value":
                    case "forecast":
                    case "autopilot on":
                    case "autopilot off":
                        _commands.Enqueue(command);
                        break;
                    default:
                        Plugin.Logger.LogWarning("Unknown command: " + (command.Length > 40 ? command.Substring(0, 40) : command));
                        continue;
                }
                Plugin.Logger.LogInfo("Command received: " + command);
            }
        }

        // Drops the queue and stops the current job. The autopilot is turned off as a command,
        // because it must first finish with the bag or the item in its hands.
        private void StopEverything()
        {
            _commands.Clear();
            if (_cleaning) AskToStopCleaning("stopped by a command", null);
            if (_upgrading) StopUpgrade("stopped by a command");
            if (_selling) StopSelling("stopped by a command");
            if (_buyingPacks) _stopPacks = true;
            _commands.Enqueue("autopilot off");
        }

        // Waits for the right moment; gives up if it doesn't come.
        private bool CanStartCommand(float now)
        {
            float waited = now - _commandSince;

            // Never interrupt a bag in the air, a rare item in hand or another job.
            bool handsBusy = _autopilot && (_carryStep != CarryStep.None || _throwStep != ThrowStep.None);
            if (_cleaning || _upgrading || _buyingPacks || _selling || handsBusy)
            {
                if (waited > 300f) FinishCommand("not started: still busy");
                return false;
            }

            var player = _player != null ? _player : UnityObject.FindObjectOfType<PlayerPickupController>();
            if (player == null || player._inputService == null)
            {
                if (waited < 10f) return false;
                _commands.Clear();
                FinishCommand("not started: no game loaded, other commands dropped");
                return false;
            }

            bool menuOpen = !player._inputService.CanInput || player._inputService._isUIModeActive;
            if (menuOpen && _command != "autopilot off")
            {
                if (waited > 20f) FinishCommand("not started: a menu is open");
                return false;
            }
            return true;
        }

        private void StartCommand()
        {
            Plugin.Logger.LogInfo("Command started: " + _command);
            _commandStarted = true;
            _commandResult = "";
            switch (_command)
            {
                case "clean":
                    StartCleaning();
                    if (!_cleaning) FinishCommand("not started: table not found");
                    break;
                case "packs":
                    StartPacks();
                    if (!_buyingPacks) FinishCommand("not started: shop not found");
                    break;
                case "upgrade":
                    StartUpgrade();
                    if (!_upgrading) FinishCommand("not started: " + _status);
                    break;
                case "sell":
                    StartSelling();
                    if (!_selling) FinishCommand("not started: " + _status);
                    break;
                case "sell value":
                    FinishCommand(SaleValue());
                    break;
                case "forecast":
                    FinishCommand(Forecast());
                    break;
                case "autopilot on":
                    SetAutopilot(true);
                    FinishCommand("ok");
                    break;
                case "autopilot off":
                    StopCollecting();
                    FinishCommand("ok");
                    break;
            }
        }

        private bool IsCommandRunning()
        {
            return _command == "clean" && _cleaning || _command == "upgrade" && _upgrading || _command == "packs" && _buyingPacks || _command == "sell" && _selling;
        }

        private void FinishCommand(string result)
        {
            if (_command == null) return;
            Plugin.Logger.LogInfo("Command finished: " + _command + " (" + result + ")" + (_commands.Count > 0 ? ", still to do " + _commands.Count : ""));
            _command = null;
        }
    }
}
