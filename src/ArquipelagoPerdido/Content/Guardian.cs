using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// 1.2.4: criatura guardia que a coleta solta (moreias do coral, piranhas da pimenteira). E o peixe do jogo (ou do mod)
    /// de verdade, com o ataque dele, mas nao deixa corpo: morta, some no anfitriao em VanishAfterDeath (sem corpo para
    /// vender, para a missao do cozinheiro ou para o restaurante; sem isso a coleta virava fazenda de dinheiro). Viva, some
    /// sozinha depois de MaxLife, para as que fugiram nao se acumularem. Morta, nao entra no inventario; nao vai para o save
    /// (do mundo nem do jogador).
    /// So existe no anfitriao (quem cria e quem destroi criatura e o servidor).
    /// </summary>
    internal sealed class Guardian : MonoBehaviour
    {
        /// <summary>Morta: some depois disto (o spec pede ate 0,5 s).</summary>
        internal const float VanishAfterDeath = 0.25f;
        /// <summary>Viva e solta: some depois disto.</summary>
        internal const float MaxLife = 180f;
        /// <summary>Velocidade do empurrao inicial (sem voo balistico).</summary>
        internal const float Push = 3.5f;

        /// <summary>Guardias vivas (ou ainda nao apagadas) neste anfitriao; para o QA.</summary>
        internal static readonly List<Guardian> Spawned = new List<Guardian>();
        /// <summary>Quantas guardias de cada chave ja nasceram neste anfitriao; para o QA.</summary>
        internal static readonly Dictionary<string, int> Spawns = new Dictionary<string, int>();

        internal Item Item { get; private set; }
        internal string SpawnName;
        private float _bornAt, _deadAt = -1f;
        private bool _gone;

        private static bool IsHost => Server.Instance && Server.Instance.IsServerInitialized;

        /// <summary>
        /// Anfitriao: cria a criatura 'spawnName' (chave de GameInfo._nameToSpawnable: "arqmoreia", "piranha"...) em 'pos',
        /// como o WeaponPowers.Blast (Instantiate e Spawn). flight = 0: sai nadando em linha reta para 'target';
        /// flight > 0: voo balistico que chega em 'target' em 'flight' segundos (a piranha que pula da agua no jogador).
        /// Devolve null no cliente ou se a criatura nao existir.
        /// </summary>
        internal static Guardian Spawn(string spawnName, Vector3 pos, Vector3 target, float flight = 0f)
        {
            if (!IsHost || string.IsNullOrEmpty(spawnName)) return null;
            Item prefab = null;
            try { prefab = GameInfo.GetSpawnable(spawnName); } catch { }
            // o Item.Creature so e preenchido no Awake, que nao roda no prefab: a piranha do jogo caia aqui
            if (!(prefab is Creature))
            {
                Plugin.L.LogWarning($"[tempero] guardia '{spawnName}' nao achada em GameInfo._nameToSpawnable");
                return null;
            }
            try
            {
                var to = target - pos;
                var look = new Vector3(to.x, 0f, to.z);
                var it = Object.Instantiate(prefab, pos, look.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(look) : Quaternion.identity);
                var g = it.gameObject.AddComponent<Guardian>();
                g.SpawnName = spawnName;
                Server.Instance.Spawn(it.gameObject);
                if (it.RigidbodySync) it.RigidbodySync.StartSimulateLocal();
                if (it.Rig)
                {
                    if (flight > 0.05f)
                    {
                        float T = flight;
                        it.Rig.linearVelocity = new Vector3(to.x / T, to.y / T + 0.5f * -Physics.gravity.y * T, to.z / T);
                    }
                    else it.Rig.linearVelocity = to.sqrMagnitude > 1e-4f ? to.normalized * Push : Vector3.zero;
                }
                Spawns[spawnName] = (Spawns.TryGetValue(spawnName, out var n) ? n : 0) + 1;
                Plugin.L.LogInfo($"[tempero] guardia {spawnName} em {pos}");
                return g;
            }
            catch (Exception e)
            {
                Plugin.L.LogWarning($"[tempero] guardia {spawnName}: {e.Message}");
                return null;
            }
        }

        private void Awake()
        {
            Item = GetComponent<Item>();
            _bornAt = Time.time;
            Spawned.Add(this);
        }

        private void OnDestroy() => Spawned.Remove(this);

        private void Update()
        {
            if (_gone || !IsHost || !Item || Item.IsDestroying || Item.IsDeinitializing || !Item.IsServerInitialized) return;
            var cr = Item.Creature;
            if (cr && cr.IsDead)
            {
                if (_deadAt < 0f) _deadAt = Time.time;
                if (Time.time - _deadAt >= VanishAfterDeath) Vanish("morta");
                return;
            }
            if (Time.time - _bornAt > MaxLife && !Item.SyncedHolder && !Item.Holder && !Item.IsInInventory) Vanish("tempo");
        }

        private void Vanish(string why)
        {
            _gone = true;
            Plugin.L.LogInfo($"[tempero] guardia {SpawnName} some ({why})");
            Item.DestroyItem((byte)DestroyReason.Immediate);
        }

        /// <summary>Guardia nao vai para o save do mundo (morta ou viva): carregada de volta, viraria peixe comum vendavel.</summary>
        [HarmonyPatch(typeof(SaveManager), "CanSaveWorldItem")]
        private static class NotSaved
        {
            private static void Postfix(Item item, ref bool __result)
            {
                if (__result && item && item.GetComponent<Guardian>()) __result = false;
            }
        }

        /// <summary>
        /// Guardia morta nao entra no inventario. Guardada, o jogo desativa o objeto (Item.PutInInventory), o Update para e
        /// ela nao some mais: ficava no inventario e voltava do save como peixe comum vendavel. Aqui o corpo continua ativo
        /// no anfitriao (so ele tem o componente; no cliente o jogo segue igual) e o Update o apaga no tempo dele. A viva
        /// segue o jogo: viva nao se vende, nao vai para o save (NotSavedWithPlayer) e, segurada de novo e morta, some.
        /// </summary>
        [HarmonyPatch(typeof(Item), nameof(Item.PutInInventory))]
        private static class NoInventory
        {
            private static bool Prefix(Item __instance) =>
                !__instance || !__instance.Creature || !__instance.Creature.IsDead || !__instance.GetComponent<Guardian>();
        }

        /// <summary>
        /// Reforco: guardia que mesmo assim esteja na lista do inventario (o anfitriao registra o slot antes do
        /// PutInInventory) ou na mao nao vai para o save do jogador. Sai da copia que o SaveInventory monta para o
        /// SavePlayer. Trocar por SavedItem vazio no ItemToSavedItem nao serve: o LoadFromSave nao confere o Exists do
        /// inventario, e o vazio (ID 0, slot 0) viraria o item 0 no slot 0 ou, sem esse ID, pararia de carregar o resto.
        /// </summary>
        [HarmonyPatch(typeof(SaveManager), nameof(SaveManager.SavePlayer))]
        private static class NotSavedWithPlayer
        {
            private static void Prefix(ref Item heldItem, Dictionary<byte, Item> slotToItem) => StripFromSave(ref heldItem, slotToItem);
        }

        /// <summary>Tira as guardias do item da mao e dos slots que vao para o save; devolve quantas tirou (o QA confere).</summary>
        internal static int StripFromSave(ref Item heldItem, Dictionary<byte, Item> slotToItem)
        {
            int n = 0;
            if (heldItem && heldItem.GetComponent<Guardian>()) { heldItem = null; n++; }
            if (slotToItem != null)
            {
                List<byte> drop = null;
                foreach (var kv in slotToItem)
                    if (kv.Value && kv.Value.GetComponent<Guardian>()) (drop ??= new List<byte>()).Add(kv.Key);
                if (drop != null) { foreach (var slot in drop) slotToItem.Remove(slot); n += drop.Count; }
            }
            if (n > 0) Plugin.L.LogInfo($"[tempero] {n} guardia(s) fora do save do jogador");
            return n;
        }
    }
}
