using System;
using System.Collections.Generic;
using System.Linq;
using ArquipelagoPerdido.Assets;
using ArquipelagoPerdido.Islands;
using ArquipelagoPerdido.Util;
using FishNet.Object;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// A missao do aviao na Geleira. Helio Asa-Torta (NPC 221) monta um aviao anfibio na oficina da praia e precisa
    /// forrar as asas com PENAS DE CORUJA: a pena da Coruja-das-Neves tem cristais de gelo nas barbas, e leve, nao
    /// encharca, nao congela e nao rasga no Cortante (o vento do norte que congelou a asa de lona dele).
    ///
    /// Regra: a Coruja derrotada solta 6 penas de geada (item 251, brilham e tilintam no chao e boiam na agua). O Helio
    /// pede 6: largue cada pena aos pes dele (como os peixes das outras missoes). A contagem e salva por save. Na sexta
    /// ele entrega as chaves e o aviao aparece na agua, na ponta da rampa da oficina. Depois de liberado a Coruja solta
    /// so 1 pena (trofeu). Falar com ele com o aviao longe e vazio faz ele ir buscar (volta para a rampa).
    /// </summary>
    internal static class AviaoMissao
    {
        internal const byte NpcId = 221;
        internal const byte PenaId = 251;
        internal const int PenasPedidas = 6;
        internal const string ModeloPena = "item_pena_coruja";
        internal const string ModeloOficina = "prop_hangar_aviao";

        // Oficina na Geleira, no espaco da ilha (mesmas coordenadas dos marcadores do island_geleira.htfm).
        // Escolhida pelo Astra num trecho livre da praia com mar aberto na frente da rampa (ver BRIEF_aviao.md).
        internal static Vector3 OficinaLocal = new Vector3(39.45f, 0f, -21.34f);
        internal static float OficinaRotY = 90f;

        // Pista de gelo flutuante (110 x 16 m, topo a +0,6 m) no leste da ilha, eixo norte-sul (Astra, fase 2):
        // a Geleira nao tem trecho plano comprido para pousar nos esquis.
        internal const string ModeloPista = "prop_pista_gelo";
        internal static Vector3 PistaLocal = new Vector3(70f, 0f, 51f);
        internal static float PistaRotY = 0f;

        /// <summary>Cabeceiras da pista no mundo (pela posicao da ilha, sem depender dela estar carregada).</summary>
        internal static bool Pista(out Vector3 ini, out Vector3 fim)
        {
            ini = fim = Vector3.zero;
            if (!Htfm.Exists(ModeloPista)) return false;
            var m = Htfm.Load(ModeloPista);
            if (!m.TryMarker("pista_ini", out var a) || !m.TryMarker("pista_fim", out var b)) return false;
            var r = Quaternion.Euler(0f, PistaRotY, 0f);
            ini = RaizGeleira() + PistaLocal + r * a.Pos;
            fim = RaizGeleira() + PistaLocal + r * b.Pos;
            return true;
        }

        internal static Item PenaPrefab;
        private static NPCQuest _qPenas, _qDepois;
        private static NPC _helio;
        private static GameObject _inacabado;
        private static Transform _oficina;

        // ------------------------------------------------------------------ onde fica

        private static Vector3 RaizGeleira()
        {
            var g = ModIslands.ById.TryGetValue(41, out var d) ? d.WorldPos : new Vector3(-1100f, 0f, 1200f);
            return new Vector3(g.x, ModIslands.WaterY, g.z);
        }

        private static HtfmMarker MarcaOficina(string nome)
        {
            if (!Htfm.Exists(ModeloOficina)) return null;
            return Htfm.Load(ModeloOficina).TryMarker(nome, out var m) ? m : null;
        }

        private static Vector3 NaOficina(Vector3 local) => RaizGeleira() + OficinaLocal + Quaternion.Euler(0f, OficinaRotY, 0f) * local;

        /// <summary>Pose do aviao pronto: marcador aviao_spawn da oficina (na agua, nariz para o mar).</summary>
        internal static void PoseDaRampa(out Vector3 pos, out Quaternion rot)
        {
            var m = MarcaOficina("aviao_spawn");
            var local = m != null ? m.Pos : new Vector3(0f, 0f, 16f);
            float ry = m != null ? m.rotY : 0f;
            pos = NaOficina(local);
            pos.y = ModIslands.WaterY;
            rot = Quaternion.Euler(0f, OficinaRotY + ry, 0f);
        }

        /// <summary>
        /// Depois de uma batida o Helio reboca o aviao para a ilha mais perto: na agua, ao lado do ponto do barco
        /// (SpawnManager de cada ilha carregada) ou na rampa da oficina, o que estiver mais perto. Nao depende de qual
        /// ilha e a "atual" (funciona com todas as ilhas carregadas ao mesmo tempo).
        /// </summary>
        internal static void PoseIlhaMaisPerto(Vector3 de, out Vector3 pos, out Quaternion rot)
        {
            PoseDaRampa(out pos, out rot);
            float melhor = Plano(pos - de);
            foreach (var sm in Object.FindObjectsByType<SpawnManager>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                Transform barco = null;
                try { barco = R.Get<Transform>(typeof(SpawnManager), sm, "_boatSpawnPoint"); } catch { }
                if (!barco) continue;
                var fr = barco.forward; fr.y = 0f;
                if (fr.sqrMagnitude < 1e-4f) fr = Vector3.forward;
                fr.Normalize();
                var lado = Vector3.Cross(Vector3.up, fr);
                foreach (var cand in new[] { barco.position + lado * 14f, barco.position - lado * 14f, barco.position + fr * 16f })
                {
                    var c = cand;
                    float agua = WaterManager.GetWaterHeight(c);
                    if (Physics.Raycast(c + Vector3.up * 30f, Vector3.down, out var hit, 60f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore) && hit.point.y > agua - 2.5f)
                        continue;   // raso ou terra: tenta outro lado
                    float d = Plano(c - de);
                    if (d < melhor) { melhor = d; pos = new Vector3(c.x, ModIslands.WaterY, c.z); rot = Quaternion.LookRotation(fr, Vector3.up); }
                    break;
                }
            }
        }

        private static float Plano(Vector3 v) => new Vector2(v.x, v.z).magnitude;

        /// <summary>Em terra, na frente do Helio.</summary>
        internal static Vector3 PontoDoHelio()
        {
            var m = MarcaOficina("npc_mecanico");
            var local = m != null ? m.Pos + m.Rot * Vector3.forward * 2f : new Vector3(0f, 1.5f, 2f);
            var p = NaOficina(local);
            if (Physics.Raycast(p + Vector3.up * 3f, Vector3.down, out var hit, 8f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore)) return hit.point;
            return p;
        }

        // ------------------------------------------------------------------ pena (item)

        public static int RegistrarPena(Dictionary<byte, Item> allItems, Dictionary<byte, Item> idTo, Dictionary<string, Item> nameTo, Action<NetworkObject> addNet)
        {
            if (!nameTo.TryGetValue("pufferfishfin", out var fin) || !fin)
            {
                Plugin.L.LogWarning("[aviao] barbatana do jogo nao achada: sem pena de coruja");
                return 0;
            }
            var it = Holder.Clone(fin, "ArqPenaCoruja");
            R.Set(typeof(Item), it, "_id", PenaId);
            R.Set(typeof(Item), it, "_worth", 0);
            R.Set(typeof(Item), it, "_currency", Currency.Dollar);
            R.Set(typeof(Item), it, "_nameLocalized", ModText.Make("Pena de Coruja", "Owl Feather"));
            ModText.ItemNames[PenaId] = ("Pena de Coruja", "Owl Feather");
            R.SetProp(typeof(Item), it, nameof(Item.IsQuestItem), false);
            SpiceItems.ApplyModel(it, ModeloPena, "PenaCoruja", "aviao", 1.6f);   // ~0,9 m: trofeu visivel de longe
            // a pena brilha no chao (luz fria) e tilinta de tempos em tempos: facil de achar depois da luta
            var luz = new GameObject("ArqPenaLuz");
            luz.transform.SetParent(it.transform, false);
            var l = luz.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(0.5f, 0.9f, 1f);
            l.range = 7f;
            l.intensity = 2.2f;
            l.shadows = LightShadows.None;
            it.gameObject.AddComponent<PenaBrilho>();
            PenaPrefab = it;
            ModContent.WarnIfTaken(allItems, PenaId, "PenaCoruja");
            allItems[PenaId] = it;
            idTo[PenaId] = it;
            nameTo[it.name.ToLower()] = it;
            var nob = it.GetComponent<NetworkObject>();
            if (nob) addNet(nob);
            Plugin.L.LogInfo("[aviao] pena de coruja registrada (item 251)");
            return 1;
        }

        /// <summary>Anfitriao: a Coruja morreu. 6 penas em volta (1 se o aviao ja foi liberado).</summary>
        internal static void SoltarPenas(Vector3 pos)
        {
            if (!AviaoRede.Servidor || !PenaPrefab) return;
            int n = AviaoSave.Liberado ? 1 : PenasPedidas;
            for (int i = 0; i < n; i++)
            {
                float ang = (i + UnityEngine.Random.value * 0.5f) * Mathf.PI * 2f / n;
                var dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                var at = pos + dir * 0.8f + Vector3.up * (0.6f + 0.15f * i);
                var it = Object.Instantiate(PenaPrefab, at, Quaternion.Euler(0f, ang * Mathf.Rad2Deg, 0f));
                Server.Instance.Spawn(it.gameObject);
                it.RigidbodySync.StartSimulateLocal();
                it.Rig.linearVelocity = dir * UnityEngine.Random.Range(1.5f, 3f) + Vector3.up * 3.5f;
            }
            Plugin.L.LogInfo($"[aviao] a Coruja soltou {n} penas em {pos}");
        }

        /// <summary>Todo mundo: aviso no chat quando a Coruja cai (a morte do chefe roda em todos os clientes).</summary>
        [HarmonyPatch(typeof(BossManager), "OnBossDeath")]
        private static class AvisoDasPenas
        {
            private static void Prefix()
            {
                try
                {
                    var b = BossManager.Boss;
                    if (!b || b.ID != 214) return;
                    if (AviaoRede.TemEstado && AviaoRede.Atual.Liberado) return;
                    ChatManager.ChatMessage(ModText.Pick(
                        "<b>A Coruja soltou penas de geada!</b> Elas brilham no chão e na água. Leve ao Hélio, na oficina da praia.",
                        "<b>The Owl dropped frost feathers!</b> They glow on the ground and in the water. Take them to Helio at the beach workshop."));
                }
                catch (Exception e) { Plugin.L.LogWarning("[aviao] aviso das penas: " + e.Message); }
            }
        }

        // ------------------------------------------------------------------ oficina, NPC e aviao inacabado

        private static NPCQuest NovaQuest(string nome, QuestType tipo, LocalizedLines linhas)
        {
            var q = ScriptableObject.CreateInstance<NPCQuest>();
            q.name = nome;
            Object.DontDestroyOnLoad(q);
            R.Set(q, "_questItems", PenaPrefab ? new List<Item> { PenaPrefab } : new List<Item>());
            R.Set(q, "_onlyCreatures", false);
            R.Set(q, "_totalItems", (byte)PenasPedidas);
            R.Set(q, "_baitToReceive", (BaitInfo)null);
            R.Set(q, "_type", tipo);
            // na mao do Helio no fim: as chaves (modelo da fase 2) ou, sem ele, uma pena
            Mesh malha = null;
            if (Htfm.Exists("item_chave_aviao")) malha = Htfm.Load("item_chave_aviao").Combined(1f, null, false);
            else if (PenaPrefab) malha = R.Get<Mesh>(typeof(Item), PenaPrefab, "_mesh");
            R.Set(q, "_interactableMesh", malha);
            R.Set(q, "_linesLocalized", linhas.Falas);
            R.Set(q, "_onItemReceivedLinesLocalized", linhas.Recebeu);
            R.Set(q, "_onQuestCompletedLinesLocalized", linhas.Completou);
            R.Set(q, "_holdingItemLinesLocalized", linhas.Segurando);
            R.Set(q, "_alreadyCompletedLinesLocalized", linhas.Falas);
            return q;
        }

        private sealed class LocalizedLines
        {
            public UnityEngine.Localization.LocalizedString[] Falas, Recebeu, Completou, Segurando;
        }

        private static UnityEngine.Localization.LocalizedString[] L(params (string, string)[] l) => ModText.Lines(l);

        private static void CriarQuests()
        {
            if (_qPenas) return;
            _qPenas = NovaQuest("ArqQuest_aviao", QuestType.GiveBait, new LocalizedLines
            {
                Falas = L(("Hélio Asa-Torta, mecânico. Aquele mastro no gelo era o meu barco. Agora é um avião... quase.", "Helio Crookwing, mechanic. That mast stuck in the ice was my boat. Now it's a plane... almost."),
                          ("O Cortante congela qualquer asa de lona. Já caí no lago duas vezes.", "The Cutter wind freezes any canvas wing. I've crashed into the lake twice."),
                          ("Só pena da Coruja-das-Neves aguenta: tem cristal de gelo nas barbas. É leve, não molha, não congela e não rasga.", "Only Snow Owl feathers hold up: they grow ice crystals in the barbs. Light, waterproof, freeze-proof, tear-proof."),
                          ("Derrota a Coruja e me traz as penas dela. Com 6 penas eu forro a asa, e o avião fica com você.", "Beat the Owl and bring me her feathers. With 6 I can cover the wing, and the plane is yours.")),
                Recebeu = L(("Olha esse brilho! Nem o vento passa por isso.", "Look at that shine! Not even the wind gets through."),
                            ("Mais uma pro forro da asa.", "Another one for the wing.")),
                Completou = L(("Asa forrada! Pega as chaves: ela tá na água, na ponta da rampa. Cuidado que ela puxa pra esquerda.", "Wing's done! Take the keys: she's on the water at the end of the ramp. Careful, she pulls left.")),
                Segurando = L(("Pega as chaves! Tão geladas, mas são suas.", "Take the keys! They're freezing, but they're yours.")),
            });
            _qDepois = NovaQuest("ArqQuest_aviao_depois", QuestType.Nothing, new LocalizedLines
            {
                Falas = L(("Decola com meio flap: deixa correr até uns 85 por hora e puxa de leve.", "Take off with half flaps: let her run to about 85 km/h and pull gently."),
                          ("O sino tocou e ela tremeu? É estol: nariz pra baixo e motor!", "Bell ringing and she's shaking? That's a stall: nose down and full power!"),
                          ("Pouso na água: flap todo, devagar, nariz um pouco pra cima. De nariz ela capota.", "Water landing: full flaps, slow, nose slightly up. Nose first and she flips."),
                          ("Na neve ela pousa de esqui e escorrega um bocado. Não tem freio, tem fé.", "On snow she lands on skis and slides a good while. No brakes, just faith."),
                          ("Largou ela longe? Fala comigo que eu busco.", "Left her somewhere far? Talk to me and I'll fetch her.")),
                Recebeu = L(("Valeu!", "Thanks!")),
                Completou = L(("Valeu!", "Thanks!")),
                Segurando = L(("Pega as chaves! Tão geladas, mas são suas.", "Take the keys! They're freezing, but they're yours.")),
            });
        }

        /// <summary>Geleira montando (todas as maquinas): oficina, Helio e o aviao inacabado.</summary>
        internal static void Montar(IslandBuild b)
        {
            try
            {
                CriarQuests();
                var raiz = new GameObject("ArqOficinaAviao").transform;
                raiz.SetParent(b.Root, false);
                raiz.localPosition = OficinaLocal;
                raiz.localRotation = Quaternion.Euler(0f, OficinaRotY, 0f);
                _oficina = raiz;
                int level = LayerMask.NameToLayer("Level");
                if (Htfm.Exists(ModeloOficina))
                {
                    var mesh = Htfm.Spawn(Htfm.Load(ModeloOficina), raiz, level);
                    foreach (var col in mesh.GetComponentsInChildren<Collider>(true)) col.gameObject.tag = "Level";
                    var amb = ModSounds.Get("aviao_oficina");
                    if (amb)
                    {
                        var s = mesh.AddComponent<AudioSource>();
                        s.clip = amb; s.loop = true; s.spatialBlend = 1f; s.volume = 0.35f;
                        s.rolloffMode = AudioRolloffMode.Linear; s.minDistance = 4f; s.maxDistance = 28f;
                        s.outputAudioMixerGroup = ModSounds.FxGroup();
                        s.playOnAwake = true;
                    }
                }
                else Plugin.L.LogWarning("[aviao] oficina (prop_hangar_aviao) ausente: so o Helio");

                // pista de gelo (chao do jogo: Level, como as placas de gelo da ilha)
                if (Htfm.Exists(ModeloPista))
                {
                    var pista = new GameObject("ArqPistaGelo").transform;
                    pista.SetParent(b.Root, false);
                    pista.localPosition = PistaLocal;
                    pista.localRotation = Quaternion.Euler(0f, PistaRotY, 0f);
                    var pm = Htfm.Spawn(Htfm.Load(ModeloPista), pista, level);
                    foreach (var col in pm.GetComponentsInChildren<Collider>(true)) col.gameObject.tag = "Level";
                }

                // aviao inacabado (some quando o aviao e liberado)
                string inac = Htfm.Exists("aviao_inacabado") ? "aviao_inacabado" : AviaoModelo.Escolher();
                if (!string.IsNullOrEmpty(inac))
                {
                    var m = MarcaOficina("aviao_inacabado");
                    var go = Htfm.Spawn(Htfm.Load(inac), raiz, 0);
                    go.name = "ArqAviaoInacabado";
                    go.transform.localPosition = m != null ? m.Pos : new Vector3(0f, 1.2f, -4f);
                    go.transform.localRotation = m != null ? m.Rot : Quaternion.identity;
                    _inacabado = go;
                    _inacabado.SetActive(!(AviaoRede.TemEstado && AviaoRede.Atual.Liberado));
                }

                // Helio
                var molde = IslandContent.TemplateNpc("Grillmaster NPC");
                if (!molde) { Plugin.L.LogWarning("[aviao] sem molde de NPC"); return; }
                var mm = MarcaOficina("npc_mecanico");
                var npc = Object.Instantiate(molde, raiz, false);
                npc.name = "ArqNPC_" + NpcId;
                npc.transform.localPosition = mm != null ? mm.Pos : new Vector3(0f, 1.5f, 0f);
                npc.transform.localRotation = mm != null ? mm.Rot : Quaternion.identity;
                R.Set(npc, "_id", NpcId);
                bool liberado = AviaoRede.TemEstado && AviaoRede.Atual.Liberado;
                R.Set(npc, "_quests", new List<NPCQuest> { liberado ? _qDepois : _qPenas });
                NpcSkins.Apply(npc.gameObject, NpcSkins.ModelFor(NpcId));
                _helio = npc;
                Plugin.L.LogInfo($"[aviao] oficina montada na Geleira em {OficinaLocal} (Helio, {(liberado ? "aviao liberado" : "aviao inacabado")})");
            }
            catch (Exception e) { Plugin.L.LogError("[aviao] oficina: " + e); }
        }

        /// <summary>O estado do anfitriao mudou: aviao inacabado some/volta; falas do Helio trocam (fora do "segurando").</summary>
        internal static void EstadoMudou()
        {
            bool lib = AviaoRede.TemEstado && AviaoRede.Atual.Liberado;
            if (_inacabado) _inacabado.SetActive(!lib);
            TrocarFalas();
        }

        private static void TrocarFalas()
        {
            if (!_helio || !NPCManager.Instance) return;
            bool lib = AviaoRede.TemEstado && AviaoRede.Atual.Liberado;
            var quests = R.Get<List<NPCQuest>>(typeof(NPC), _helio, "_quests");
            if (quests == null || quests.Count == 0) return;
            var quer = lib ? _qDepois : _qPenas;
            if (quests[0] == quer) return;
            if (NPCManager.Instance.NpcIsHoldingItem(NpcId)) return;   // espera pegarem as chaves
            quests[0] = quer;
        }

        internal static void Tick()
        {
            if (_helio) TrocarFalas();
        }

        // ------------------------------------------------------------------ ganchos da missao

        /// <summary>Ao nascer, o Helio do anfitriao lembra quantas penas ja recebeu neste save.</summary>
        [HarmonyPatch(typeof(NPC), "Awake")]
        private static class LembrarPenas
        {
            private static void Postfix(NPC __instance)
            {
                try
                {
                    if (R.Get<byte>(typeof(NPC), __instance, "_id") != NpcId || !AviaoRede.Servidor) return;
                    var prog = R.Get<byte[]>(typeof(NPC), __instance, "_serverProgressions");
                    if (prog != null && prog.Length > 0 && !AviaoSave.Liberado) prog[0] = (byte)Mathf.Clamp(AviaoSave.Penas, 0, PenasPedidas - 1);
                }
                catch (Exception e) { Plugin.L.LogWarning("[aviao] penas salvas: " + e.Message); }
            }
        }

        [HarmonyPatch(typeof(NPC), "OnQuestProgression")]
        private static class ContarPenas
        {
            private static void Prefix(NPC __instance, byte questIndex, out int __state)
            {
                __state = -1;
                try
                {
                    if (__instance.ID != NpcId || !AviaoRede.Servidor) return;
                    var prog = R.Get<byte[]>(typeof(NPC), __instance, "_serverProgressions");
                    if (prog != null && questIndex < prog.Length) __state = prog[questIndex];
                }
                catch { }
            }

            private static void Postfix(NPC __instance, byte questIndex, int __state)
            {
                try
                {
                    if (__state < 0 || __instance.ID != NpcId) return;
                    var prog = R.Get<byte[]>(typeof(NPC), __instance, "_serverProgressions");
                    int depois = prog != null && questIndex < prog.Length ? prog[questIndex] : __state;
                    if (depois == __state) return;   // nao contou (segurando as chaves)
                    int total = __state + 1;
                    Plugin.L.LogInfo($"[aviao] Helio recebeu a pena {total}/{PenasPedidas}");
                    if (total >= PenasPedidas)
                    {
                        AviaoRede.Liberar(true);
                        AviaoMissao.Fanfarra();
                    }
                    else
                    {
                        AviaoSave.GravarPenas(total);
                        AviaoRede.PenasMudaram();
                    }
                }
                catch (Exception e) { Plugin.L.LogError("[aviao] contar pena: " + e); }
            }
        }

        private static void Fanfarra()
        {
            Plugin.L.LogInfo("[aviao] missao cumprida: aviao liberado");
        }

        /// <summary>"Pegar as chaves do aviao" na mao do Helio.</summary>
        [HarmonyPatch(typeof(QuestInteractable), nameof(QuestInteractable.SetQuest))]
        private static class TextoDasChaves
        {
            private static void Postfix(QuestInteractable __instance, NPCQuest quest)
            {
                if (!quest || (quest != _qPenas && quest != _qDepois)) return;
                R.Set(typeof(QuestInteractable), __instance, "_hoverString",
                    ModText.Pick("Pegar as chaves do avião", "Take the plane keys") + "\n" + SpriteManager.GetPickUpInput());
            }
        }

        [HarmonyPatch(typeof(QuestInteractable), nameof(QuestInteractable.Interact))]
        private static class PegouAsChaves
        {
            private static void Postfix(QuestInteractable __instance)
            {
                var q = R.Get<NPCQuest>(typeof(QuestInteractable), __instance, "_quest");
                if (!q || (q != _qPenas && q != _qDepois)) return;
                ModSounds.PlayAt("aviao_desbloqueio", __instance.transform.position, 1f);
                ChatManager.ChatMessage(ModText.Pick(
                    "<b>O avião é seu!</b> Está na água, na ponta da rampa da oficina. Olhe para o cockpit e aperte E.",
                    "<b>The plane is yours!</b> She's on the water at the end of the workshop ramp. Look at the cockpit and press E."));
            }
        }

        /// <summary>Falar com o Helio com o aviao longe e vazio: ele vai buscar.</summary>
        [HarmonyPatch(typeof(NPCManager), nameof(NPCManager.ServerOnClientSpokeToNpc))]
        private static class VaiBuscar
        {
            private static void Postfix(byte npcID)
            {
                try
                {
                    if (npcID != NpcId || !AviaoRede.Servidor || !AviaoSave.Liberado || AviaoRede.Ocupado) return;
                    PoseDaRampa(out var rampa, out _);
                    if (Vector3.Distance(AviaoRede.PosServidor, rampa) < 30f) return;
                    AviaoRede.ResgatarNaRampa();
                }
                catch (Exception e) { Plugin.L.LogWarning("[aviao] buscar: " + e.Message); }
            }
        }
    }

    /// <summary>Pena no chao: a luz pulsa e um tilintar de cristal toca de vez em quando (some na mao/inventario).</summary>
    internal sealed class PenaBrilho : MonoBehaviour
    {
        private Light _luz;
        private Item _item;
        private float _prox, _fase;

        private void Start()
        {
            _luz = GetComponentInChildren<Light>(true);
            _item = GetComponent<Item>();
            _fase = UnityEngine.Random.value * 6f;
            _prox = Time.time + UnityEngine.Random.Range(1f, 4f);
        }

        private void Update()
        {
            bool solta = _item && !_item.Holder;
            if (_luz)
            {
                _luz.enabled = solta;
                _luz.intensity = 1.2f + 0.6f * Mathf.Sin(Time.time * 2.2f + _fase);
            }
            if (solta && Time.time >= _prox)
            {
                _prox = Time.time + UnityEngine.Random.Range(4f, 7f);
                var lp = Player.LocalPlayer;
                if (lp && Vector3.Distance(lp.Transform.position, transform.position) < 25f)
                    ModSounds.PlayAt("aviao_pena", transform.position, 0.6f, AudioDistance.Short);
            }
        }
    }
}
