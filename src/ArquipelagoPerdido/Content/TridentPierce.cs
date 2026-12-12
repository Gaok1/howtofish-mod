using System;
using System.Collections.Generic;
using System.Linq;
using ArquipelagoPerdido.Util;
using HarmonyLib;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Estocada perfurante do tridente: quando o golpe chega (fim do avanco), varre um volume largo (4,5 m x 0,7 m de
    /// raio) a partir da camera e acerta ate 4 criaturas na fila, contando o alvo que o jogo acertou.
    /// A cadeia de raio sai de UM acerto normal: o alvo do jogo, se ele acertou criatura viva; senao, o primeiro da
    /// varredura. Os demais sao acertos silenciosos (sem outra cadeia).
    /// Os acertos passam por Creature.LocalHit, como os do jogo: dano pelo servidor, marcador de acerto, sangue e
    /// pontuacao de abate. A mesma varredura (Sweep) serve ao arremesso.
    /// </summary>
    internal static class TridentPierce
    {
        public const float Range = 4.5f, Radius = 0.7f;
        public const int MaxTargets = 4;

        /// <summary>Criaturas vivas, soltas no mundo, cruzadas por uma esfera que vai de 'from' por 'len' metros em 'dir'.</summary>
        internal static List<(Creature c, Vector3 point, float dist)> Sweep(Vector3 from, Vector3 dir, float len, float radius)
        {
            var best = new Dictionary<Creature, (Vector3 point, float dist)>();
            void Add(Collider col, Vector3 point, float dist)
            {
                var it = col ? ItemManager.Get(col) : null;
                var c = it ? it.Creature : null;
                if (!c || c.IsDead || c.IsInInventory || c.Holder || !c.IsInteractable) return;
                if (dist <= 0f) point = Center(c);
                if (!best.TryGetValue(c, out var b) || dist < b.dist) best[c] = (point, dist);
            }
            int mask = GameInfo.ProjectileHitLayer;
            foreach (var col in Physics.OverlapSphere(from, radius, mask, QueryTriggerInteraction.Collide)) Add(col, from, 0f);
            if (len > 0.01f)
                foreach (var h in Physics.SphereCastAll(from, radius, dir, len, mask, QueryTriggerInteraction.Collide)) Add(h.collider, h.point, h.distance);
            return best.Select(kv => (kv.Key, kv.Value.point, kv.Value.dist)).OrderBy(x => x.dist).ToList();
        }

        internal static Vector3 Center(Creature c) => c.Rig ? c.Rig.worldCenterOfMass : c.transform.position;

        /// <summary>Acerto do tridente pelo caminho do jogo (so no cliente de quem acerta).</summary>
        internal static void Strike(Creature c, Player who, int dmg, Vector3 point, Vector3 dir)
        {
            c.LocalHit(c.transform, point, dir, who, dmg, rangedHit: false);
        }

        /// <summary>Faz a estocada (so o cliente de quem golpeia). 'gameTarget' e o que o jogo acertou neste golpe.</summary>
        public static int Hit(Melee m, Transform gameTarget = null, bool? gameHitAlive = null)
        {
            var p = m ? m.Holder : null;
            var cam = p ? p.CamObject : null;
            if (!cam || !Server.Instance) return 0;
            Creature own = null;
            if (gameTarget)
            {
                var it = ItemManager.Get(gameTarget);
                own = it ? it.Creature : gameTarget.GetComponentInParent<Creature>();
            }
            // vivo ANTES do golpe do jogo (se ele morreu neste golpe, a cadeia ja saiu dele; cadaver antigo nao conta)
            bool ownAlive = own && (gameHitAlive ?? !own.IsDead);
            int dmg = WeaponPowers.TridentDamage(m);
            // o alvo vivo do jogo ja conta como 1 dos 4 e ja disparou a cadeia
            int left = MaxTargets - (ownAlive ? 1 : 0);
            bool chained = ownAlive;
            int n = 0;
            foreach (var (c, point, _) in Sweep(cam.position, cam.forward, Range, Radius))
            {
                if (n >= left) break;
                if (c == own) continue;
                // parede no caminho ate esta criatura: a lanca nao fura pedra
                if (Physics.Linecast(cam.position, point, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore)) continue;
                var dir = chained ? WeaponPowers.SilentDir : cam.forward;
                chained = true;
                try { Strike(c, p, dmg, point, dir); n++; }
                catch (Exception e) { Plugin.L.LogWarning("[tridente] estocada: " + e.Message); }
            }
            if (n > 0)
            {
                ModSounds.PlayAt("tridente_hit", cam.position + cam.forward * 2f, 0.8f);
                Plugin.L.LogInfo($"[tridente] estocada furou {n} criatura(s) alem do alvo");
            }
            return n;
        }
    }

    /// <summary>
    /// A estocada perfurante roda quando o golpe chega: Melee.StartReturning(side, extraHit: false) e chamado uma vez
    /// por golpe, no fim do avanco, depois de o jogo resolver o proprio alvo (inclusive a segunda procura que ele faz
    /// quando nao tinha alvo no comeco). Assim a mesma criatura nunca toma duas vezes.
    /// </summary>
    [HarmonyPatch(typeof(Melee), "StartReturning")]
    internal static class P_TridentPierce
    {
        /// <summary>O jogo acertou uma criatura que estava viva neste golpe (gravado antes do dano dele).</summary>
        internal static bool GameHitAlive;

        static void Prefix(bool extraHit) { if (!extraHit) GameHitAlive = false; }

        static void Postfix(Melee __instance, int side, bool extraHit)
        {
            try
            {
                if (extraHit || !__instance || __instance.ID != WeaponPowers.Tridente) return;
                var p = __instance.Holder;
                if (!p || p.Owner == null || !p.Owner.IsLocalClient) return;
                var cur = R.Get<Transform[]>(typeof(Melee), __instance, "_curTarget");
                TridentPierce.Hit(__instance, cur != null && side >= 0 && side < cur.Length ? cur[side] : null, GameHitAlive);
            }
            catch (Exception e) { Plugin.L.LogWarning("[tridente] estocada: " + e.Message); }
        }
    }

    /// <summary>Antes do golpe do jogo: o alvo dele e uma criatura viva?</summary>
    [HarmonyPatch(typeof(Melee), "HitTarget")]
    internal static class P_TridentGameHit
    {
        static void Prefix(Melee __instance, int side)
        {
            try
            {
                if (!__instance || __instance.ID != WeaponPowers.Tridente) return;
                var cur = R.Get<Transform[]>(typeof(Melee), __instance, "_curTarget");
                var t = cur != null && side >= 0 && side < cur.Length ? cur[side] : null;
                var it = t ? ItemManager.Get(t) : null;
                var c = it ? it.Creature : null;
                P_TridentPierce.GameHitAlive = c && !c.IsDead;
            }
            catch { }
        }
    }
}
