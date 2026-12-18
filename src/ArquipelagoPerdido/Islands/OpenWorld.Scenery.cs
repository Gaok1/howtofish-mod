using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ArquipelagoPerdido.Util;
using HarmonyLib;
using UnityEngine;

namespace ArquipelagoPerdido.Islands
{
    /// <summary>
    /// Pecas das cenas de ilha do jogo que guardam "a ilha" num estatico (a ultima carregada ganha). Com todas as ilhas
    /// no mundo ao mesmo tempo cada uma precisa valer na propria ilha: grama, passos, roleta, caca-niquel e um NPC com
    /// ID repetido.
    /// </summary>
    internal static partial class OpenWorld
    {
        // ------------------------------------------------------------------ grama e plantinhas (DecorationManager)

        // InstanceManager.ReplaceBatches troca os lotes por tipo: cada ilha que entrava apagava a grama das outras.
        // Aqui os lotes de todas as ilhas carregadas sao juntados por tipo.
        private static readonly List<DecorationManager> Decor = new List<DecorationManager>();
        internal static int DecorCount => Decor.Count(d => d);
        internal static bool HasDecor(DecorationManager d) => Decor.Contains(d);
        internal static int CasinoCount => Casinos.Count(c => c);
        internal static int SlotCount => Slots.Keys.Count(m => m);
        private static readonly HashSet<string> DecorNames = new HashSet<string>();

        [HarmonyPatch(typeof(DecorationManager), "SendBatchesToInstanceManager")]
        private static class DecorSend
        {
            private static bool Prefix(DecorationManager __instance, bool enable)
            {
                if (!Application.isPlaying) return true;
                try
                {
                    if (enable && !Decor.Contains(__instance)) Decor.Add(__instance);
                    RebuildDecor();
                }
                catch (Exception e) { Plugin.L.LogError("[mundo] grama: " + e); }
                return false;
            }
        }

        // o OnDisable do jogo desliga a grama do estatico _instance (a ultima ilha), nao a do proprio objeto
        [HarmonyPatch(typeof(DecorationManager), "OnDisable")]
        private static class DecorOff
        {
            private static bool Prefix(DecorationManager __instance)
            {
                if (!Application.isPlaying) return true;
                Decor.Remove(__instance);
                try { RebuildDecor(); }
                catch (Exception e) { Plugin.L.LogError("[mundo] grama: " + e); }
                return false;
            }
        }

        private static void RebuildDecor()
        {
            Decor.RemoveAll(d => !d);
            bool on = R.GetStatic<bool>(typeof(DecorationManager), "_staticRenderDecorations");
            var merged = new Dictionary<string, List<List<Matrix4x4>>>();
            foreach (var d in Decor)
            {
                if (!R.Get<bool>(typeof(DecorationManager), d, "_batchesSplit")) continue;
                foreach (var type in R.Get<Array>(typeof(DecorationManager), d, "_decorationTypes"))
                {
                    string name = R.Get<string>(type, "InstanceName");
                    DecorNames.Add(name);
                    if (!merged.TryGetValue(name, out var list)) merged[name] = list = new List<List<Matrix4x4>>();
                    if (!on) continue;
                    foreach (var batch in R.Get<List<List<Matrix4x4>>>(type, "SplitBatches"))
                        list.Add(new List<Matrix4x4>(batch));
                }
            }
            foreach (var name in DecorNames)
                InstanceManager.ReplaceBatches(name, merged.TryGetValue(name, out var l) ? l : new List<List<Matrix4x4>>());
        }

        // ------------------------------------------------------------------ som dos passos (SurfaceManager)

        private static readonly List<SurfaceManager> Surfaces = new List<SurfaceManager>();

        [HarmonyPatch(typeof(SurfaceManager), "Awake")]
        private static class SurfaceAwake
        {
            private static void Postfix(SurfaceManager __instance)
            {
                Surfaces.RemoveAll(s => !s);
                Surfaces.Add(__instance);
            }
        }

        [HarmonyPatch(typeof(SurfaceManager), "GetIslandStepSoundName")]
        private static class SurfaceStep
        {
            private static bool Prefix(Transform surfaceTransform, ref string __result)
            {
                if (!surfaceTransform) return true;
                foreach (var s in Surfaces)
                {
                    if (!s) continue;
                    if (R.Get<Dictionary<Transform, string>>(typeof(SurfaceManager), s, "_stepSounds").TryGetValue(surfaceTransform, out var name))
                    {
                        __result = name;
                        return false;
                    }
                }
                return true;
            }
        }

        // ------------------------------------------------------------------ NPC com ID repetido

        /// <summary>
        /// O Grillmaster aparece na ilha 3 e na 4 com o mesmo ID (4). NPCManager guarda um NPC por ID (TryAdd): com as
        /// duas ilhas no mundo o segundo nao falava. O da ilha 4 (cena 4) passa a ser o 250, igual em todo peer.
        /// </summary>
        [HarmonyPatch(typeof(NPC), "Awake")]
        private static class NpcId
        {
            private const byte Twin = 4, TwinScene = 4, NewId = 250;

            private static void Prefix(NPC __instance)
            {
                if (__instance.gameObject.scene.buildIndex == TwinScene && R.Get<byte>(typeof(NPC), __instance, "_id") == Twin)
                    R.Set(typeof(NPC), __instance, "_id", NewId);
            }
        }

        // ------------------------------------------------------------------ roleta (LocalCasino)

        private static readonly List<LocalCasino> Casinos = new List<LocalCasino>();
        private static CasinoBox betBox, scanningBox;

        /// <summary>Setter.SetSingleInstance destruia a roleta da ilha carregada antes: cada ilha agora mantem a sua.</summary>
        [HarmonyPatch(typeof(LocalCasino), "Awake")]
        private static class CasinoAwake
        {
            private static void Prefix() => LocalCasino.Instance = null;

            private static void Postfix(LocalCasino __instance)
            {
                Casinos.RemoveAll(c => !c);
                if (!Casinos.Contains(__instance)) Casinos.Add(__instance);
            }
        }

        private static LocalCasino NearestCasino(Vector3 pos)
        {
            LocalCasino best = null;
            float bestD = float.MaxValue;
            foreach (var c in Casinos)
            {
                if (!c) continue;
                float d = (c.transform.position - pos).sqrMagnitude;
                if (d < bestD) { bestD = d; best = c; }
            }
            return best;
        }

        // Cada CasinoBox (uma por roleta) mandava a lista de itens dela a cada FixedUpdate: a caixa vazia de outra ilha
        // zerava a aposta. Agora a primeira caixa com itens fica com a aposta ate esvaziar, e a roleta dela e a que gira.
        [HarmonyPatch(typeof(CasinoBox), "FixedUpdate")]
        private static class BoxScan
        {
            private static void Prefix(CasinoBox __instance) => scanningBox = __instance;
            private static Exception Finalizer(Exception __exception) { scanningBox = null; return __exception; }
        }

        [HarmonyPatch(typeof(CasinoManager), nameof(CasinoManager.SetBetItems))]
        private static class BoxBet
        {
            private static bool Prefix(List<Item> allItems)
            {
                var box = scanningBox;
                if (!box) return true;
                if (betBox && betBox != box) return false; // a aposta esta em outra mesa
                if (allItems == null || allItems.Count == 0)
                {
                    if (betBox == box) betBox = null;
                    return true;
                }
                if (betBox != box)
                {
                    betBox = box;
                    var casino = NearestCasino(box.transform.position);
                    if (casino) LocalCasino.Instance = casino;
                }
                return true;
            }
        }

        /// <summary>A cada quadro: fora da mesa com aposta, a roleta "do jogo" e a mais perto do jogador local.</summary>
        internal static void FrameTick()
        {
            var p = Player.LocalPlayer;
            if (Casinos.Count < 2 || !p || !p.Transform) return;
            bool server = Server.Instance && Server.Instance.IsServerInitialized;
            if (server && (betBox || CasinoManager.IsBetting)) return;
            var c = NearestCasino(p.Transform.position);
            if (c && LocalCasino.Instance != c) LocalCasino.Instance = c;
        }

        // ------------------------------------------------------------------ caca-niquel (SlotMachine)

        /// <summary>Estado que o SlotMachine guarda em estaticos no Awake (premios, braco, tamanhos), por maquina.</summary>
        private sealed class SlotState
        {
            public Item[] Items;
            public bool ExcludeBoat;
            public Transform Target;
            public float MostRight, Inactive;
            public Vector2 RollHolder;
            public Vector3 Arm;
        }

        private static readonly Dictionary<SlotMachine, SlotState> Slots = new Dictionary<SlotMachine, SlotState>();
        private static readonly Type SMach = typeof(SlotMachine);

        [HarmonyPatch(typeof(SlotMachine), "Awake")]
        private static class SlotAwake
        {
            private static void Postfix(SlotMachine __instance)
            {
                try
                {
                    foreach (var dead in Slots.Keys.Where(k => !k).ToList()) Slots.Remove(dead);
                    Slots[__instance] = new SlotState
                    {
                        Items = SlotMachine.AvailableItems,
                        ExcludeBoat = SlotMachine.ExcludeBoat,
                        Target = SlotMachine.SlotDestroyTarget,
                        MostRight = R.GetStatic<float>(SMach, "_mostRightPos"),
                        Inactive = R.GetStatic<float>(SMach, "_inactiveStuffHeight"),
                        RollHolder = R.GetStatic<Vector2>(SMach, "_defaultRollHolderSize"),
                        Arm = R.GetStatic<Vector3>(SMach, "_armOrigRot"),
                    };
                }
                catch (Exception e) { Plugin.L.LogError("[mundo] caca-niquel: " + e); }
            }
        }

        private static void UseSlot(SlotMachine m)
        {
            if (!m || R.GetStatic<SlotMachine>(SMach, "_instance") == m || !Slots.TryGetValue(m, out var st)) return;
            R.SetStatic(SMach, "_instance", m);
            R.SetProp(SMach, null, "AvailableItems", st.Items);
            R.SetProp(SMach, null, "ExcludeBoat", st.ExcludeBoat);
            R.SetProp(SMach, null, "SlotDestroyTarget", st.Target);
            R.SetStatic(SMach, "_mostRightPos", st.MostRight);
            R.SetStatic(SMach, "_inactiveStuffHeight", st.Inactive);
            R.SetStatic(SMach, "_defaultRollHolderSize", st.RollHolder);
            R.SetStatic(SMach, "_armOrigRot", st.Arm);
        }

        // servidor: o item caiu nesta maquina, entao os premios sorteados sao os dela
        [HarmonyPatch(typeof(SlotMachine), "OnTriggerStay")]
        private static class SlotTrigger
        {
            private static void Prefix(SlotMachine __instance)
            {
                if (!SlotMachine.IsRolling) UseSlot(__instance);
            }
        }

        // todo peer: a animacao roda na maquina mais perto de quem jogou
        [HarmonyPatch(typeof(SlotMachine), nameof(SlotMachine.Roll))]
        private static class SlotRoll
        {
            private static void Prefix(Player roller)
            {
                if (!roller || !roller.Transform || Slots.Count < 2) return;
                SlotMachine best = null;
                float bestD = float.MaxValue;
                foreach (var m in Slots.Keys)
                {
                    if (!m) continue;
                    float d = (m.transform.position - roller.Transform.position).sqrMagnitude;
                    if (d < bestD) { bestD = d; best = m; }
                }
                UseSlot(best);
            }
        }

        // ------------------------------------------------------------------ chefe sem ninguem perto

        /// <summary>
        /// O jogo tira o chefe quando nao sobra jogador vivo. Com gente viva em outra ilha isso nunca acontecia: vale
        /// quem esta perto da luta (Content.BossFx.FightRadius).
        /// </summary>
        [HarmonyPatch(typeof(BossManager), "OnPlayerCountChange")]
        private static class BossAlone
        {
            private static bool Prefix(BossManager __instance)
            {
                var boss = BossManager.Boss;
                if (!__instance.IsServerInitialized || !boss || PlayerManager.AlivePlayers.Count == 0) return true;
                if (Content.BossFx.NearbyAlive(boss.transform.position).Count > 0) return true;
                Plugin.L.LogInfo("[mundo] chefe sem ninguem vivo perto: sai da luta");
                boss.DestroyItem(0);
                return false;
            }
        }

        // ------------------------------------------------------------------ fim de jogo no Vulcao

        /// <summary>
        /// O cliente que termina o jogo no Vulcao manda SendFinishGame, e o servidor so aceita com a ilha ativa = 4. Com
        /// cada um numa ilha, a ativa pode ser outra: vale ter alguem no Vulcao.
        /// </summary>
        [HarmonyPatch(typeof(Server), "RpcLogic___SendFinishGame___2166136261")]
        private static class FinishOnVolcano
        {
            private const byte Volcano = 4;

            private static bool Prefix()
            {
                if (OnlineIslandManager.ActiveIsland == Volcano || !Loaded.TryGetValue(Volcano, out var v) || !SomeoneNear(v)) return true;
                if (EndGameManager.Instance) EndGameManager.Instance.ServerFinishGame();
                return false;
            }
        }
    }
}
