// Into a world (own, or a local test server) without the menus, a clear flat spot, and the reset each check starts from.
// Ported from ThunderFeet's src/WorldEntry.cs (EnsureCharacter, EnterWorld, Face); the join follows DDPlaytest's
// (FACTS "Joining a PASSWORD server for real").
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Splatform;
using UnityEngine;

namespace StabbyAutoTest
{
    public partial class AutoTest
    {
        const string WorldName = "StabbyAutoTest";
        const string WorldSeed = "StabbyTest01";
        const string CharacterFile = "stabbyautotest";

        static Vector3 Origin, Fwd = Vector3.forward;
        static bool spotFound;

        static PlayerProfile EnsureCharacter(string file)
        {
            var profile = new PlayerProfile(file, FileHelpers.FileSource.Local);
            if (!profile.Load())
            {
                profile = new PlayerProfile(file, FileHelpers.FileSource.Local);
                profile.SetName("Stabtester");
            }
            profile.m_firstSpawn = false;
            profile.Save();
            return profile;
        }

        static bool PlayerReady() =>
            Player.m_localPlayer != null && ZoneSystem.instance != null && ZoneSystem.instance.IsActiveAreaLoaded() && !Player.m_localPlayer.IsTeleporting();

        IEnumerator EnterWorld()
        {
            inWorld = false;
            var profile = EnsureCharacter(CharacterFile);
            Game.SetProfile(profile.GetFilename(), profile.m_fileSource);
            SaveSystem.ClearWorldListCache(true);

            global::World world;
            if (SaveSystem.TryGetSaveByName(WorldName, SaveDataType.World, out var save) && !save.IsDeleted)
            {
                world = global::World.LoadWorld(save);
                if (world.m_dataError != global::World.SaveDataError.None)
                {
                    Result("FAIL", "load world", $"{WorldName}: data error {world.m_dataError}");
                    yield break;
                }
            }
            else
            {
                world = new global::World(WorldName, WorldSeed) { m_fileSource = FileHelpers.FileSource.Local };
                SaveSystem.SetSaveNumber(0u);
                world.SaveWorldFWLData(DateTime.Now);
                Log($"world {WorldName} created (seed {WorldSeed})");
            }

            FejdStartup.instance.m_world = world;
            ZNet.m_onlineBackend = OnlineBackendType.Steamworks;
            ZNet.SetServer(true, false, false, world.m_name, "", world);
            ZNet.ResetServerHost();
            FejdStartup.instance.LoadMainScene();

            float t0 = Time.realtimeSinceStartup;
            yield return WaitFor(PlayerReady, 900f);
            if (!waitOk)
            {
                Result("FAIL", "spawn", "no player in a loaded world within 900 s");
                yield break;
            }
            Result("PASS", "spawn", $"player in the world after {Time.realtimeSinceStartup - t0:0} s");
            yield return Sec(8f);
            Settle();
            inWorld = Player.m_localPlayer != null;
        }

        /// <summary>The test character cannot die or be noticed; clear noon, so screenshots can be read.</summary>
        static void Settle()
        {
            Player p = Player.m_localPlayer;
            if (p == null) return;
            p.SetGodMode(true);
            p.SetGhostMode(true);
            drive = true;
            if (EnvMan.instance != null)
            {
                EnvMan.instance.m_debugTimeOfDay = true;
                EnvMan.instance.m_debugTime = 0.5f;
                EnvMan.instance.m_debugEnv = "Clear";
            }
        }

        static float Ground(Vector3 p) => ZoneSystem.instance.GetGroundHeight(p);

        static Vector3 OnGround(Vector3 p) => new Vector3(p.x, Ground(p), p.z);

        /// <summary>A dry, nearly flat spot near the start with nothing solid within 3.5 m.</summary>
        IEnumerator FindSpot()
        {
            Player p = Player.m_localPlayer;
            Vector3 start = p.transform.position;
            float water = ZoneSystem.instance.m_waterLevel;
            int solid = LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "vehicle");
            Vector3 best = start;
            spotFound = false;
            foreach (float r in new[] { 0f, 8f, 16f, 28f, 45f, 70f })
            {
                for (int k = 0; k < 16 && !spotFound; k++)
                {
                    float a = k * Mathf.PI / 8f;
                    Vector3 c = start + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r;
                    float h = Ground(c);
                    if (h < water + 1f) continue;
                    bool flat = true;
                    for (int j = 0; j < 8 && flat; j++)
                    {
                        float b = j * Mathf.PI / 4f;
                        Vector3 q = c + new Vector3(Mathf.Cos(b), 0f, Mathf.Sin(b)) * 3f;
                        if (Mathf.Abs(Ground(q) - h) > 0.45f) flat = false;
                    }
                    if (!flat || Physics.CheckSphere(new Vector3(c.x, h + 4.1f, c.z), 3.5f, solid, QueryTriggerInteraction.Ignore)) continue;
                    spotFound = true;
                    best = c;
                }
                if (spotFound) break;
            }
            Origin = OnGround(best) + Vector3.up * 0.2f;
            Fwd = Vector3.forward;
            if (Vector3.Distance(start, Origin) > 1.5f)
            {
                p.TeleportTo(Origin, Quaternion.LookRotation(Fwd), false);
                yield return null;
                yield return WaitFor(() => !p.IsTeleporting() && ZoneSystem.instance.IsActiveAreaLoaded(), 60f);
                yield return Sec(3f);
            }
            Origin = p.transform.position;
            Face(Fwd);
            Note("test spot", $"{(spotFound ? "flat and clear" : "no clear spot found, using the start")} at ({Origin.x:0}, {Origin.y:0}, {Origin.z:0})");
        }

        static void Face(Vector3 dir)
        {
            Player p = Player.m_localPlayer;
            if (p == null || dir.sqrMagnitude < 1e-6f) return;
            var flat = new Vector3(dir.x, 0f, dir.z).normalized;
            p.m_lookYaw = Quaternion.LookRotation(flat);
            p.m_lookPitch = 0f;
            p.SetLookDir(flat);
            p.transform.rotation = Quaternion.LookRotation(flat);
        }

        static readonly List<GameObject> spawned = new List<GameObject>();

        static GameObject PlacePiece(string prefabName, Vector3 pos, Quaternion rot)
        {
            GameObject prefab = ZNetScene.instance.GetPrefab(prefabName);
            if (prefab == null) throw new Exception("no prefab " + prefabName);
            GameObject go = UnityEngine.Object.Instantiate(prefab, pos, rot);
            Piece piece = go.GetComponent<Piece>();
            try
            {
                if (piece != null)
                    piece.SetCreator(P.GetPlayerID(), PlatformManager.DistributionPlatform.LocalUser.PlatformUserID);
                go.GetComponent<WearNTear>()?.OnPlaced();
            }
            catch (Exception e) { Log("SetCreator: " + e.Message); }
            spawned.Add(go);
            return go;
        }

        static void RemoveSpawned()
        {
            foreach (GameObject go in spawned)
                if (go != null) ZNetScene.instance.Destroy(go);
            spawned.Clear();
        }

        /// <summary>Empty hands, empty inventory, the run's own settings, standing on the test spot.</summary>
        static IEnumerator Reset()
        {
            ReleaseInputs();
            RestoreSettings();
            if (InventoryGui.IsVisible()) InventoryGui.instance.Hide();
            if (Hud.IsPieceSelectionVisible()) Hud.HidePieceSelection();
            if (GameCamera.instance != null) GameCamera.instance.enabled = true;
            yield return Idle(0.1f);
            P.m_actionQueue.Clear();
            P.m_hiddenRightItem = null;
            P.m_hiddenLeftItem = null;
            P.UnequipAllItems();
            yield return null;
            yield return null;
            P.UnequipAllItems();
            P.GetInventory().RemoveAll();
            P.SetupEquipment();
            RemoveSpawned();
            if (Vector3.Distance(P.transform.position, Origin) > 0.3f)
            {
                P.transform.position = Origin;
                P.m_body.position = Origin;
                P.m_body.linearVelocity = Vector3.zero;
            }
            Face(Fwd);
            P.m_skills.Clear();
            P.AddStamina(1000f);
            yield return Sec(0.5f);
        }

        // ------------------------------------------------------------------------------------------ relog

        /// <summary>The real thing: log out (the character is saved), back to the menu, and into the same world again.</summary>
        IEnumerator Relog()
        {
            ReleaseInputs();
            RemoveTarget();
            RemoveSpawned();
            drive = false;
            inWorld = false;
            Game.instance.Logout(true, true);
            yield return WaitFor(() => ZNet.instance == null && FejdStartup.instance != null, 180f);
            if (!waitOk)
            {
                Result("FAIL", "relog: back to the menu", "the main menu did not come back within 180 s");
                yield break;
            }
            yield return Sec(5f);
            yield return EnterWorld();
        }

        // ------------------------------------------------------------------------------------------ joining the local test server

        internal sealed class JoinResult
        {
            public bool Spawned;
            public string Status = "", ErrorText = "";
        }

        IEnumerator Join(JoinResult r)
        {
            int port = int.TryParse(Environment.GetEnvironmentVariable("STABBY_AUTOTEST_PORT"), out int pt) ? pt : 2560;
            string password = Environment.GetEnvironmentVariable("STABBY_AUTOTEST_PASSWORD") ?? "";
            var profile = EnsureCharacter(CharacterFile + "mp");
            Game.SetProfile(profile.GetFilename(), profile.m_fileSource);
            // the password the handshake sends is FejdStartup.ServerPassword (normally from +password)
            AccessTools.PropertySetter(typeof(FejdStartup), "ServerPassword").Invoke(null, new object[] { password });
            ZNet.m_onlineBackend = OnlineBackendType.Steamworks;
            ZNet.SetServer(false, false, false, "", "", null);
            ZNet.SetServerHost("127.0.0.1", port, OnlineBackendType.Steamworks);
            Log($"joining 127.0.0.1:{port}");
            FejdStartup.instance.LoadMainScene();
            yield return WaitFor(() => FejdStartup.instance == null, 60f);
            if (!waitOk) Log("join: the menu scene did not unload within 60 s");

            yield return WaitFor(() => PlayerReady() || (FejdStartup.instance != null && FejdStartup.instance.m_connectionFailedPanel != null
                                                         && FejdStartup.instance.m_connectionFailedPanel.activeInHierarchy), 300f);
            yield return Sec(2f);
            r.Status = ZNet.GetConnectionStatus().ToString();
            r.Spawned = PlayerReady();
            if (!r.Spawned && FejdStartup.instance != null && FejdStartup.instance.m_connectionFailedPanel.activeInHierarchy)
                r.ErrorText = FejdStartup.instance.m_connectionFailedError.text.Replace("\n", " / ");
            Log($"join: spawned {r.Spawned}, status {r.Status}, message '{r.ErrorText}'");
        }
    }
}
