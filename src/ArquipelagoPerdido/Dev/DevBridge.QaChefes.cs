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
            if (boss && boss.ID == 225 && boss.IsDead)
            {
                var skin = boss.GetComponentsInChildren<SkinnedMeshRenderer>()
                    .FirstOrDefault(r => r.enabled && r.sharedMesh && r.sharedMesh.GetBlendShapeIndex("Mandibula") >= 0);
                bool valid = true;
                int frames = 0;
                while (boss && skin && skin.enabled && frames < 60)
                {
                    var mats = skin.sharedMaterials;
                    valid &= mats.Contains(MegalodonBody.Shroud()) && mats.All(m => m && m.shader && m.shader.isSupported);
                    frames++;
                    yield return null;
                }
                Ok(valid && frames > 0, $"pele válida nos {frames} quadros após a morte");
            }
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
            int marks0 = BossFx.Marks;
            float fog0 = RenderSettings.fogDensity;
            CorujaPose.MaxWingStep = 0f;
            CorujaPose.MinLockLook = 180f;
            int ice0 = BossFx.OwlIcicles, scr0 = BossFx.OwlScreams, al0 = BossFx.OwlAlerts, spk0 = Vfx.Spikes, fr0 = Vfx.Frosts, bz0 = Blizzard.Started;

            yield return QaSummon("coruja");
            var boss = _qaBoss;
            Ok(boss, "coruja apareceu pelo ninho");
            if (!boss) yield break;
            yield return new WaitForSecondsRealtime(0.5f);
            var brain = boss.GetComponent<CorujaBrain>();
            var pose = CorujaPose.Of(boss);
            Ok(brain, "cerebro da coruja ligado no servidor");
            Ok(pose, "pose procedural da coruja ligada no cliente");
            var anim = boss.GetComponentInChildren<Animator>(true);
            Ok(!anim || !anim.enabled, "animator do albatroz desligado (a pose e procedural)");
            Ok(Mathf.Approximately(boss.BossTimeInSeconds, 420f), $"tempo de luta de 420 s ({boss.BossTimeInSeconds:0})");
            if (!brain) yield break;

            // voo: depois da chegada o corpo e do cerebro; ela orbita planando
            ToOpenField();
            yield return Until(() => !brain || brain.Controls, 25f);
            Ok(brain && brain.Controls, "cerebro assumiu o voo depois da chegada");
            int f0 = CorujaPose.Frames;
            yield return new WaitForSecondsRealtime(6f);
            if (boss) yield return OwlCam(boss, "coruja_voo");
            yield return new WaitForSecondsRealtime(3f);
            if (boss) yield return OwlCam(boss, "coruja_voo2");
            Ok(CorujaPose.Frames - f0 > 100, $"pose rodando ({CorujaPose.Frames - f0} quadros)");
            Ok(CorujaPose.MaxWingStep > 0.5f, $"asas mexendo (giro maximo {CorujaPose.MaxWingStep:0.0} graus por quadro)");
            Ok(CorujaBrain.MaxSpeed >= 11f, $"voo proprio na velocidade (max {CorujaBrain.MaxSpeed:0.0} m/s, {CorujaBrain.Flown:0} m)");
            Log($"  voo: {CorujaBrain.Flown:0} m, max {CorujaBrain.MaxSpeed:0.0} m/s, pios {CorujaPose.Hoots}, dentro do nivel {CorujaBrain.DryClip:0.00} s");

            // Rasante (jogador em campo aberto: sob teto ela passa por cima e nao acerta, o que e previsto)
            int push0 = BossForces.Pushes;
            Onde("antes do rasante");
            int sw0 = CorujaBrain.Swoops, hits0 = CorujaBrain.Hits;
            yield return OwlForce(brain, "rasante", () => CorujaBrain.Swoops);
            Ok(CorujaBrain.Swoops > sw0, "Rasante aconteceu");
            if (CorujaBrain.Swoops > sw0)
            {
                yield return new WaitForSecondsRealtime(0.4f);
                if (boss) yield return OwlCam(boss, "coruja_rasante_aviso");
                yield return Overhead(CorujaBrain.LastWarn, "coruja_rasante_chao", 30f);
                yield return new WaitForSecondsRealtime(0.6f);
                if (boss) yield return OwlCam(boss, "coruja_rasante_passada");
            }
            yield return Until(() => !brain || !brain.Busy, 8f);
            Log($"  rasante: {CorujaBrain.Hits} acertos, {BossForces.Pushes - push0} empurroes no jogador local");
            Onde("depois do rasante");

            // Chuva de Estalactites: se formam no ceu acima dos pontos
            int rn0 = CorujaBrain.Rains;
            yield return OwlForce(brain, "chuva", () => CorujaBrain.Rains);
            Ok(CorujaBrain.Rains > rn0, $"Chuva de Estalactites aconteceu ({CorujaBrain.Icicles} estalactites)");
            if (CorujaBrain.Rains > rn0)
            {
                yield return new WaitForSecondsRealtime(0.6f);
                var w = CorujaBrain.LastWarn;
                var eye = BossFx.Ground(w) + new Vector3(5f, 1.7f, -5f);
                yield return FreeCam(eye, Quaternion.LookRotation(w + Vector3.up * 11f - eye), "coruja_chuva_ceu", 70f);
                yield return new WaitForSecondsRealtime(1.0f);
                yield return Overhead(w, "coruja_chuva_cravada", 18f);
            }
            yield return Until(() => !brain || !brain.Busy, 8f);
            Ok(BossFx.OwlIcicles > ice0, $"estalactites desenhadas no cliente ({BossFx.OwlIcicles - ice0})");
            Ok(Vfx.Frosts > fr0, $"geada no chao depois do golpe ({Vfx.Frosts - fr0})");

            // Grito Gelido: lentidao em quem esta a ate 16 m e a vista
            Onde("depois da chuva");
            int slow0 = BossForces.Slows, sc0 = CorujaBrain.Screams;
            yield return OwlForce(brain, "grito", () => CorujaBrain.Screams);
            Ok(CorujaBrain.Screams > sc0, "Grito Gelido aconteceu");
            if (CorujaBrain.Screams > sc0)
            {
                yield return new WaitForSecondsRealtime(0.45f);
                if (boss) yield return OwlCam(boss, "coruja_grito_inspira");
                yield return new WaitForSecondsRealtime(0.55f);
                yield return Overhead(BossFx.Ground(BossFx.Center(boss)), "coruja_grito_golpe", 24f);
                Ok(BossForces.Slows > slow0, "grito deixou o jogador lento");
            }
            yield return Until(() => !brain || !brain.Busy, 8f);
            Ok(BossFx.OwlScreams > scr0 && Vfx.Spikes > spk0, $"onda de geada com espinhos ({Vfx.Spikes - spk0} espinhos)");
            Ok(CorujaBrain.Hits > 0, $"ataques acertaram o jogador ({CorujaBrain.Hits} acertos no servidor)");
            Ok(BossForces.Pushes > push0, $"empurroes aplicados no jogador ({BossForces.Pushes - push0})");

            // fase 2: nevasca com fog alto, e Garras saindo da neblina
            if (boss && !boss.IsDead)
            {
                Onde("depois do grito");
                yield return QaToPhase2(boss, () => CorujaBrain.Phase2, "fase 2");
                yield return new WaitForSecondsRealtime(4.5f);
                Ok(Blizzard.Started > bz0 && Blizzard.Peak > 0.9f, $"nevasca entrou (intensidade {Blizzard.Peak:0.00})");
                Ok(RenderSettings.fogDensity > fog0 * 3f, $"fog alto na nevasca ({fog0:0.0000} -> {RenderSettings.fogDensity:0.0000}, {RenderSettings.fogMode})");
                yield return Photo("coruja_nevasca");
                if (boss) yield return OwlCam(boss, "coruja_nevasca_perto");
                int cl0 = CorujaBrain.Claws;
                yield return OwlForce(brain, "garras", () => CorujaBrain.Claws, 25f);
                Ok(CorujaBrain.Claws > cl0, "Garras (fase 2) aconteceu");
                yield return new WaitForSecondsRealtime(0.5f);
                Ok(BossFx.OwlAlerts > al0, "alerta das garras chegou no cliente (grito e olho)");
                Ok(CorujaPose.MinLockLook < 30f, $"cabeca travou no alvo ({CorujaPose.MinLockLook:0} graus)");
                yield return Photo("coruja_garras");
                yield return Until(() => !brain || !brain.Busy, 8f);
                Log($"  garras: pegaram {CorujaBrain.Grabs}x");
                Onde("depois das garras");
            }
            Ok(BossFx.Marks == marks0, $"nenhuma marca no chao desenhada ({BossFx.Marks - marks0})");
            Ok(CorujaBrain.Stalls == 0, $"voo sem empacar ({CorujaBrain.Stalls})");
            Ok(CorujaBrain.DryClip < 0.5f, $"corpo nao atravessou o cenario ({CorujaBrain.DryClip:0.00} s dentro do nivel)");
            yield return QaEndFight(boss, godWas, ev0);
            yield return new WaitForSecondsRealtime(3f);
            Ok(!Blizzard.Inst, "nevasca acabou com a coruja");
            Ok(Mathf.Abs(RenderSettings.fogDensity - fog0) < 1e-4f, $"fog voltou ao do jogo ({RenderSettings.fogDensity:0.0000})");
        }

        /// <summary>
        /// qa_leva [rec] (1.1.6): o Rasante que mata leva o corpo para o ninho. Solo: o jogador local e o ultimo vivo,
        /// entao confere tambem que a luta so acaba depois de ela largar e ir embora. Com "rec", grava a tomada
        /// coruja_leva (corpo e coruja de lado) para a folha de contatos e a previa.
        /// </summary>
        private IEnumerator QaLeva(bool rec) => StillTarget(RunQaLeva(rec));

        private IEnumerator RunQaLeva(bool rec)
        {
            var p = Player.LocalPlayer;
            if (p.Dying.IsDead)
            {
                Server.Instance.RespawnPlayer(p, p.Transform.position, Quaternion.identity);
                yield return Until(() => !p.Dying.IsDead, 8f);
            }
            if (PlayerManager.InGodMode) DazedCommands.IsServerCommand("/godmode");
            yield return new WaitForSecondsRealtime(0.3f);
            Ok(!PlayerManager.InGodMode, "jogador mortal no teste");
            Log($"  limites: item {GameInfo.MaxItemVel:0} m/s, criatura viva {GameInfo.MaxAliveCreatureVel:0} m/s, dano x{ServerSettings.DamageMultiplier:0.##}");

            yield return QaSummon("coruja");
            var boss = _qaBoss;
            Ok(boss, "coruja apareceu pelo ninho");
            if (!boss) yield break;
            var brain = boss.GetComponent<CorujaBrain>();
            if (!brain) yield break;
            ToOpenField();
            yield return Until(() => !brain || brain.Controls, 25f);
            Ok(brain && brain.Controls, "cerebro assumiu o voo");
            Ok(Mathf.Approximately(boss.BossTimeInSeconds, 420f), $"tempo de luta de 420 s ({boss.BossTimeInSeconds:0})");

            // vida baixa: o proximo rasante mata (80 de dano)
            int hits = 0;
            float tDeath = 0f, tSnatch = 0f, tDrop = 0f, tGone = 0f, bodyTop = 0f, maxBodySpeed = 0f;
            bool bossDuringCarry = true, wasCarrying = false;
            Vector3 deathAt = Vector3.zero;
            Coroutine take = null;
            for (int tries = 0; tries < 3 && !p.Dying.IsDead && boss; tries++)
            {
                yield return Until(() => !brain || !brain.Busy, 25f);
                ToOpenField();
                try
                {
                    var hp = R.Get<FishNet.Object.Synchronizing.SyncVar<int>>(typeof(PlayerVitals), p.Vitals, "_syncedHealth");
                    hp.Value = 5;
                }
                catch (Exception e) { Log("  vida: " + e.Message); }
                yield return new WaitForSecondsRealtime(0.3f);
                Log($"  vida do jogador: {p.Vitals.Health}");
                if (rec && take == null)
                {
                    Func<Vector3> B = () => boss ? BossFx.Center(boss) : PlayerPos;
                    Func<Vector3> body = () =>
                    {
                        var dp = brain && brain.CarriedBody ? brain.CarriedBody : p.Dying.DeadPlayer;
                        return dp ? dp.transform.position : PlayerPos;
                    };
                    take = StartCoroutine(Rec("coruja_leva", "A coruja leva o corpo pro ninho", 34f, Two(B, body, 12f, 3f, 1f, 0.6f), 60f));
                }
                int sw0 = CorujaBrain.Swoops;
                CorujaBrain.Force = "rasante";
                float t0 = Time.time;
                while (Time.time - t0 < 14f && boss && !p.Dying.IsDead)
                {
                    if (CorujaBrain.Hits > hits) hits = CorujaBrain.Hits;
                    yield return new WaitForFixedUpdate();
                }
                Log($"  tentativa {tries + 1}: rasantes {CorujaBrain.Swoops - sw0}, morto {p.Dying.IsDead}");
            }
            Ok(p.Dying.IsDead, "o rasante matou o jogador");
            if (!p.Dying.IsDead) yield break;
            tDeath = Time.time;
            deathAt = p.Transform.position;

            // segue o corpo ate ela largar e ir embora (tempo de jogo: a gravacao desacelera o relogio real)
            while (boss && Time.time - tDeath < 40f)
            {
                var dp = brain ? brain.CarriedBody : null;
                if (dp)
                {
                    if (!wasCarrying) { wasCarrying = true; tSnatch = Time.time; }
                    bodyTop = Mathf.Max(bodyTop, dp.transform.position.y - deathAt.y);
                    if (dp.Rig) maxBodySpeed = Mathf.Max(maxBodySpeed, dp.Rig.linearVelocity.magnitude);
                    if (!BossManager.Boss) bossDuringCarry = false;
                }
                else if (wasCarrying && tDrop == 0f) tDrop = Time.time;
                yield return new WaitForFixedUpdate();
            }
            tGone = Time.time;
            Ok(CorujaBrain.Snatches > 0, $"agarrou o corpo ({(tSnatch > 0f ? tSnatch - tDeath : -1f):0.00} s depois da morte)");
            Ok(CorujaBrain.EndHeld > 0, $"o fim da luta esperou ela ({CorujaBrain.EndHeld}x)");
            Ok(bossDuringCarry, "a coruja nao sumiu enquanto carregava");
            Ok(CorujaBrain.MaxCarryLag < 2.5f, $"corpo preso nas garras no voo (maior folga {CorujaBrain.MaxCarryLag:0.00} m, cenario atravessado: {CorujaBrain.LevelPassed} colisores)");
            Ok(CorujaBrain.Drops > 0, $"largou no ninho depois de {CorujaBrain.CarrySecs:0.0} s");
            Ok(CorujaBrain.LastDropDist < 4f, $"corpo ficou no ninho ({CorujaBrain.LastDropDist:0.0} m do centro)");
            Ok(BossFx.OwlNests > 0, "grito do ninho chegou no cliente");
            Ok(CorujaBrain.FlyAways > 0, "foi embora (ninguem vivo)");
            Ok(!boss, $"chefe sumiu depois ({(tDrop > 0f ? tGone - tDrop : -1f):0.0} s depois de largar)");
            Ok(CorujaBrain.DryClip < 0.5f, $"voo sem atravessar o cenario ({CorujaBrain.DryClip:0.00} s)");
            Log($"  corpo: subiu ate {bodyTop:0.0} m, velocidade max {maxBodySpeed:0.0} m/s; morte em {deathAt}");
            if (take != null) yield return take;

            // renasce
            yield return new WaitForSecondsRealtime(1f);
            Server.Instance.RespawnPlayer(p, p.Transform.position, Quaternion.identity);
            yield return Until(() => !p.Dying.IsDead, 8f);
            Ok(!p.Dying.IsDead, "jogador renasceu depois da luta");
        }

        /// <summary>
        /// Pede um ataque da coruja de forma confiavel (1.1.5 ataca sozinha e emenda ataques): espera ela ficar livre,
        /// poe o jogador em campo aberto, forca e espera o contador subir.
        /// </summary>
        private static IEnumerator OwlForce(CorujaBrain brain, string name, Func<int> counter, float wait = 20f)
        {
            yield return Until(() => !brain || !brain.Busy, 25f);
            ToOpenField();
            yield return new WaitForSecondsRealtime(0.3f);
            int c0 = counter();
            CorujaBrain.Force = name;
            yield return Until(() => counter() > c0 || !brain, wait);
        }

        /// <summary>Foto de perto da coruja: de lado e um pouco a frente, para ver asas, cabeca e garras.</summary>
        private static IEnumerator OwlCam(Creature boss, string name)
        {
            var c = BossFx.Center(boss);
            var f = boss.transform.forward; f.y = 0f;
            if (f.sqrMagnitude < 1e-4f) f = Vector3.forward;
            f.Normalize();
            var r = Vector3.Cross(Vector3.up, f);
            var pos = c + r * 7f + f * 5f + Vector3.up * 1.5f;
            yield return FreeCam(pos, Quaternion.LookRotation(c - pos), name, 55f);
        }

        // ------------------------------------------------------------------ Megalodon

        // Só nos roteiros de teste. Evita que teclas digitadas durante a gravação
        // tirem o alvo parado da marca ou movam o jogador durante a esquiva.
        private static IEnumerator StillTarget(IEnumerator test)
        {
            var move = GameInfo.Input ? GameInfo.Input.actions["PlayerMove"] : null;
            bool wasEnabled = move != null && move.enabled;
            if (wasEnabled) move.Disable();
            try { yield return test; }
            finally { if (wasEnabled) move.Enable(); }
        }

        private IEnumerator QaLutaMegalodon() => StillTarget(RunMegalodonFight());

        private IEnumerator RunMegalodonFight()
        {
            var p = Player.LocalPlayer;
            bool godWas = PlayerManager.InGodMode;
            if (!godWas) DazedCommands.IsServerCommand("/godmode");
            yield return new WaitForSecondsRealtime(0.3f);
            Ok(PlayerManager.InGodMode, "jogador imortal durante o teste");
            int ev0 = BossFx.Received;

            var center = BossFx.IslandCenter(p.Transform.position);
            var camera = center + new Vector3(15f, 9f, -39f);
            yield return FreeCam(camera, Quaternion.LookRotation(center + Vector3.up * 3f - camera), "cemiterio_nevoa", 65f);
            Ok(RenderSettings.fogDensity > .019f || RenderSettings.fogMode == FogMode.Linear && RenderSettings.fogEndDistance < 90f,
                $"névoa antes da luta ({RenderSettings.fogDensity:0.0000})");
            yield return QaSummon("megalodon");
            var boss = _qaBoss;
            Ok(boss, "megalodon apareceu pela isca");
            if (!boss) yield break;
            yield return new WaitForSecondsRealtime(0.5f);
            var brain = boss.GetComponent<MegalodonBrain>();
            Ok(brain, "cerebro do megalodon ligado no servidor");
            Ok(Mathf.Approximately(boss.BossTimeInSeconds, 360f), $"tempo de luta de 360 s ({boss.BossTimeInSeconds:0})");
            Ok(boss.GetComponent<MegFin>(), "barbatana ligada no cliente");
            var skin = boss.GetComponentsInChildren<SkinnedMeshRenderer>()
                .FirstOrDefault(sm => sm.enabled && sm.sharedMesh && sm.sharedMesh.GetBlendShapeIndex("Mandibula") >= 0);
            Ok(skin, "mandíbula articulada na malha ativa");
            var caps = boss.GetComponentsInChildren<CapsuleCollider>().Where(cap => !cap.isTrigger).ToArray();
            Ok(caps.Length == 3 && caps.Max(cap => cap.radius * cap.transform.lossyScale.x) > 2.2f,
                "colisores do focinho, tronco e cauda na escala do espectro");
            if (!brain) yield break;

            // Cerco: vem ate o alvo e o rodeia por baixo d'agua, com a barbatana de fora
            // Não deixe uma emboscada aleatória travar o ponto do jogador
            // antes de posicioná-lo na praça para a primeira medição.
            MegalodonBrain.Force = "cerco";
            int marksBefore = BossFx.Marks, ringsBefore = Vfx.Rings;
            int fin0 = MegFin.ShownFrames;
            yield return new WaitForSecondsRealtime(.46f);
            var face = BossFx.Mouth(boss);
            var front = boss.Rig.transform.forward;
            front.y = 0;
            var watch = face + front.normalized * 11f + Vector3.up * .42f;
            yield return FreeCam(watch, Quaternion.LookRotation(face - watch), "megalodon_despertar", 49f);
            Ok(skin && skin.GetBlendShapeWeight(skin.sharedMesh.GetBlendShapeIndex("Mandibula")) > 60f,
                "abriu a boca na aparição");
            if (skin)
            {
                float lo = 0f, hi = 0f, tip = 0f;
                int left = skin.sharedMesh.GetBlendShapeIndex("ColunaE"), right = skin.sharedMesh.GetBlendShapeIndex("ColunaD");
                int end = skin.sharedMesh.GetBlendShapeIndex("CaudalD");
                for (float elapsed = 0f; left >= 0 && right >= 0 && end >= 0 && elapsed < 1.05f; elapsed += Time.deltaTime)
                {
                    float bend = skin.GetBlendShapeWeight(right) - skin.GetBlendShapeWeight(left);
                    lo = Mathf.Min(lo, bend);
                    hi = Mathf.Max(hi, bend);
                    tip = Mathf.Max(tip, skin.GetBlendShapeWeight(end));
                    yield return null;
                }
                Ok(lo < -10f && hi > 10f && tip > 10f, $"coluna oscila nos dois sentidos ({lo:0} a {hi:0}), ponta {tip:0}");
            }
            yield return new WaitForSecondsRealtime(2.65f);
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
            Ok(c.y < MegalodonBody.Floor(c) - 1f, "Cerco: corpo abaixo da superfície local");
            Ok(MegFin.ShownFrames > fin0, $"barbatana desenhada na linha d'agua ({MegFin.ShownFrames - fin0} quadros)");
            yield return Overhead(new Vector3(c.x, WaterManager.WaterHeight, c.z), "megalodon_cerco", 30f);
            var pose = boss.GetComponent<JamantaPose>();
            Ok(pose && pose.JointCount >= 1, $"pose: junta da cauda achada ({(pose ? pose.JointCount : 0)})");

            var rot = boss.Rig.rotation;
            var mouth = BossFx.Mouth(boss);
            var axis = rot * Vector3.forward * 4f;
            Ok(MegalodonBody.Bites(mouth - axis, mouth + axis, rot, mouth + rot * Vector3.right * 2.8f)
                && !MegalodonBody.Bites(mouth - axis, mouth + axis, rot, mouth + rot * Vector3.right * 3.1f)
                && !MegalodonBody.Bites(mouth, mouth, rot, mouth + rot * Vector3.up * 2.3f),
                "limites lateral e vertical da boca e varredura entre passos");
            foreach (var cap in caps)
            {
                var local = boss.Rig.transform.InverseTransformPoint(cap.transform.TransformPoint(cap.center));
                var lateral = boss.Rig.transform.right;
                var ray = new Ray(cap.transform.TransformPoint(cap.center) + lateral * 12f, -lateral);
                Ok(cap.Raycast(ray, out var impact, 24f) && impact.distance > 8f && impact.distance < 12f,
                    $"raio lateral interceptou {cap.name} ({impact.distance:0.00} m)");
                Log($"  cápsula {cap.name} local={local}, raio={cap.radius * cap.transform.lossyScale.x:0.00}, altura={cap.height * cap.transform.lossyScale.x:0.00}, eixo={cap.direction}");
            }
            Log($"  boca local={boss.Rig.transform.InverseTransformPoint(mouth)}, centro={boss.Rig.centerOfMass}, alcance={MegalodonBody.Reach(boss):0.00}");
            Ok(caps.All(cap => cap.enabled && (cap.excludeLayers.value & GameInfo.LevelLayer.value) == GameInfo.LevelLayer.value),
                "cápsulas ativas atravessam o terreno");
            var plaza = center + new Vector3(.5f, 0f, -5f);
            plaza.y = MegalodonBody.Floor(plaza);
            p.Movement.Teleport(plaza + Vector3.up * .35f, true);
            Physics.SyncTransforms();
            MegalodonBrain.Force = "emboscada";
            int rescue0 = MegalodonBrain.Unstuck;
            yield return Until(() => brain.Ambushes > 0, 18f);
            Ok(brain.Ambushes > 0 && Flat(MegalodonBrain.LastWarn, plaza) < 1.5f, $"emboscada na praça em {MegalodonBrain.LastWarn}");
            yield return Until(() => brain.State == MegalodonBrain.Swim.Breach, 3f);
            Ok(BossFx.Center(boss).y < plaza.y - 2f, "submergiu por baixo do chão");
            yield return Until(() => brain.Snaps > 0, 2f);
            Ok(brain.AmbushHits == 1, $"bocada atingiu uma vez ({brain.AmbushHits}), boca={BossFx.Mouth(boss)}, alvo={p.Transform.position}");
            var view = plaza + boss.Rig.transform.right * 18f + Vector3.up * 4f;
            yield return FreeCam(view, Quaternion.LookRotation(plaza + Vector3.up * 2f - view), "megalodon_bocada", 61f);
            yield return new WaitForSecondsRealtime(.35f);
            yield return FreeCam(view, Quaternion.LookRotation(plaza + Vector3.up * 5f - view), "megalodon_emerge", 63f);
            yield return Until(() => !brain.Busy, 5f);
            MegalodonBrain.Force = "emboscada";
            p.Movement.Teleport(plaza + Vector3.up * .35f, true);
            yield return Until(() => brain.Ambushes >= 2, 15f);
            var escape = plaza + Vector3.right * 9f;
            p.Movement.Teleport(escape + Vector3.up * .35f, true);
            yield return Until(() => !brain.Busy, 6f);
            Ok(brain.Snaps == 2 && brain.AmbushHits == 1, "mudar de direção após o rosnado evita a bocada");
            Ok(brain.LandTime > .2f && brain.SeaTime > .2f && MegalodonBrain.Unstuck == rescue0,
                $"nado em terra {brain.LandTime:0.0}s e mar {brain.SeaTime:0.0}s sem resgate");

            // Cada ataque começa com o jogador parado na praça. Conservar o
            // nado entre testes para não misturar as contagens com ataques livres.
            foreach (string move in new[] { "corte", "cauda", "dentes" })
            {
                p.Movement.Teleport(plaza + Vector3.up * .35f, true);
                Physics.SyncTransforms();
                MegalodonBrain.Force = move;
                yield return Until(() => brain.Busy && MegalodonBrain.Force == null, 16f);
                MegalodonBrain.Force = "cerco";
                yield return new WaitForSecondsRealtime(move == "corte" ? 1.29f : 1.5f);
                var origin = BossFx.Center(boss);
                var eye = plaza + Vector3.up * 8f + boss.Rig.transform.right * 18f;
                yield return FreeCam(eye, Quaternion.LookRotation((plaza + origin) * .5f - eye), "megalodon_" + move, 65f);
                yield return Until(() => !brain.Busy, 6f);
                int count = move == "corte" ? MegalodonBrain.CrossingHits :
                    move == "cauda" ? MegalodonBrain.SweepHits : MegalodonBrain.FangHits;
                Ok(count == 1, $"{move} acertou uma única vez ({count})");
            }
            Ok(BossFx.Marks == marksBefore, "sem avisos de chão na praça");

            // Trajeto determinístico a 6 m/s. Atravessa a praça em linha reta
            // com a mesma velocidade antes e depois do rosnado.
            MegalodonBrain.Force = "cerco";
            yield return new WaitForSecondsRealtime(2.9f);
            var lane = plaza + Vector3.up * .9f - Vector3.right * 6f;
            int ambush0 = brain.Ambushes, bites0 = brain.AmbushHits;
            float runAt = Time.time;
            while (Time.time - runAt < 2.8f && brain.AmbushHits == bites0)
            {
                float dt = Time.time - runAt;
                p.Movement.Teleport(lane + Vector3.right * (6f * dt), true);
                if (dt >= .58f && brain.Ambushes == ambush0) MegalodonBrain.Force = "emboscada";
                yield return new WaitForFixedUpdate();
            }
            MegalodonBrain.Force = "cerco";
            Ok(brain.AmbushHits == bites0 + 1, "interceptou corrida constante de 6 m/s");
            WeaponPowers.IceHit(boss, 1.2f);
            Ok(brain.Busy && !WeaponPowers.IsFrozen(boss), "gelo não interrompe ataque em andamento");
            yield return Until(() => !brain.Busy, 5f);
            WeaponPowers.IceHit(boss, 1.2f);
            yield return new WaitForSecondsRealtime(.12f);
            Ok(WeaponPowers.IsFrozen(boss), "gelo prende durante a recuperação");
            yield return new WaitForSecondsRealtime(.6f);
            WeaponPowers.IceHit(boss, 1.2f);
            yield return new WaitForSecondsRealtime(.1f);
            Ok(!WeaponPowers.IsFrozen(boss), "gelo curto respeita recarga");

            // Bote
            MegalodonBrain.Force = "bote";
            yield return Until(() => MegalodonBrain.Lunges > 0, 25f);
            Ok(MegalodonBrain.Lunges > 0, "Bote aconteceu");
            if (MegalodonBrain.Lunges > 0)
            {
                yield return new WaitForSecondsRealtime(0.6f);
                yield return Overhead(MegalodonBrain.LastWarn, "megalodon_bote_aviso", 30f);
                yield return new WaitForSecondsRealtime(1.1f);
                if (skin)
                {
                    float gape = skin.GetBlendShapeWeight(skin.sharedMesh.GetBlendShapeIndex("Mandibula"));
                    Ok(gape > 80f, $"abriu a mandíbula no bote ({gape:0}%)");
                }
                var aim = BossFx.Center(boss);
                var eye = aim + boss.Rig.transform.right * 19f + boss.Rig.transform.forward * 13f + Vector3.up * 2f;
                yield return FreeCam(eye, Quaternion.LookRotation(aim - eye), "megalodon_bote_salto", 65f);
                yield return new WaitForSecondsRealtime(.66f);
                aim = BossFx.Center(boss) - boss.Rig.transform.forward * 3.5f;
                eye = aim + boss.Rig.transform.right * 21f + boss.Rig.transform.forward * 12f - Vector3.up * 2f;
                yield return FreeCam(eye, Quaternion.LookRotation(aim - eye), "megalodon_perfil", 58f);
                yield return Until(() => MegalodonBrain.Landings > 0, 8f);
                Ok(MegalodonBrain.Landings > 0, "bote caiu e explodiu");
                yield return Overhead(BossFx.Center(boss), "megalodon_bote_queda", 40f);
            }
            yield return Until(() => !BusyMeg(boss), 10f);

            if (skin) Ok(skin.GetBlendShapeWeight(skin.sharedMesh.GetBlendShapeIndex("Mandibula")) < 15f, "fechou a mandíbula depois da queda");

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
            Log($"  retornou ao mar {MegalodonBrain.Returns}x e foi solto da geometria {MegalodonBrain.Unstuck}x durante o teste");

            // Furia
            if (boss && !boss.IsDead)
            {
                yield return QaToPhase2(boss, () => MegalodonBrain.Phase2, "Furia");
                int eye = skin ? skin.sharedMesh.GetBlendShapeIndex("Pupilas") : -1;
                int ribs = skin ? skin.sharedMesh.GetBlendShapeIndex("Guelras") : -1;
                Ok(eye >= 0 && skin.GetBlendShapeWeight(eye) > 88f, "pupilas contraídas na Fúria");
                var mist = skin ? skin.sharedMaterials.FirstOrDefault(m => m && m.name == "Megalodon / Mortalha") : null;
                Ok(ribs >= 0 && skin.GetBlendShapeWeight(ribs) > 85f && mist && mist.GetColor("_BaseColor").a < .81f && mist.GetColor("_BaseColor").r > 1.8f,
                    "arcos branquiais abertos e pele espectral na Fúria");
                if (MarkerWorld("player_spawn", Vector3.zero, out var pier, out _))
                    p.LocalTeleport(pier + Vector3.up, 180f, true);
                Physics.SyncTransforms();
                int l0 = MegalodonBrain.Lunges;
                MegalodonBrain.Force = "bote";
                yield return Until(() => MegalodonBrain.Lunges >= l0 + 2, 25f);
                Ok(MegalodonBrain.Lunges >= l0 + 2, $"Furia: bote duplo ({MegalodonBrain.Lunges - l0} botes)");
                yield return new WaitForSecondsRealtime(1.92f);
                var look = BossFx.Center(boss) + boss.Rig.transform.forward * 1.5f;
                var side = look + boss.Rig.transform.right * 16f + boss.Rig.transform.forward * 12f + Vector3.up * 2f;
                yield return FreeCam(side, Quaternion.LookRotation(look-side), "megalodon_furia", 54f);
                yield return Until(() => !BusyMeg(boss), 12f);
            }
            if (boss && !boss.IsDead)
            {
                MegalodonBrain.Force = "cerco";
                var pos = BossFx.Center(boss);
                yield return new WaitForSecondsRealtime(1.25f);
                Ok(!BusyMeg(boss) && Flat(pos, BossFx.Center(boss)) > 3f, "retomou o nado depois do bote duplo");
                Log($"  retornos espectrais {MegalodonBrain.Returns}, resgates de emergência {MegalodonBrain.Unstuck}");
                Ok(MegalodonBrain.Unstuck == rescue0, "não precisou de teleporte de emergência");
            }
            Ok(BossFx.Marks == marksBefore && Vfx.Rings == ringsBefore, "sem faixas ou anéis no chão na luta toda");
            yield return QaEndFight(boss, godWas, ev0);
            Ok(RenderSettings.fogDensity > .019f || RenderSettings.fogMode == FogMode.Linear && RenderSettings.fogEndDistance < 90f,
                "névoa continua depois da luta");
        }

        private static bool BusyMeg(Creature boss)
        {
            var b = boss ? boss.GetComponent<MegalodonBrain>() : null;
            return b && b.Busy;
        }
    }
}
