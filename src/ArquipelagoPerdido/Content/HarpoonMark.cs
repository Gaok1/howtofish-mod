using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Alvo marcado pelo arpao: por 6 s a criatura toma +30% de dano de qualquer jogador e fica uma corda visivel dela
    /// ate quem atirou. A marca e posta em todos os clientes (OnCreatureHit roda via ObserverHit); o dano extra so
    /// entra no servidor (P_HarpoonMarkDamage), pelo caminho normal de dano do jogo.
    /// </summary>
    internal sealed class HarpoonMark : MonoBehaviour
    {
        public const float Bonus = 1.3f;
        public const float Duration = 6f;

        private Creature _c;
        private Player _shooter;
        private float _until, _bonus = Bonus;
        private GameObject _rope;

        /// <summary>Multiplicador de dano da marca atual (farpa da Oficina do Arpao: +5 pontos por nivel).</summary>
        public static float BonusOf(Creature c)
        {
            var m = c ? c.GetComponent<HarpoonMark>() : null;
            return m ? m._bonus : Bonus;
        }

        public static void Apply(Creature c, Player shooter)
        {
            if (!c || c.IsDead) return;
            var m = c.GetComponent<HarpoonMark>() ?? c.gameObject.AddComponent<HarpoonMark>();
            m._c = c;
            m._shooter = shooter;
            m._until = Time.time + Duration;
            m._bonus = HarpoonWorkshop.MarkBonus(shooter && shooter.Holding ? shooter.Holding.HeldItem : null);
            m.enabled = true;
            Plugin.L.LogInfo($"[poderes] arpao: {c.name} marcado por {Duration:0} s");
        }

        public static bool IsMarked(Creature c)
        {
            if (!c || c.IsDead) return false;
            var m = c.GetComponent<HarpoonMark>();
            return m && m.enabled && Time.time < m._until;
        }

        private void LateUpdate()
        {
            if (!_c || _c.IsDead || Time.time >= _until) { Clear(); return; }
            if (!_shooter || !_shooter.Transform) { if (_rope) _rope.SetActive(false); return; }
            var a = WeaponPowers.HandPos(_shooter);
            var b = BossFx.Center(_c);
            var d = b - a;
            if (d.sqrMagnitude < 0.04f) return;
            if (!_rope) _rope = WeaponPowers.RopeBox();
            if (!_rope) return;
            _rope.SetActive(true);
            _rope.transform.position = (a + b) * 0.5f;
            _rope.transform.rotation = Quaternion.LookRotation(d);
            _rope.transform.localScale = new Vector3(0.03f, 0.03f, d.magnitude);
        }

        private void Clear()
        {
            if (_rope) Destroy(_rope);
            _rope = null;
            enabled = false;
        }

        private void OnDisable() { if (_rope) Destroy(_rope); _rope = null; }
        private void OnDestroy() { if (_rope) Destroy(_rope); _rope = null; }
    }

    /// <summary>Servidor: dano de jogador em criatura marcada pelo arpao vale +30% (arredondado para cima).</summary>
    [HarmonyPatch]
    internal static class P_HarpoonMarkDamage
    {
        static MethodBase TargetMethod() =>
            AccessTools.GetDeclaredMethods(typeof(Server)).First(m => m.Name.StartsWith("RpcLogic___HitCreature___"));

        static void Prefix(Creature __0, ref int __2)
        {
            try
            {
                if (__2 > 0 && HarpoonMark.IsMarked(__0)) __2 = Mathf.CeilToInt(__2 * HarpoonMark.BonusOf(__0));
            }
            catch (Exception e) { Plugin.L.LogWarning("[poderes] marca: " + e.Message); }
        }
    }
}
