using System;
using System.Collections;
using System.Linq;
using ArquipelagoPerdido.Content;
using ArquipelagoPerdido.Util;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Dev
{
    /// <summary>
    /// qa_luta coruja | qa_luta megalodon: chama o chefe pelo gatilho real, deixa o jogador imortal e forca cada ataque
    /// do cerebro (CorujaBrain.Force / MegalodonBrain.Force), conferindo que aconteceu, que os eventos chegaram no
    /// cliente, que as forcas no jogador (empurrao, lentidao, arrasto) foram aplicadas, a troca de fase e a morte.
    /// </summary>
    internal sealed partial class DevBridge
    {
        private Creature _qaBoss;

        /// <summary>Campo de neve aberto da Geleira, ao lado da vila: sem telhado por cima (o rasante passa por cima de teto).</summary>
        private static readonly Vector3 GeleiraCampo = new Vector3(-1095.3f, 1.8f, 1164f);

        private static void ToOpenField()
        {
            var p = Player.LocalPlayer;
            if (!p || Islands.ModIslands.CurDef == null || Islands.ModIslands.CurDef.Key != "geleira") return;
            p.Movement.Teleport(GeleiraCampo, true);
            Physics.SyncTransforms();
        }

        private static void Onde(string quando)
        {
            var p = Player.LocalPlayer;
            if (p && p.Transform) Log($"  jogador {quando}: {p.Transform.position}");
        }

        /// <summary>
        /// vfx raio|descarga|respingo|gelo|anel: solta o efeito 9 m na frente do jogador e fotografa em 3 instantes
        /// (vfx_<tipo>_1..3.png), para olhar a forma sem precisar de uma luta.
        /// </summary>
        private IEnumerator QaVfx(string kind)
        {
            // em mar aberto (ponto de pesca da ilha), para nada ficar na frente
            var at = BossFx.Ground(WaterPoint());
            var fw = at - BossFx.IslandCenter(at); fw.y = 0f;
            if (fw.sqrMagnitude < 1f) fw = Vector3.forward;
            fw.Normalize();
            at += fw * 14f;
            switch (kind)
            {
                case "raio": Vfx.Strike(at, 3f, Vfx.Yellow); break;
                case "descarga": Vfx.Discharge(at, 11.5f, Vfx.Yellow, 0.34f, 10); break;
                case "respingo": Vfx.Splash(at, 3f); break;
                case "gelo":
                    Vfx.Burst(at + Vector3.up * 0.3f, Vfx.Ice, 10, 4f, 10f, 0.4f, 0.9f, 0.16f, 15f, true, 0.8f);
                    Vfx.Ring(at, 1f, 16f, 0.5f, 0.9f, 0.7f, Vfx.Ice);
                    Vfx.Burst(at + Vector3.up * 3f, Vfx.White, 24, 6f, 15f, 0.5f, 1.1f, 0.18f, 3f, false, 0f, 1.5f);
                    break;
                default: Vfx.Ring(at, 1f, 18f, 0.7f, 1.5f, 1.3f, Vfx.Red); break;
            }
            var side = Vector3.Cross(Vector3.up, fw);
            var eye = at + side * 17f + Vector3.up * 5f;
            var look = Quaternion.LookRotation(at + Vector3.up * 4.5f - eye);
            yield return new WaitForSecondsRealtime(0.03f);
            yield return FreeCam(eye, look, "vfx_" + kind + "_1", 70f);
            yield return new WaitForSecondsRealtime(0.08f);
            yield return FreeCam(eye, look, "vfx_" + kind + "_2", 70f);
            yield return new WaitForSecondsRealtime(0.12f);
            yield return FreeCam(eye, look, "vfx_" + kind + "_3", 70f);
            Log($"  vfx {kind}: raios {Vfx.Bolts}, aneis {Vfx.Rings}, jatos {Vfx.Bursts}, claroes {Vfx.Flashes}");
        }

        /// <summary>qa_push x y z: aplica um empurrao de chefe no jogador local e mede quanto ele andou.</summary>
        private IEnumerator QaPush(Vector3 v)
        {
            var p = Player.LocalPlayer;
            var from = p.Transform.position;
            Log($"[qa] empurrao {v} (passo de fisica {Time.fixedDeltaTime:0.000} s)");
            BossForces.Push(v);
            float top = from.y;
            for (int i = 0; i < 20; i++)
            {
                yield return new WaitForSecondsRealtime(0.1f);
                top = Mathf.Max(top, p.Transform.position.y);
            }
            var d = p.Transform.position - from;
            Log($"  andou {new Vector3(d.x, 0f, d.z).magnitude:0.0} m no plano, subiu ate {top - from.y:0.0} m");
        }

        /// <summary>Chama o chefe: coruja pelo ninho (peixe-gelo), os outros pela isca de chefe. Resultado em _qaBoss.</summary>
        private IEnumerator QaSummon(string key)
        {
            _qaBoss = null;
            if (BossManager.Boss) yield return Kill(BossManager.Boss, 30f);
            for (float t = 0; t < 8f && BossManager.Boss; t += 0.25f) yield return new WaitForSecondsRealtime(0.25f);
            var def = ModContent.C(key);
            if (def == null || !def.Prefab) yield break;
            if (key == "coruja")
            {
                var nest = Object.FindObjectsByType<AlbatrossSpawner>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).FirstOrDefault();
                var food = ModContent.C("gelo")?.Prefab;
                if (!nest || !food) yield break;
                var trig = nest.GetComponents<Collider>().FirstOrDefault(c => c.isTrigger) ?? nest.GetComponentInChildren<Collider>();
                var at = trig ? trig.bounds.center : nest.transform.position;
                if (Physics.Raycast(at + Vector3.up * 4f, Vector3.down, out var gh, 12f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore)) at = gh.point + Vector3.up * 0.6f;
                var fish = Object.Instantiate(food, at, Quaternion.identity);
                fish.ServerKillOnSpawn();
                ExplosionManager.Instance.Spawn(fish.gameObject);
                Physics.SyncTransforms();
                for (float t = 0; t < 25f && !BossManager.Boss; t += 0.25f) yield return new WaitForSecondsRealtime(0.25f);
            }
            else
            {
                var bait = ModContent.Baits.FirstOrDefault(b => b.Info && b.Info.ItemWeights.Count > 0 && b.Info.ItemWeights[0].Fishable
                                                                 && b.Info.ItemWeights[0].Fishable.ItemToSpawn && b.Info.ItemWeights[0].Fishable.ItemToSpawn.ID == def.Id);
                Fishable pick = null;
                for (int i = 0; bait != null && i < 60 && !pick; i++)
                {
                    var f = CreatureManager.Instance.GetRandomItem(WaterPoint(), bait.Info.ItemWeights);
                    if (f && f.ItemToSpawn && f.ItemToSpawn.ID == def.Id) pick = f;
                }
                if (!pick) yield break;
                if (!MarkerWorld("boss_area", Vector3.zero, out var bp, out _)) bp = WaterPoint();
                var it = Object.Instantiate(pick.ItemToSpawn, bp + Vector3.down * 1.5f, Quaternion.identity);
                ExplosionManager.Instance.Spawn(it.gameObject);
                for (float t = 0; t < 6f && !BossManager.Boss; t += 0.25f) yield return new WaitForSecondsRealtime(0.25f);
            }
            var boss = BossManager.Boss;
            if (boss && boss.ID == def.Id) _qaBoss = boss;
        }

        /// <summary>Espera ate 'cond' (ou o tempo acabar); devolve pelo proprio cond.</summary>
        private static IEnumerator Until(Func<bool> cond, float timeout)
        {
            for (float t = 0; t < timeout && !cond(); t += 0.1f) yield return new WaitForSecondsRealtime(0.1f);
        }

        private IEnumerator QaToPhase2(Creature boss, Func<int> phase2, string nome)
        {
            var p = Player.LocalPlayer;
            int target = Mathf.Max(1, (int)(BossManager.BossMaxHp * 0.48f));
            int dmg = boss.Hp - target;
            if (dmg > 0) Server.Instance.HitCreature(boss, p, dmg, boss.transform.position, Vector3.up);
            yield return Until(() => phase2() > 0, 5f);
            Ok(phase2() > 0, $"{nome} em 50% (vida {boss.Hp}/{BossManager.BossMaxHp})");
            yield return new WaitForSecondsRealtime(0.4f);
            Ok(BossManager.IsImmortal, "imortal durante a troca de fase");
            yield return Until(() => !BossManager.IsImmortal, 6f);
            Ok(!BossManager.IsImmortal, "voltou a tomar dano depois da troca");
        }

        private IEnumerator QaEndFight(Creature boss, bool godWas, int ev0)
        {
            Ok(BossFx.Received > ev0, $"eventos chegaram no cliente ({BossFx.Received - ev0})");
            if (boss && !boss.IsDead) yield return Kill(boss, 40f);
            Ok(!boss || boss.IsDead, "chefe morreu no fim");
            for (float t = 0; t < 6f && boss; t += 0.25f) yield return new WaitForSecondsRealtime(0.25f);
            Ok(!boss, "corpo do chefe sumiu");
            yield return new WaitForSecondsRealtime(0.5f);
            Ok(!BossManager.IsImmortal, "nenhuma imortalidade sobrou para o proximo chefe");
            if (!godWas && PlayerManager.InGodMode) DazedCommands.IsServerCommand("/godmode");
        }

        // ------------------------------------------------------------------ Coruja

        private IEnumerator QaLutaCoruja()
        {
            var p = Player.LocalPlayer;
            bool godWas = PlayerManager.InGodMode;
            if (!godWas) DazedCommands.IsServerCommand("/godmode");
            yield return new WaitForSecondsRealtime(0.3f);
            Ok(PlayerManager.InGodMode, "jogador imortal durante o teste");
            int ev0 = BossFx.Received;

            yield return QaSummon("coruja");
            var boss = _qaBoss;
            Ok(boss, "coruja apareceu pelo ninho");
            if (!boss) yield break;
            yield return new WaitForSecondsRealtime(0.5f);
            var brain = boss.GetComponent<CorujaBrain>();
            Ok(brain, "cerebro da coruja ligado no servidor");
            Ok(Mathf.Approximately(boss.BossTimeInSeconds, 300f), $"tempo de luta de 300 s ({boss.BossTimeInSeconds:0})");
            if (!brain) yield break;

            // Rasante (jogador em campo aberto: sob teto ela passa por cima e nao acerta, o que e previsto)
            int push0 = BossForces.Pushes;
            ToOpenField();
            yield return new WaitForSecondsRealtime(0.5f);
            Onde("antes do rasante");
            CorujaBrain.Force = "rasante";
            yield return Until(() => CorujaBrain.Swoops > 0, 35f);
            Ok(CorujaBrain.Swoops > 0, "Rasante aconteceu");
            if (CorujaBrain.Swoops > 0)
            {
                yield return new WaitForSecondsRealtime(0.5f);
                yield return Overhead(CorujaBrain.LastWarn, "coruja_rasante_aviso", 34f);
                yield return new WaitForSecondsRealtime(1.0f);
                yield return Overhead(BossFx.Center(boss), "coruja_rasante_passada", 26f);
            }
            yield return Until(() => !brain || !brain.Busy, 8f);
            Log($"  rasante: {CorujaBrain.Hits} acertos, {BossForces.Pushes - push0} empurroes no jogador local");
            Onde("depois do rasante");

            // Chuva de Estalactites
            CorujaBrain.Force = "chuva";
            yield return Until(() => CorujaBrain.Rains > 0, 20f);
            Ok(CorujaBrain.Rains > 0, $"Chuva de Estalactites aconteceu ({CorujaBrain.Icicles} estalactites)");
            if (CorujaBrain.Rains > 0)
            {
                yield return new WaitForSecondsRealtime(0.5f);
                yield return Overhead(CorujaBrain.LastWarn, "coruja_chuva_aviso", 22f);
                yield return new WaitForSecondsRealtime(0.8f);
                yield return Overhead(CorujaBrain.LastWarn, "coruja_chuva_cravada", 22f);
            }
            yield return Until(() => !brain || !brain.Busy, 8f);

            // Grito Gelido: lentidao em quem esta a ate 16 m e a vista
            Onde("depois da chuva");
            int slow0 = BossForces.Slows;
            CorujaBrain.Force = "grito";
            yield return Until(() => CorujaBrain.Screams > 0, 20f);
            Ok(CorujaBrain.Screams > 0, "Grito Gelido aconteceu");
            if (CorujaBrain.Screams > 0)
            {
                yield return new WaitForSecondsRealtime(0.5f);
                yield return Overhead(CorujaBrain.LastWarn, "coruja_grito_aviso", 34f);
                yield return new WaitForSecondsRealtime(0.6f);
                yield return Overhead(BossFx.Center(boss), "coruja_grito_golpe", 26f);
                Ok(BossForces.Slows > slow0, "grito deixou o jogador lento");
            }
            yield return Until(() => !brain || !brain.Busy, 8f);
            Ok(CorujaBrain.Hits > 0, $"ataques acertaram o jogador ({CorujaBrain.Hits} acertos no servidor)");
            Ok(BossForces.Pushes > push0, $"empurroes aplicados no jogador ({BossForces.Pushes - push0})");

            // fase 2 e Garras
            if (boss && !boss.IsDead)
            {
                Onde("depois do grito");
                yield return QaToPhase2(boss, () => CorujaBrain.Phase2, "fase 2");
                yield return new WaitForSecondsRealtime(1.5f);
                yield return Overhead(BossFx.Ground(BossFx.Center(boss)), "coruja_fase2_chuva", 30f);
                CorujaBrain.Force = "garras";
                yield return Until(() => CorujaBrain.Claws > 0, 20f);
                Ok(CorujaBrain.Claws > 0, "Garras (fase 2) aconteceu");
                yield return Until(() => !brain || !brain.Busy, 8f);
                Log($"  garras: pegaram {CorujaBrain.Grabs}x");
                Onde("depois das garras");
            }
            yield return QaEndFight(boss, godWas, ev0);
        }

        // ------------------------------------------------------------------ Megalodon

        private IEnumerator QaLutaMegalodon()
        {
            var p = Player.LocalPlayer;
            bool godWas = PlayerManager.InGodMode;
            if (!godWas) DazedCommands.IsServerCommand("/godmode");
            yield return new WaitForSecondsRealtime(0.3f);
            Ok(PlayerManager.InGodMode, "jogador imortal durante o teste");
            int ev0 = BossFx.Received;

            yield return QaSummon("megalodon");
            var boss = _qaBoss;
            Ok(boss, "megalodon apareceu pela isca");
            if (!boss) yield break;
            yield return new WaitForSecondsRealtime(0.5f);
            var brain = boss.GetComponent<MegalodonBrain>();
            Ok(brain, "cerebro do megalodon ligado no servidor");
            Ok(Mathf.Approximately(boss.BossTimeInSeconds, 360f), $"tempo de luta de 360 s ({boss.BossTimeInSeconds:0})");
            Ok(boss.GetComponent<MegFin>(), "barbatana ligada no cliente");
            if (!brain) yield break;

            // Cerco: vem ate o alvo e o rodeia por baixo d'agua, com a barbatana de fora
            int fin0 = MegFin.ShownFrames;
            yield return new WaitForSecondsRealtime(3.5f);
            yield return Until(() => Flat(BossFx.Center(boss), p.Transform.position) < 38f, 20f);
            if (Flat(BossFx.Center(boss), p.Transform.position) >= 38f && MarkerWorld("boat_spawn", Vector3.zero, out var dock, out _))
            {
                // jogador longe da agua: leva para o cais, onde a luta acontece
                Log($"  megalodon parou a {Flat(BossFx.Center(boss), p.Transform.position):0} m do jogador (jogador em terra): levando o jogador ao cais");
                p.Movement.Teleport(dock + Vector3.up * 2f, true);
                Physics.SyncTransforms();
                yield return Until(() => Flat(BossFx.Center(boss), p.Transform.position) < 38f, 20f);
            }
            Ok(Flat(BossFx.Center(boss), p.Transform.position) < 38f, $"megalodon veio ate o jogador ({Flat(BossFx.Center(boss), p.Transform.position):0} m)");
            var c = BossFx.Center(boss);
            Log($"  cerco: {MegalodonBrain.CircleTime:0.0} s, centro a {WaterManager.WaterHeight - c.y:0.0} m de fundo, a {Flat(c, p.Transform.position):0} m do jogador, velocidade {(boss.Rig ? boss.Rig.linearVelocity.magnitude : 0f):0.0} m/s");
            Ok(MegalodonBrain.CircleTime > 2f, "Cerco: o cerebro esta nadando em volta do alvo");
            Ok(c.y < WaterManager.WaterHeight - 1f, "Cerco: corpo embaixo d'agua");
            Ok(MegFin.ShownFrames > fin0, $"barbatana desenhada na linha d'agua ({MegFin.ShownFrames - fin0} quadros)");
            yield return Overhead(new Vector3(c.x, WaterManager.WaterHeight, c.z), "megalodon_cerco", 30f);
            var pose = boss.GetComponent<JamantaPose>();
            Ok(pose && pose.JointCount >= 1, $"pose: junta da cauda achada ({(pose ? pose.JointCount : 0)})");

            // Bote
            MegalodonBrain.Force = "bote";
            yield return Until(() => MegalodonBrain.Lunges > 0, 25f);
            Ok(MegalodonBrain.Lunges > 0, "Bote aconteceu");
            if (MegalodonBrain.Lunges > 0)
            {
                yield return new WaitForSecondsRealtime(0.6f);
                yield return Overhead(MegalodonBrain.LastWarn, "megalodon_bote_aviso", 30f);
                yield return new WaitForSecondsRealtime(1.1f);
                yield return Overhead(BossFx.Center(boss), "megalodon_bote_salto", 46f);
                yield return Until(() => MegalodonBrain.Landings > 0, 8f);
                Ok(MegalodonBrain.Landings > 0, "bote caiu e explodiu");
                yield return Overhead(BossFx.Center(boss), "megalodon_bote_queda", 40f);
            }
            yield return Until(() => !BusyMeg(boss), 10f);

            // Mordida que arrasta: poe o jogador na frente da boca durante o aviso
            int drag0 = BossForces.Drags;
            var home = p.Transform.position;
            {
                // a mordida so sai em mar aberto (fora da plataforma rasa da ilha): poe o jogador nadando a 95 m do centro da ilha
                var mc = BossFx.Center(boss);
                var isle = BossFx.IslandCenter(mc);
                var away = mc - isle; away.y = 0f;
                if (away.sqrMagnitude < 1f) away = Vector3.forward;
                var sea = isle + away.normalized * 95f;
                sea.y = WaterManager.WaterHeight - 0.3f;
                p.Movement.Teleport(sea, true);
                Physics.SyncTransforms();
            }
            MegalodonBrain.Force = "mordida";
            yield return Until(() => MegalodonBrain.Bites > 0, 25f);
            Ok(MegalodonBrain.Bites > 0, "Mordida aconteceu");
            if (MegalodonBrain.Bites > 0)
            {
                Log($"  mordida saiu com o jogador a {Vector3.Distance(p.Transform.position, BossFx.Mouth(boss)):0.0} m da boca");
                yield return Until(() => MegalodonBrain.Grabs > 0, 4.5f);
                Ok(MegalodonBrain.Grabs > 0, "mordida pegou o jogador na frente da boca");
                if (MegalodonBrain.Grabs > 0)
                {
                    var from = p.Transform.position;
                    yield return new WaitForSecondsRealtime(0.7f);
                    Ok(BossForces.Drags > drag0, "arrasto aplicado no jogador local");
                    Log($"  arrasto: jogador levado {Vector3.Distance(from, p.Transform.position):0.0} m em 0,7 s; a {Vector3.Distance(p.Transform.position, BossFx.Mouth(boss)):0.0} m da boca");
                    Ok(Vector3.Distance(from, p.Transform.position) > 4f, "jogador foi arrastado junto do tubarao");
                }
                yield return new WaitForSecondsRealtime(1.5f);
                p.Movement.Teleport(home + Vector3.up * 0.5f, true);
                Physics.SyncTransforms();
            }
            yield return Until(() => !BusyMeg(boss), 10f);

            // Rugido
            MegalodonBrain.Force = "rugido";
            yield return Until(() => MegalodonBrain.Roars > 0, 25f);
            Ok(MegalodonBrain.Roars > 0, "Rugido aconteceu");
            yield return new WaitForSecondsRealtime(2.2f);
            Ok(MegalodonBrain.Summons > 0, $"rugido chamou piranhas ({MegalodonBrain.Summons})");
            yield return Overhead(BossFx.Center(boss), "megalodon_rugido", 34f);
            Ok(MegalodonBrain.Hits > 0, $"ataques acertaram o jogador ({MegalodonBrain.Hits} acertos no servidor)");
            Log($"  encalhou {MegalodonBrain.Beachings}x e foi solto da geometria {MegalodonBrain.Unstuck}x durante o teste");

            // Furia
            if (boss && !boss.IsDead)
            {
                yield return QaToPhase2(boss, () => MegalodonBrain.Phase2, "Furia");
                int l0 = MegalodonBrain.Lunges;
                MegalodonBrain.Force = "bote";
                yield return Until(() => MegalodonBrain.Lunges >= l0 + 2, 25f);
                Ok(MegalodonBrain.Lunges >= l0 + 2, $"Furia: bote duplo ({MegalodonBrain.Lunges - l0} botes)");
                yield return Until(() => !BusyMeg(boss), 12f);
            }
            yield return QaEndFight(boss, godWas, ev0);
        }

        private static bool BusyMeg(Creature boss)
        {
            var b = boss ? boss.GetComponent<MegalodonBrain>() : null;
            return b && b.Busy;
        }
    }
}
