using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ArquipelagoPerdido.Assets;
using ArquipelagoPerdido.Util;
using FishNet;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Poderes proprios das armas do mod (nao sao so reskin):
    ///  - Tridente de Coral: raio em cadeia, ate 3 criaturas perto do alvo levam metade do dano.
    ///  - Arpao: puxa a criatura atingida ate o atirador; tiro na agua tem chance de fisgar um peixe.
    ///  - Peixe-Espada Congelado: investida pra frente a cada golpe e congela o alvo por pouco tempo.
    ///  - Escopeta Glacial: congela as criaturas atingidas (param de nadar/se debater).
    ///  - Garrucha Pirata: coice que joga o atirador pra tras e tiro que arremessa o alvo (atributos em ModWeapons).
    ///  - Canhao de Mao: bala unica que explode no impacto.
    /// Tudo roda por eventos que o jogo ja sincroniza (ObserverHit das criaturas, projeteis replicados em todos os
    /// clientes, fisica de quem simula o item), entao funciona online sem RPC novo: dano e spawn so no servidor,
    /// efeito visual em todo mundo, empurrao em quem simula a fisica.
    /// </summary>
    internal static class WeaponPowers
    {
        public const byte Tridente = 230, Arpao = 231, Espada = 232, Escopeta = 233, Garrucha = 234, Canhao = 235;

        // dir minusculo marca acerto "derivado" (corrente do tridente) para nao encadear de novo
        /// <summary>Direcao minuscula: marca um acerto "silencioso" (OnCreatureHit ignora; nao dispara outra cadeia).</summary>
        internal static readonly Vector3 SilentDir = new Vector3(0f, 0.001f, 0f);
        private static readonly Vector3 ChainDir = SilentDir;

        /// <summary>Dano atual do tridente (tabela de afiacao no nivel em que o item esta).</summary>
        internal static int TridentDamage(Item item)
        {
            if (ServerSettings.OneShotEnabled) return 99999;
            var m = item ? item.GetComponentInChildren<Melee>(true) : null;
            try
            {
                var arr = m ? R.Get<SharpnessUpgrade[]>(typeof(Melee), m, "_sharpnessUpgrades") : null;
                if (arr != null && arr.Length > 0) return arr[Mathf.Clamp(m._syncedSharpnessIndex.Value, 0, arr.Length - 1)].Damage;
            }
            catch { }
            return 40;
        }
        private static readonly Vector2 UvIce = new Vector2(0.57812f, 0.45312f);
        private static readonly Vector2 UvBolt = new Vector2(0.51562f, 0.73438f);
        private static readonly Vector2 UvRope = new Vector2(0.20312f, 0.70312f);
        private static readonly Dictionary<int, float> LastBlast = new Dictionary<int, float>();
        private static readonly Dictionary<int, float> LastCatch = new Dictionary<int, float>();

        private static readonly Dictionary<int, (byte id, float t)> LastShot = new Dictionary<int, (byte, float)>();

        /// <summary>Marca qual arma o jogador acabou de disparar (roda em todos os clientes no efeito de tiro).</summary>
        public static void NoteShot(Weapon w)
        {
            var p = w ? w.Holder : null;
            if (p) LastShot[p.GetInstanceID()] = (w.ID, Time.time);
            if (Plugin.DevMode.Value) Plugin.L.LogInfo($"[poderes] tiro: {w.name} id {w.ID} por {(p ? p.name : "?")}");
        }

        /// <summary>Arma que disparou o projetil: a ultima que o dono atirou ha pouco (projetil de NPC/criatura nao conta).</summary>
        public static byte ShotId(Projectile pr)
        {
            if (pr == null || !pr.Owner || pr.FromNpc) return 0;
            return LastShot.TryGetValue(pr.Owner.GetInstanceID(), out var s) && Time.time - s.t < 4f ? s.id : (byte)0;
        }

        /// <summary>O jogador disparou essa arma ha menos de 'secs' segundos (NoteShot no efeito de tiro).</summary>
        internal static bool ShotRecently(Player p, byte id, float secs) =>
            p && LastShot.TryGetValue(p.GetInstanceID(), out var s) && s.id == id && Time.time - s.t < secs;

        public static byte HeldId(Player p)
        {
            if (!p || !p.Holding) return 0;
            var h = p.Holding.HeldItem;
            return h ? h.ID : (byte)0;
        }

        internal static Vector3 HandPos(Player p) => p.CamObject ? p.CamObject.position + p.CamObject.forward * 0.6f - Vector3.up * 0.25f : OwnerPos(p) + Vector3.up * 1.3f;

        // ------------------------------------------------------------------ acerto em criatura (todos os clientes)

        public static void OnCreatureHit(Creature c, Player who, Vector3 pos, Vector3 dir, int dmg)
        {
            if (TridentThrow.IsBurstDir(dir)) { if (!who || who.Owner == null || !who.Owner.IsLocalClient) TridentThrow.BurstFx(pos); return; }
            if (!c || !who || dir.sqrMagnitude < 1e-4f) return;
            switch (HeldId(who))
            {
                case Tridente: Chain(c, who, pos, dmg); break;
                case Arpao:
                    // so o acerto do proprio tiro (logo depois de atirar): dano de queda/impacto com o arpao na mao
                    // nao puxa nem marca de novo (antes virava um laco de puxoes)
                    if (ShotRecently(who, Arpao, 0.6f)) { Pull(c, who, pos); HarpoonMark.Apply(c, who); }
                    break;
                case Escopeta: Freeze(c, c.BossType == BossType.None ? 3.5f : 1.2f); break;
                case Espada: ModSounds.PlayAt("espada_hit", pos, 0.9f); Freeze(c, c.BossType == BossType.None ? 1.5f : 0.5f); break;
            }
        }

        private static void Chain(Creature c, Player who, Vector3 pos, int dmg)
        {
            var near = new List<Creature>();
            foreach (var col in Physics.OverlapSphere(pos, 7f, ~0, QueryTriggerInteraction.Ignore))
            {
                var it = ItemManager.Get(col);
                var cr = it ? it.Creature : null;
                if (!cr || cr == c || cr.IsDead || near.Contains(cr) || cr.IsInInventory || cr.Holder) continue;
                near.Add(cr);
            }
            var alvos = near.OrderBy(x => (x.transform.position - pos).sqrMagnitude).Take(3).ToList();
            Plugin.L.LogInfo($"[poderes] tridente: raio em {alvos.Count} criatura(s)");
            ModSounds.PlayAt("tridente_hit", pos, 0.8f);
            if (alvos.Count > 0) ModSounds.PlayAt("tridente_raio", pos, 1f);
            foreach (var cr in alvos)
            {
                Beam(pos, cr.transform.position, UvBolt, 0.07f, 0.25f, true);
                if (Server.Instance && Server.Instance.IsServerInitialized)
                {
                    int d = Mathf.Max(1, dmg / 2);
                    cr.ServerChangeHp(d);
                    cr.ObserverHit(who, cr.transform.position, ChainDir, d);
                }
            }
        }

        private static void Pull(Creature c, Player who, Vector3 pos)
        {
            Beam(HandPos(who), pos, UvRope, 0.03f, 0.5f, false);
            ModSounds.PlayAt("arpao_carretel", pos, 0.8f);
            Plugin.L.LogInfo($"[poderes] arpao: puxando {c.name} (simula aqui={(c.RigidbodySync && c.RigidbodySync.IsSimulatedLocal)})");
            if (c.BossType != BossType.None || !c.RigidbodySync || !c.RigidbodySync.IsSimulatedLocal || !c.Rig || c.Rig.isKinematic) return;
            var to = OwnerPos(who) - c.transform.position;
            float dist = to.magnitude;
            if (dist < 2f) return;
            var flat = new Vector3(to.x, 0f, to.z);
            var v = flat.normalized * Mathf.Min(22f, dist * 1.6f) + Vector3.up * Mathf.Clamp(dist * 0.35f + to.y, 3f, 9f);
            c.Rig.linearVelocity = v;
        }

        // ------------------------------------------------------------------ congelamento

        /// <summary>
        /// Carencia do gelo em chefes. A Escopeta atira a cada 0,22 s (varios chumbos por tiro) e Hold estende o gelo,
        /// entao sem carencia o minichefe e o Megalodon ficavam presos para sempre.
        /// </summary>
        public const float BossFreezeCooldown = 6f;

        public static void Freeze(Creature c, float secs)
        {
            var g = c.GetComponent<Gelo>() ?? c.gameObject.AddComponent<Gelo>();
            if (c.BossType != BossType.None && !g.TakeBossWindow(secs, BossFreezeCooldown)) return;
            if (!g.Active)
            {
                Plugin.L.LogInfo($"[poderes] gelo: {c.name} congelado por {secs:0.#}s");
                ModSounds.PlayAt("gelo_congela", c.transform.position, 0.9f);
            }
            g.Hold(secs);
        }

        public static bool IsFrozen(Component c)
        {
            var g = c ? c.GetComponent<Gelo>() : null;
            return g && g.Active;
        }

        internal sealed class Gelo : MonoBehaviour
        {
            private float _until;
            private GameObject _block;
            private Creature _c;
            private float _bossReady;
            public bool Active => Time.time < _until;

            /// <summary>Chefe: congela so se nao estiver congelado e a carencia tiver passado; ja marca a proxima janela.</summary>
            public bool TakeBossWindow(float secs, float cooldown)
            {
                if (Active || Time.time < _bossReady) return false;
                _bossReady = Time.time + secs + cooldown;
                return true;
            }

            public void Hold(float secs)
            {
                _c = GetComponent<Creature>();
                _until = Mathf.Max(_until, Time.time + secs);
                if (!_block)
                {
                    var rs = GetComponentsInChildren<Renderer>().Where(r => r.enabled && !(r is ParticleSystemRenderer)).ToArray();
                    if (rs.Length == 0) return;
                    var b = rs[0].bounds;
                    foreach (var r in rs) b.Encapsulate(r.bounds);
                    _block = MakeBox("ArqGelo", UvIce, true);
                    _block.transform.SetParent(transform, true);
                    _block.transform.position = b.center;
                    _block.transform.rotation = Quaternion.identity;
                    _block.transform.localScale = Vector3.one;
                    var ls = transform.lossyScale;
                    _block.transform.localScale = new Vector3(b.size.x * 1.15f / Mathf.Max(0.001f, ls.x), b.size.y * 1.15f / Mathf.Max(0.001f, ls.y), b.size.z * 1.15f / Mathf.Max(0.001f, ls.z));
                }
                _block.SetActive(true);
            }

            private void FixedUpdate()
            {
                if (!Active)
                {
                    if (_block && _block.activeSelf)
                    {
                        _block.SetActive(false);
                        ModSounds.PlayAt("gelo_quebra", transform.position, 0.8f);
                    }
                    return;
                }
                if (_c && _c.RigidbodySync && _c.RigidbodySync.IsSimulatedLocal && _c.Rig && !_c.Rig.isKinematic)
                {
                    // parado na agua; fora d'agua ainda cai (gelo pesa)
                    var v = _c.Rig.linearVelocity;
                    bool under = transform.position.y < WaterManager.WaterHeight;
                    _c.Rig.linearVelocity = under ? v * 0.5f : new Vector3(v.x * 0.5f, Mathf.Min(v.y, 0f), v.z * 0.5f);
                    _c.Rig.angularVelocity *= 0.3f;
                }
            }

            private void OnDestroy()
            {
                if (_block) Destroy(_block);
            }
        }

        // ------------------------------------------------------------------ projeteis (impacto)

        public static void OnProjectileHit(ProjectileManager pm, Projectile pr, RaycastHit hit)
        {
            var id = ShotId(pr);
            if (id != Canhao && id != Arpao) return;
            if (id == Arpao && pr.IsLocal) AnchorHarpoon(hit);
            bool server = pm.IsServerInitialized;
            bool level = hit.transform && hit.transform.CompareTag("Level");
            bool water = level && hit.point.y < WaterManager.WaterHeight;
            var entry = hit.point;
            if (water)
            {
                var n = pr.Velocity.normalized;
                if (Mathf.Abs(n.y) > 1e-5f)
                {
                    float k = (WaterManager.WaterHeight - pr.Position.y) / n.y;
                    if (k >= 0f) entry = pr.Position + n * k;
                }
                entry.y = WaterManager.GetWaterHeight(entry);
            }

            if (id == Canhao)
            {
                if (!server) return;
                int key = pr.Owner.GetInstanceID();
                if (LastBlast.TryGetValue(key, out var t) && Time.time - t < 0.3f) return;
                LastBlast[key] = Time.time;
                var at = water ? entry : hit.point - pr.Velocity.normalized * 0.3f;
                // espoleta de seguranca: colado no atirador nao explode (so o tiro normal)
                if ((at - OwnerPos(pr.Owner)).sqrMagnitude < SafeDist * SafeDist) return;
                Plugin.L.LogInfo($"[poderes] canhao: explosao em {at}, a {Vector3.Distance(at, OwnerPos(pr.Owner)):0.0} m do atirador");
                Blast(at, pr.Owner);
            }
            // arpao na agua: tratado em OnProjectileWater (o jogo chama HitWater nos dois caminhos)
        }

        /// <summary>Ancora da corda (so o tiro local): chao/pedra/barco/chefe puxam o jogador; criatura comum, nao.</summary>
        private static void AnchorHarpoon(RaycastHit hit)
        {
            if (!hit.collider) return;
            var cr = hit.collider.GetComponentInParent<Creature>();
            bool pulls = !cr || cr.BossType != BossType.None;
            HarpoonRope.SetAnchor(hit.point, cr ? cr.transform : hit.collider.transform, pulls);
        }

        /// <summary>Projetil sendo processado agora (o caminho da agua do jogo nao passa o projetil adiante).</summary>
        [ThreadStatic] internal static Projectile Current;

        /// <summary>Projetil que caiu na agua sem bater em nada (mar aberto).</summary>
        public static void OnProjectileWater(ProjectileManager pm, Projectile pr, Vector3 pos)
        {
            var id = ShotId(pr);
            if (id == 0) return;
            pos.y = WaterManager.GetWaterHeight(pos);
            if (id == Canhao)
            {
                // bala de canhao no mar: explode embaixo d'agua (e a explosao do jogo faz os peixes boiarem)
                if ((pos - OwnerPos(pr.Owner)).sqrMagnitude < SafeDist * SafeDist) return;
                ModSounds.PlayAt("canhao_agua", pos, 1f);
                if (!pm.IsServerInitialized) return;
                int key = pr.Owner.GetInstanceID();
                if (LastBlast.TryGetValue(key, out var t) && Time.time - t < 0.3f) return;
                LastBlast[key] = Time.time;
                Plugin.L.LogInfo($"[poderes] canhao: explosao na agua em {pos}");
                Blast(pos + Vector3.down * 0.6f, pr.Owner);
                return;
            }
            if (id != Arpao) return;
            Beam(HandPos(pr.Owner), pos, UvRope, 0.03f, 0.6f, false);
            // pesca de arpao: so longe da margem (>= 8 m do atirador) e no maximo 1 peixe a cada 3 s por jogador
            int okey = pr.Owner.GetInstanceID();
            bool longe = (pos - OwnerPos(pr.Owner)).sqrMagnitude >= 8f * 8f;
            bool pronto = !LastCatch.TryGetValue(okey, out var lc) || Time.time - lc > 3f;
            bool pega = pm.IsServerInitialized && longe && pronto && UnityEngine.Random.value < 0.45f;
            if (pega) LastCatch[okey] = Time.time;
            Plugin.L.LogInfo($"[poderes] arpao no mar em {pos}: {(pega ? "fisgou" : "nada")}");
            if (pega) { Catch(pos, pr.Owner); ModSounds.PlayAt("arpao_fisgou", pos, 1f); }
        }

        /// <summary>Tiro instantaneo (arpao = base sniper) que passa por cima do mar sem bater em nada.</summary>
        public static void OnHitScan(ProjectileManager pm, Projectile pr, ProjectileType type)
        {
            var id = ShotId(pr);
            if (Plugin.DevMode.Value) Plugin.L.LogInfo($"[poderes] hitscan id {id} vel {pr.Velocity}");
            if (id != Arpao && id != Canhao) return;
            var dir = pr.Velocity.normalized;
            if (id == Arpao)
            {
                // arpao visivel voando ate o que o tiro instantaneo acertou (ou ate a agua / 80 m)
                Vector3 end = pr.Position + dir * 80f;
                if (Physics.SphereCast(pr.Position, type.WidthRadius, dir, out var h, 80f, GameInfo.ProjectileHitLayer))
                {
                    end = h.point;
                    if (pr.IsLocal) AnchorHarpoon(h);
                }
                if (dir.y < -1e-3f)
                {
                    float kw = (WaterManager.WaterHeight - pr.Position.y) / dir.y;
                    if (kw > 0f && kw < (end - pr.Position).magnitude) end = pr.Position + dir * kw;
                }
                ProjectileVisuals.Harpoon(pr.Position, end);
            }
            if (dir.y > -1e-3f) return;
            float wh = WaterManager.WaterHeight;
            float k = (wh - pr.Position.y) / dir.y;
            if (k <= 0f || k > 120f) return;
            if (Physics.SphereCast(pr.Position, type.WidthRadius, dir, out var hit, k, GameInfo.ProjectileHitLayer)) return;
            OnProjectileWater(pm, pr, pr.Position + dir * k);
        }

        /// <summary>Posicao real do corpo do jogador (o transform do objeto Player fica parado; o corpo e Player.Transform).</summary>
        internal static Vector3 OwnerPos(Player p) => p ? (p.Transform ? p.Transform.position : p.transform.position) : Vector3.zero;

        private static Item _dynamite;
        private static float _safe = -1f;

        /// <summary>Espoleta de seguranca: raio mortal da dinamite do jogo + folga (o atirador nunca se explode).</summary>
        private static float SafeDist
        {
            get
            {
                if (_safe > 0f) return _safe;
                float r = 3.5f;
                try
                {
                    var d = Dynamite;
                    var info = d && d.Explosive ? R.Get<ExplosionInfo>(typeof(Explosive), d.Explosive, "_explosionInfo") : null;
                    if (info != null) r = Mathf.Max(R.Get<float>(typeof(ExplosionInfo), info, "damageRadius"), R.Get<float>(typeof(ExplosionInfo), info, "_forceRadius"));
                }
                catch { }
                _safe = Mathf.Max(6f, r + 2.5f);
                Plugin.L.LogInfo($"[poderes] canhao: raio da dinamite {r:0.0} m, espoleta de seguranca {_safe:0.0} m");
                return _safe;
            }
        }

        private static Item Dynamite
        {
            get
            {
                if (_dynamite) return _dynamite;
                var nameTo = R.GetStatic<Dictionary<string, Item>>(typeof(GameInfo), "_nameToSpawnable");
                _dynamite = nameTo.TryGetValue("dynamite", out var d) ? d : nameTo.Values.FirstOrDefault(i => i && i.Explosive);
                return _dynamite;
            }
        }

        /// <summary>
        /// Explosao de verdade do jogo: dinamite criada no servidor e detonada na hora.
        /// scale multiplica raio, forca e dano (o /explode usa 2); 1 = a dinamite normal do jogo.
        /// </summary>
        internal static void Blast(Vector3 pos, Player owner, float scale = 1f)
        {
            var prefab = Dynamite;
            var em = ExplosionManager.Instance;
            if (!prefab || !em) return;
            var it = Object.Instantiate(prefab, pos, Quaternion.identity);
            em.Spawn(it.gameObject);
            if (!it.Explosive) return;
            if (Math.Abs(scale - 1f) > 0.01f)
            {
                // copia propria: o ExplosionInfo e um objeto compartilhado com o prefab, e mexer nele estragaria
                // todas as dinamites seguintes
                var baseInfo = R.Get<ExplosionInfo>(typeof(Explosive), it.Explosive, "_explosionInfo");
                var scaled = ScaleExplosion(baseInfo, scale);
                if (scaled != null) R.Set(typeof(Explosive), it.Explosive, "_explosionInfo", scaled);
            }
            it.Explosive.ForceExplode(owner, instant: true);
            // O servidor so detona quando a propria RPC ObserverActivate volta para ele (_isActivated). Sozinho volta na
            // hora; online (Steam), com outro jogador, a RPC de um objeto recem-criado pode nao chegar e a dinamite nao
            // explodia. Aplica a ativacao direto no servidor (a RPC que chegar depois nao muda nada).
            try
            {
                ActivateLogic?.Invoke(it.Explosive, new object[] { InstanceFinder.TimeManager.Tick, true, true, owner });
            }
            catch (Exception e) { Plugin.L.LogWarning("[poderes] ativacao da dinamite: " + e.Message); }
            Pending.Add(it.Explosive);
        }

        /// <summary>Copia de um ExplosionInfo com raio, forca e dano multiplicados.</summary>
        internal static ExplosionInfo ScaleExplosion(ExplosionInfo src, float scale)
        {
            if (src == null) return null;
            try
            {
                var copy = new ExplosionInfo();
                foreach (var f in AccessTools.GetDeclaredFields(typeof(ExplosionInfo)))
                {
                    if (f.IsStatic) continue;
                    f.SetValue(copy, f.GetValue(src));
                }
                foreach (var name in new[] { "damageRadius", "_forceRadius", "_itemForce", "_boatForce", "_playerForce", "_screenShakeAmount" })
                {
                    var f = AccessTools.Field(typeof(ExplosionInfo), name);
                    if (f != null && f.FieldType == typeof(float)) f.SetValue(copy, (float)f.GetValue(copy) * scale);
                }
                var dmg = AccessTools.Field(typeof(ExplosionInfo), "_damage");
                if (dmg != null) dmg.SetValue(copy, (int)Mathf.Round((int)dmg.GetValue(copy) * scale));
                // fere tambem quem esta na agua, e pode explodir mais de uma vez
                AccessTools.Field(typeof(ExplosionInfo), "_hasUnderwaterExplosion")?.SetValue(copy, false);
                AccessTools.Field(typeof(ExplosionInfo), "_onlyExplodeOnce")?.SetValue(copy, false);
                return copy;
            }
            catch (Exception e) { Plugin.L.LogWarning("[poderes] escala da explosao: " + e.Message); return null; }
        }

        private static readonly MethodInfo ActivateLogic =
            AccessTools.GetDeclaredMethods(typeof(Explosive)).FirstOrDefault(m => m.Name.StartsWith("RpcLogic___ObserverActivate___"));

        /// <summary>Dinamites do canhao ainda nao detonadas (para o log de conferencia).</summary>
        internal static readonly HashSet<Explosive> Pending = new HashSet<Explosive>();

        /// <summary>Arpao na agua: fisga um peixe da regiao (mesma tabela da dinamite) e arremessa pro atirador.</summary>
        private static void Catch(Vector3 pos, Player owner)
        {
            var em = ExplosionManager.Instance;
            var cm = CreatureManager.Instance;
            if (!em || !cm) return;
            var weights = R.Get<List<ItemInfoWeight>>(typeof(ExplosionManager), em, "_explodabaleItemWeights");
            var f = weights != null ? cm.GetRandomItem(pos, weights) : null;
            if (!f || !f.ItemToSpawn) return;
            var spawn = pos + Vector3.down * 0.3f;
            var it = Object.Instantiate(f.ItemToSpawn, spawn, Quaternion.Euler(0f, UnityEngine.Random.Range(0, 360), 0f));
            if (it.Creature) it.Creature.ServerKillOnSpawn();
            em.Spawn(it.gameObject);
            var to = OwnerPos(owner) + Vector3.up - spawn;
            const float T = 1.1f;
            var v = new Vector3(to.x / T, to.y / T + 0.5f * -Physics.gravity.y * T, to.z / T);
            it.RigidbodySync.StartSimulateLocal();
            it.Rig.linearVelocity = v;
        }

        // ------------------------------------------------------------------ investida da espada

        private static float _lastLunge = -10f;

        public static void OnMeleeAttack(Melee m, bool fromLocal, Transform target = null)
        {
            if (!fromLocal || !m || m.ID != Espada) return;
            if (Time.time - _lastLunge < 0.8f) return;
            _lastLunge = Time.time;
            var p = m.Holder;
            if (!p || !p.CamObject || !p.Movement) return;
            var f = p.CamObject.forward;
            f.y = 0f;
            p.Movement.Knockback(f.normalized * 11f + Vector3.up * 1.5f);
            // na posicao do jogador: em Vector3.zero o som caia a ~1 km das ilhas do mod e ninguem ouvia
            ModSounds.PlayAt("espada_investida", OwnerPos(p), 0.9f);
            Plugin.L.LogInfo("[poderes] espada: investida");
        }

        // ------------------------------------------------------------------ visuais

        private static Mesh _box;
        private static readonly Dictionary<string, Mesh> BoxByUv = new Dictionary<string, Mesh>();

        private static GameObject MakeBox(string name, Vector2 uv, bool glow)
        {
            string k = uv.x + "," + uv.y + glow;
            if (!BoxByUv.TryGetValue(k, out var m) || !m)
            {
                var src = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
                m = new Mesh { name = "ArqBox" };
                var v = src ? src.vertices : null;
                if (v == null || v.Length == 0)
                {
                    var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    var mf = tmp.GetComponent<MeshFilter>().sharedMesh;
                    m.vertices = mf.vertices; m.normals = mf.normals; m.triangles = mf.triangles;
                    Object.Destroy(tmp);
                }
                else { m.vertices = v; m.normals = src.normals; m.triangles = src.triangles; }
                m.uv = Enumerable.Repeat(uv, m.vertexCount).ToArray();
                MeshFix.Finish(m, null, glow);
                m.RecalculateBounds();
                BoxByUv[k] = m;
            }
            var go = new GameObject(name);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = ModMaterials.Default;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        /// <summary>Feixe fino (raio/corda) de a ate b que some sozinho.</summary>
        /// <summary>Pedaco de corda (caixa fina com a cor da corda), para quem precisa redesenhar todo quadro.</summary>
        internal static GameObject RopeBox() => MakeBox("ArqCorda", UvRope, false);

        public static void Beam(Vector3 a, Vector3 b, Vector2 uv, float width, float life, bool zigzag)
        {
            try
            {
                if (!zigzag) { Segment(a, b, uv, width, life); return; }
                var prev = a;
                const int N = 4;
                for (int i = 1; i <= N; i++)
                {
                    var p = Vector3.Lerp(a, b, i / (float)N);
                    if (i < N) p += UnityEngine.Random.insideUnitSphere * 0.35f;
                    Segment(prev, p, uv, width, life);
                    prev = p;
                }
            }
            catch (Exception e) { Plugin.L.LogWarning("[poderes] feixe: " + e.Message); }
        }

        private static void Segment(Vector3 a, Vector3 b, Vector2 uv, float width, float life)
        {
            var d = b - a;
            if (d.sqrMagnitude < 1e-4f) return;
            var go = MakeBox("ArqFeixe", uv, uv == UvBolt);
            go.transform.position = (a + b) * 0.5f;
            go.transform.rotation = Quaternion.LookRotation(d);
            go.transform.localScale = new Vector3(width, width, d.magnitude);
            Object.Destroy(go, life);
        }
    }

    // ---------------------------------------------------------------------- ganchos

    [HarmonyPatch]
    internal static class P_CreatureObserverHit
    {
        static MethodBase TargetMethod() =>
            AccessTools.GetDeclaredMethods(typeof(Creature)).First(m => m.Name.StartsWith("RpcLogic___ObserverHit___"));

        static void Postfix(Creature __instance, object[] __args)
        {
            if ((int)__args[3] < 0) return; // evento de chefe (BossFx), nao e acerto
            try { WeaponPowers.OnCreatureHit(__instance, __args[0] as Player, (Vector3)__args[1], (Vector3)__args[2], (int)__args[3]); }
            catch (Exception e) { Plugin.L.LogWarning("[poderes] acerto: " + e.Message); }
        }
    }

    /// <summary>Confirma no log que a dinamite do canhao explodiu de verdade (servidor).</summary>
    [HarmonyPatch(typeof(ExplosionManager), nameof(ExplosionManager.ServerExplode))]
    internal static class P_CannonBlastDone
    {
        static void Postfix(Item item)
        {
            try
            {
                if (item && item.Explosive && WeaponPowers.Pending.Remove(item.Explosive))
                    Plugin.L.LogInfo($"[poderes] canhao: dinamite explodiu em {item.transform.position}");
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(ProjectileManager), "Hit")]
    internal static class P_ProjectileHit
    {
        static void Postfix(ProjectileManager __instance, Projectile projectile, RaycastHit hit)
        {
            try { WeaponPowers.OnProjectileHit(__instance, projectile, hit); }
            catch (Exception e) { Plugin.L.LogWarning("[poderes] projetil: " + e.Message); }
        }
    }

    [HarmonyPatch(typeof(ProjectileManager), "UpdateProjectileScan")]
    internal static class P_ProjectileScan
    {
        static void Prefix(Projectile projectile) => WeaponPowers.Current = projectile;
        static void Postfix() => WeaponPowers.Current = null;
    }

    [HarmonyPatch(typeof(ProjectileManager), "HitScan")]
    internal static class P_HitScan
    {
        static void Prefix(ProjectileManager __instance, Projectile projectile, ProjectileType type)
        {
            try { WeaponPowers.OnHitScan(__instance, projectile, type); }
            catch (Exception e) { Plugin.L.LogWarning("[poderes] hitscan: " + e.Message); }
        }
    }

    [HarmonyPatch(typeof(ProjectileManager), "HitWater")]
    internal static class P_ProjectileWater
    {
        static void Postfix(ProjectileManager __instance, Vector3 pos)
        {
            try { WeaponPowers.OnProjectileWater(__instance, WeaponPowers.Current, pos); }
            catch (Exception e) { Plugin.L.LogWarning("[poderes] agua: " + e.Message); }
        }
    }

    [HarmonyPatch(typeof(Melee), "StartAttacking")]
    internal static class P_MeleeStart
    {
        static void Prefix(Melee __instance, Transform target, bool calledFromLocal)
        {
            try { WeaponPowers.OnMeleeAttack(__instance, calledFromLocal, target); }
            catch (Exception e) { Plugin.L.LogWarning("[poderes] golpe: " + e.Message); }
        }
    }

    /// <summary>
    /// Marca qual arma o jogador disparou, em todos os clientes (o projetil nao carrega a arma de origem).
    /// O som do tiro vem da sequencia da propria arma, posta em ModWeapons.ApplySounds.
    /// </summary>
    [HarmonyPatch(typeof(Weapon), nameof(Weapon.ShootEffects))]
    internal static class P_NoteShot
    {
        static void Postfix(Weapon __instance)
        {
            try { WeaponPowers.NoteShot(__instance); }
            catch (Exception e) { Plugin.L.LogWarning("[poderes] tiro: " + e.Message); }
        }
    }

    /// <summary>Grito de entrada dos chefes do mod.</summary>
    [HarmonyPatch(typeof(BossManager), nameof(BossManager.InitializeBossFight))]
    internal static class P_BossCue
    {
        static void Postfix(Creature creature)
        {
            try
            {
                if (!creature) return;
                string key = creature.ID == 204 ? "jamanta" : creature.ID == 214 ? "coruja" : creature.ID == 225 ? "megalodon" : null;
                if (key != null) ModSounds.BossCue(key, creature.transform.position);
                JamantaBrain.Attach(creature);
                CorujaBrain.Attach(creature);
                MegalodonBrain.Attach(creature);
                MegFin.Attach(creature); // barbatana: em todo cliente
                OwlNoShove.Attach(creature); // o corpo da coruja nao carrega o jogador: em todo cliente
            }
            catch (Exception e) { Plugin.L.LogWarning("[poderes] som chefe: " + e.Message); }
        }
    }

    /// <summary>Som de sacar a arma do mod.</summary>
    [HarmonyPatch(typeof(Item), nameof(Item.OnPickUp))]
    internal static class P_EquipSound
    {
        static void Postfix(Item __instance)
        {
            try
            {
                var d = ModWeapons.ById(__instance.ID);
                if (d?.Equip != null) ModSounds.PlayAt(d.Equip, __instance.transform.position, 0.8f);
            }
            catch { }
        }
    }

    /// <summary>Peixe congelado nao nada nem se debate.</summary>
    [HarmonyPatch]
    internal static class P_FrozenMovement
    {
        static IEnumerable<MethodBase> TargetMethods() =>
            typeof(Fish).Assembly.GetTypes()
                .Where(t => typeof(Fish).IsAssignableFrom(t))
                .Select(t => t.GetMethod("UpdateMovement", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                .Where(m => m != null);

        static bool Prefix(Component __instance) => !WeaponPowers.IsFrozen(__instance);
    }
}
