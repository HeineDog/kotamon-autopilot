namespace KotamonAutopilot
{
    // Entry point of the mod: BepInEx creates this class when the game starts.
    // It reads the settings and adds the Collector component, which does all the work.
    [BepInPlugin("heinedog.kotamon.autopilot", "Kotamon Autopilot", "3.15.2")]
    public class Plugin : BasePlugin
    {
        // Writes to BepInEx\LogOutput.log.
        internal static ManualLogSource Logger;

        // Settings, saved in BepInEx\config\heinedog.kotamon.autopilot.cfg.
        internal static ConfigEntry<float> Radius;
        internal static ConfigEntry<int> Target;
        internal static ConfigEntry<bool> ShowHelp;
        internal static ConfigEntry<bool> ThrowBags;
        internal static ConfigEntry<bool> CommandFile;
        internal static ConfigEntry<string> Garage;
        internal static ConfigEntry<int> Reserve;
        internal static ConfigEntry<int> Card;

        public override void Load()
        {
            Logger = Log;
            Radius = Config.Bind("Collecting", "Radius", 4f, "Collecting distance from the player, in metres");
            Target = Config.Bind("Collecting", "Target", 1000, "Items per type needed for the achievement");
            ShowHelp = Config.Bind("Display", "ShowControls", true, "Show the list of controls (F5 in game)");
            ThrowBags = Config.Bind("Autopilot", "ThrowBags", true, "Throw bags from the spot with the best bonus instead of handing them in");
            CommandFile = Config.Bind("Autopilot", "CommandFile", false, "Also take commands from BepInEx\\autopilot-commands.txt, even in the background");
            Garage = Config.Bind("Autopilot", "Garage", "", "Spot where rare items are dropped (F9 in game)");
            Reserve = Config.Bind("Autopilot", "MoneyReserve", 0, "Money not to spend on beer");
            Card = Config.Bind("Cards", "MarkedCard", 0, "Card to forecast (F9 on a card opened in the album), 0 for none");
            AddComponent<Collector>();
            Logger.LogInfo("Ready: F4 sell spare cards, F5 controls, F6 card packs, F7 collect, F8 autopilot, F9 mark the garage or an album card, F10 clean cards, F11 upgrade cards");
        }
    }
}
