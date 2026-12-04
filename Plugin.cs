using System.Runtime.CompilerServices;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Logging;
using HarmonyLib;

namespace StabbyMcStabface
{
    [BepInPlugin(Guid, Name, Version)]
    // Soft dependency only so that, if it is installed, it is already listed when Awake looks for it.
    [BepInDependency(DualWielderGuid, BepInDependency.DependencyFlags.SoftDependency)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "wubarrk.stabbymcstabface";
        public const string Name = "StabbyMcStabface";
        public const string Version = "0.1.2";

        internal const string DualWielderGuid = "RustyMods.DualWielder";

        internal static ManualLogSource Log;

        /// <summary>False when DualWielder is installed: both patch the same methods, so Stabby leaves the game alone.</summary>
        internal static bool Active { get; private set; }

        private readonly Harmony _harmony = new Harmony(Guid);

        private void Awake()
        {
            Log = Logger;

            StabbyConfig.Init(Config);
            // Sync before the stand-down: the version check is what a server relies on, whatever else is installed.
            StabbySync.Init(Config);

            if (Chainloader.PluginInfos.ContainsKey(DualWielderGuid))
            {
                Log.LogWarning($"{Name} stands down: RustyMods DualWielder is installed and both change the same game methods. " +
                               "Remove DualWielder to use StabbyMcStabface.");
                return;
            }

            _harmony.PatchAll(typeof(Plugin).Assembly);
            // bind the private game members now, so a renamed one fails at start (and on a server) rather than mid-fight
            RuntimeHelpers.RunClassConstructor(typeof(Refs).TypeHandle);
            StabbyLocalization.Setup();     // after PatchAll, so every later language switch gets the words too
            StabbyConfig.HandRulesChanged += Patches.Hands.MarkRulesChanged;
            Active = true;
            Log.LogInfo($"{Name} {Version} loaded");
        }

        private void Update()
        {
            StabbySync.Tick();
        }

        private void OnDestroy()
        {
            _harmony.UnpatchSelf();
        }
    }
}
