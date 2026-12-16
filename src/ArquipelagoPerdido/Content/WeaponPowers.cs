using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using ArquipelagoPerdido.Assets;
using ArquipelagoPerdido.Util;
using FishNet;
using FishNet.Connection;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Poderes proprios das armas do mod (nao sao so reskin):
    ///  - Tridente de Coral: raio em cadeia, ate 3 criaturas perto do alvo levam metade do dano.
    ///  - Arpao: puxa a criatura atingida ate o atirador; tiro na agua tem chance de fisgar um peixe.
    ///  - Kar 98 da Coruja: o tiro gelado deixa a criatura lenta (KarSlow).
    ///  - Garrucha Pirata: coice que joga o atirador pra tras e tiro que arremessa o alvo (atributos em ModWeapons).
    ///  - Canhao de Mao: bala unica que explode no impacto.
    /// Tudo roda por eventos que o jogo ja sincroniza (ObserverHit das criaturas, projeteis replicados em todos os
    /// clientes, fisica de quem simula o item), entao funciona online sem RPC novo: dano e spawn so no servidor,
    /// efeito visual em todo mundo, empurrao em quem simula a fisica.
    /// </summary>
    internal static class WeaponPowers
    {
        public const byte Tridente = 230, Arpao = 231, Garrucha = 234, Canhao = 235, Kar98 = 236;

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
        private static readonly Dictionary<int, float> LastCatch = new Dictionary<int, float>();

        private static readonly Dictionary<int, (byte id, float t)> LastShot = new Dictionary<int, (byte, float)>();

        /// <summary>Marca qual arma o jogador acabou de disparar (roda em todos os clientes no efeito de tiro).</summary>
        public static void NoteShot(Weapon w)
        {
            var p = w ? w.Holder : null;
            if (p) LastShot[p.GetInstanceID()] = (w.ID, Time.time);
            if (Plugin.DevMode.Value) Plugin.L.LogInfo($"[poderes] tiro: {w.name} id {w.ID} por {(p ? p.name : "?")}");
        }

        private sealed class ProjectileSource
        {
            internal byte WeaponId;
            internal bool CannonImpact;
            /// <summary>Arpaozinho da gatling (1.2.5): sem corda, sem ancora e sem pesca.</summary>
            internal bool Gatling;
        }

        /// <summary>O ultimo tiro de arpao registrado saiu com a gatling montada.</summary>
        internal static bool LastShotWasGatling { get; private set; }

        internal static bool IsGatling(Projectile projectile) =>
            projectile != null && Sources.TryGetValue(projectile, out var source) && source.Gatling;

        private static readonly ConditionalWeakTable<Projectile, ProjectileSource> Sources =
            new ConditionalWeakTable<Projectile, ProjectileSource>();

        public static void TrackSource(Projectile projectile, WeaponInfo info)
        {
            var weapon = info?.Weapon;
            // qualquer arma do mod (antes era a faixa 230..235 fixa: a 236 ficava de fora em silencio)
            if (weapon && ModWeapons.ById(weapon.ID) != null)
            {
                bool gatling = HarpoonGatling.IsMounted(weapon);
                if (weapon.ID == Arpao) LastShotWasGatling = gatling;
                Sources.Add(projectile, new ProjectileSource { WeaponId = weapon.ID, Gatling = gatling });
            }
        }

        public static byte ShotId(Projectile projectile)
        {
            if (projectile == null || !projectile.Owner || projectile.FromNpc) return 0;
            return Sources.TryGetValue(projectile, out var source) ? source.WeaponId : (byte)0;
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
                case Tridente: Chain(c, who, pos, dir, dmg); break;
                case Arpao:
                    // so o acerto do proprio tiro (logo depois de atirar): dano de queda/impacto com o arpao na mao
                    // nao puxa nem marca de novo (antes virava um laco de puxoes). 1.2.5: a gatling nao marca nem puxa
                    if (HarpoonGatling.IsMounted(who.Holding ? who.Holding.HeldItem : null)) break;
                    if (ShotRecently(who, Arpao, 0.6f)) { Pull(c, who, pos); HarpoonMark.Apply(c, who); }
                    break;
                case Kar98:
                    if (ShotRecently(who, Kar98, 0.6f)) KarSlow.Apply(c, pos);
                    break;
            }
        }

        private static void Chain(Creature c, Player who, Vector3 pos, Vector3 dir, int dmg)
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
            // peso do acerto: mais forte quando a corrente pega mais bichos. Sem anel solto: quem veste o alvo e o Envolve.
            Impact(pos, who, dir, 1f + alvos.Count * 0.2f, anel: false);
            Envolve(c, 0.55f, 1.3f);
            foreach (var cr in alvos)
            {
                Bolt(pos, cr.transform.position);
                Envolve(cr, 0.45f, 1f); // cada bicho da corrente tambem veste a descarga
                if (Server.Instance && Server.Instance.IsServerInitialized)
                {
                    int d = Mathf.Max(1, dmg / 2);
                    cr.ServerChangeHp(d);
                    cr.ObserverHit(who, cr.transform.position, ChainDir, d);
                }
            }
        }

        /// <summary>Puxoes de criatura pelo arpao desde que o jogo abriu (QA).</summary>
        internal static int Pulls { get; private set; }

        private static void Pull(Creature c, Player who, Vector3 pos)
        {
            Pulls++;
            Beam(HandPos(who), pos, UvRope, 0.03f, 0.5f, false);
            ModSounds.PlayAt("arpao_corda", pos, 0.9f); // 1.1.5: a corda tem som proprio (o carretel e so do puxao do jogador)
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
        /// Carencia do gelo em chefes: Hold estende o gelo, entao sem carencia um grupo atirando deixava o minichefe e o
        /// Megalodon presos para sempre (era o caso da Escopeta Glacial, que saiu na 1.2.3).
        /// </summary>
        public const float BossFreezeCooldown = 6f;

        // O gelo só prende o espectro entre os golpes. O servidor confirma
        // o efeito para que ninguém veja um ataque parar só na sua tela.
        internal static void IceHit(Creature c, float secs)
        {
            if (c.ID != 225) { Freeze(c, secs); return; }
            if (!c.IsServerInitialized || c.IsDead) return;
            var brain = c.GetComponent<MegalodonBrain>();
            if (brain && brain.TryFreezeWindow())
                BossFx.Send(c, BossFx.MegFrozen, c.transform.position, new Vector3(secs * .5f, 0, 0));
        }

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
            if (id == Arpao)
            {
                if (pr.IsLocal && !IsGatling(pr)) AnchorHarpoon(hit);
                return;
            }

            var direction = pr.Velocity.normalized;
            if (hit.transform.CompareTag("Level") && hit.point.y < WaterManager.WaterHeight)
            {
                var entry = hit.point;
                if (Mathf.Abs(direction.y) > 1e-5f)
                {
                    float distance = (WaterManager.WaterHeight - pr.Position.y) / direction.y;
                    if (distance >= 0f) entry = pr.Position + direction * distance;
                }
                OnProjectileWater(pm, pr, entry);
                return;
            }
            CannonImpact(pm, pr, hit.point - direction * 0.3f, false);
        }

        private static void CannonImpact(ProjectileManager pm, Projectile projectile, Vector3 point, bool water)
        {
            if (!Sources.TryGetValue(projectile, out var source) || source.CannonImpact) return;
            source.CannonImpact = true;

            // 1.2.3: sem espoleta de seguranca (pedido do dono): explode onde bater, ate colado no atirador
            if (water && pm.IsClientInitialized) ModSounds.PlayAt("canhao_agua", point, 1f);
            if (!pm.IsServerInitialized) return;
            Plugin.L.LogInfo($"[poderes] canhao: impacto {(water ? "na agua" : "em terra")} em {point}");
            Blast(water ? point + Vector3.down * 0.6f : point, projectile.Owner, damage: Mathf.RoundToInt(projectile.Damage * CannonBlastMul));
        }

        /// <summary>
        /// 1.2.3: a explosao do canhao vale CannonBlastMul vezes o chumbo (entao sobe com a municao, que antes so mexia no
        /// chumbo direto) e nao leva o bonus de 5% da vida maxima que o jogo da as explosoes em criatura
        /// (ExplosionManager.GetDamageOnCreature): com ele, ~19 tiros matavam qualquer chefe com qualquer vida.
        /// A dinamite jogada na mao continua como no jogo.
        /// </summary>
        internal const float CannonBlastMul = 9f;
        private static readonly HashSet<Explosive> CannonBlasts = new HashSet<Explosive>();
        [ThreadStatic] private static bool _cannonExploding;

        [HarmonyPatch(typeof(ExplosionManager), nameof(ExplosionManager.ServerExplode))]
        private static class P_CannonExplosion
        {
            private static void Prefix(Item item) => _cannonExploding = item && item.Explosive && CannonBlasts.Contains(item.Explosive);

            private static void Finalizer(Item item)
            {
                if (_cannonExploding && item && item.Explosive) CannonBlasts.Remove(item.Explosive);
                _cannonExploding = false;
            }
        }

        [HarmonyPatch(typeof(ExplosionManager), "GetDamageOnCreature")]
        private static class P_CannonNoPercent
        {
            private static bool Prefix(int baseDamage, ref int __result)
            {
                if (!_cannonExploding) return true;
                __result = baseDamage;
                return false;
            }
        }

        /// <summary>Ancora da corda (so o tiro local): chao/pedra/barco/chefe puxam o jogador; criatura comum, nao.</summary>
        private static void AnchorHarpoon(RaycastHit hit)
        {
            if (!hit.collider) return;
            // 1.2.4: tiro de perto (ate 3 m) num no de tempero (coral, monte) conta como golpe e nao prende a corda
            if (SpiceNode.HarpoonStrike(hit)) return;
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
                CannonImpact(pm, pr, pos, true);
                return;
            }
            if (id != Arpao) return;
            if (IsGatling(pr)) return; // arpaozinho da gatling: sem corda e sem pesca (8 tiros/s virariam fazenda de peixe)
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
                bool gatling = IsGatling(pr);
                Vector3 end = pr.Position + dir * 80f;
                if (Physics.SphereCast(pr.Position, type.WidthRadius, dir, out var h, 80f, GameInfo.ProjectileHitLayer))
                {
                    end = h.point;
                    if (pr.IsLocal && !gatling) AnchorHarpoon(h);
                }
                if (dir.y < -1e-3f)
                {
                    float kw = (WaterManager.WaterHeight - pr.Position.y) / dir.y;
                    if (kw > 0f && kw < (end - pr.Position).magnitude) end = pr.Position + dir * kw;
                }
                ProjectileVisuals.Harpoon(pr.Position, end, gatling ? 0.55f : 1f);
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
        internal static void Blast(Vector3 pos, Player owner, float scale = 1f, int damage = -1)
        {
            var prefab = Dynamite;
            var em = ExplosionManager.Instance;
            if (!prefab || !em) return;
            var it = Object.Instantiate(prefab, pos, Quaternion.identity);
            em.Spawn(it.gameObject);
            if (!it.Explosive) return;
            if (damage >= 0)
            {
                // canhao: dano proprio, sem os 5% e sem os 5 peixes mortos que a dinamite na agua cria (nunca sumiam)
                var baseInfo = R.Get<ExplosionInfo>(typeof(Explosive), it.Explosive, "_explosionInfo");
                var own = CopyInfo(baseInfo);
                if (own != null)
                {
                    AccessTools.Field(typeof(ExplosionInfo), "_damage")?.SetValue(own, damage);
                    AccessTools.Field(typeof(ExplosionInfo), "_underwaterFishMinMax")?.SetValue(own, Vector2Int.zero);
                    R.Set(typeof(Explosive), it.Explosive, "_explosionInfo", own);
                }
                CannonBlasts.Add(it.Explosive);
            }
            else if (Math.Abs(scale - 1f) > 0.01f)
            {
                // copia propria: o ExplosionInfo e um objeto compartilhado com o prefab, e mexer nele estragaria
                // todas as dinamites seguintes
                var baseInfo = R.Get<ExplosionInfo>(typeof(Explosive), it.Explosive, "_explosionInfo");
                var scaled = ScaleExplosion(baseInfo, scale);
                if (scaled != null) R.Set(typeof(Explosive), it.Explosive, "_explosionInfo", scaled);
            }
            uint tick = InstanceFinder.TimeManager.Tick;
            it.Explosive.ObserverActivate(tick, forced: true, instant: true, playerWhoForced: owner);
            // O servidor so detona quando a propria RPC ObserverActivate volta para ele (_isActivated). Sozinho volta na
            // hora; online (Steam), com outro jogador, a RPC de um objeto recem-criado pode nao chegar e a dinamite nao
            // explodia. Aplica a ativacao direto no servidor (a RPC que chegar depois nao muda nada).
            try
            {
                ActivateLogic?.Invoke(it.Explosive, new object[] { tick, true, true, owner });
            }
            catch (Exception e) { Plugin.L.LogWarning("[poderes] ativacao da dinamite: " + e.Message); }
            Pending.Add(it.Explosive);
        }

        /// <summary>Copia de um ExplosionInfo com raio, forca e dano multiplicados.</summary>
        internal static ExplosionInfo ScaleExplosion(ExplosionInfo src, float scale)
        {
            var copy = CopyInfo(src);
            if (copy == null) return null;
            try
            {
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

        /// <summary>Copia rasa de um ExplosionInfo (para mexer sem afetar as outras dinamites).</summary>
        private static ExplosionInfo CopyInfo(ExplosionInfo src)
        {
            if (src == null) return null;
            try
            {
                var copy = new ExplosionInfo();
                foreach (var f in AccessTools.GetDeclaredFields(typeof(ExplosionInfo)))
                    if (!f.IsStatic) f.SetValue(copy, f.GetValue(src));
                return copy;
            }
            catch (Exception e) { Plugin.L.LogWarning("[poderes] copia da explosao: " + e.Message); return null; }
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

        /// <summary>Pedaco de corda (caixa fina com a cor da corda), para quem precisa redesenhar todo quadro.</summary>
        internal static GameObject RopeBox() => MakeBox("ArqCorda", UvRope, false);

        // ------------------------------------------------------------------ raio do tridente

        /// <summary>Quanto o raio fica na tela: acompanha a crepitacao de tridente_raio em vez de sumir em 0,25 s.</summary>
        public const float BoltLife = 0.75f;

        /// <summary>
        /// Raio do tridente: um objeto vivo que se contorce. O caminho e sorteado de novo varias vezes por segundo,
        /// com um nucleo branco estourado (pega o bloom do jogo), um halo colorido mais largo atras e ramificacoes
        /// proprias. Antes era um risco parado de caixas, que de perto virava cano entortado.
        /// </summary>
        public static void Bolt(Vector3 a, Vector3 b, float life = BoltLife)
        {
            try
            {
                var go = new GameObject("ArqRaio");
                go.AddComponent<RaioFx>().Setup(a, b, life);
            }
            catch (Exception e) { Plugin.L.LogWarning("[poderes] raio: " + e.Message); }
        }

        // ------------------------------------------------------------------ impacto do tridente

        private static float _stopAte;

        /// <summary>
        /// O "peso" do acerto, em quatro camadas: tremor de tela (pelo sistema do jogo, que ja cai com a distancia),
        /// faiscas curtas saindo do ponto, um anel de choque abrindo, e um congelamento de 50 ms so em quem bateu.
        /// Tudo local e visual: nao mexe em dano nem em rede.
        /// </summary>
        public static void Impact(Vector3 pos, Player who, Vector3 dir, float forca = 1f, bool anel = true)
        {
            try
            {
                // eixo do golpe: o anel abre no plano que a estocada atravessa, e as faiscas espirram para tras dela.
                // Sem direcao util (acerto sem vetor), cai para o eixo da camera de quem ve.
                var eixo = dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector3.up;
                if (dir.sqrMagnitude <= 1e-4f && Player.LocalPlayer && Player.LocalPlayer.CamObject)
                    eixo = Player.LocalPlayer.CamObject.forward;

                var lp = Player.LocalPlayer;
                if (lp && lp.ScreenShake) lp.ScreenShake.ShakeAt(pos, 1, 900f * forca, 3f, 28f);

                int faiscas = Mathf.Max(3, Mathf.RoundToInt(6 * forca));
                for (int i = 0; i < faiscas; i++)
                {
                    // espirra no cone para tras do golpe (como respingo), nao em qualquer direcao
                    var d = (-eixo + UnityEngine.Random.onUnitSphere * 1.1f).normalized;
                    Bolt(pos, pos + d * UnityEngine.Random.Range(0.7f, 1.9f) * forca, 0.16f);
                }

                if (anel)
                {
                    var go = new GameObject("ArqAnel");
                    go.AddComponent<AnelFx>().Setup(pos, eixo, 2.4f * forca, 0.3f);
                }

                if (who && who.Owner != null && who.Owner.IsLocalClient) HitStop();
            }
            catch (Exception e) { Plugin.L.LogWarning("[poderes] impacto: " + e.Message); }
        }

        /// <summary>Congelamento curtissimo no acerto: o truque mais barato para o golpe "pesar" na mao.</summary>
        private static void HitStop()
        {
            if (Time.unscaledTime < _stopAte || !Runner.Instance) return;
            _stopAte = Time.unscaledTime + 0.25f; // nao empilha em golpes seguidos
            Runner.Instance.StartCoroutine(HitStopRoutine());
        }

        private static IEnumerator HitStopRoutine()
        {
            float antes = Time.timeScale;
            if (antes <= 0.2f) yield break; // ja em camera lenta (tecla T do dev): nao mexe
            Time.timeScale = 0.12f;
            yield return new WaitForSecondsRealtime(0.05f);
            if (Mathf.Approximately(Time.timeScale, 0.12f)) Time.timeScale = antes;
        }

        /// <summary>
        /// Eletricidade enrolada NO BICHO: aneis em volta do corpo, no eixo longo dele, com o raio seguindo a silhueta
        /// (fino no focinho e na cauda, cheio no meio). Fica preso na criatura, entao acompanha ela enquanto se debate,
        /// e se contorce igual ao raio. Um anel solto no espaco nunca ia "vestir" o alvo.
        /// </summary>
        public static void Envolve(Creature c, float life, float forca = 1f)
        {
            try
            {
                if (!c) return;
                var go = new GameObject("ArqEnvolve");
                go.transform.SetParent(c.transform, false);
                go.AddComponent<EnvolveFx>().Setup(c, life, forca);
            }
            catch (Exception e) { Plugin.L.LogWarning("[poderes] envolver: " + e.Message); }
        }

        internal sealed class EnvolveFx : MonoBehaviour
        {
            private const int Pontos = 18;
            private const float Passo = 0.045f;
            private LineRenderer[] _aneis;
            private Transform _alvo;
            private Vector3 _centro, _eixo, _u, _v;   // tudo em espaco local do bicho
            private float _meio, _raio, _life, _born, _next;

            public void Setup(Creature c, float life, float forca)
            {
                _alvo = c.transform;
                _life = life;
                _born = Time.time;

                // caixa do bicho, medida no espaco local dele
                var rs = c.GetComponentsInChildren<Renderer>()
                    .Where(r => r && r.enabled && !(r is ParticleSystemRenderer) && !(r is LineRenderer)).ToArray();
                if (rs.Length == 0) { Destroy(gameObject); return; }
                var w = rs[0].bounds;
                foreach (var r in rs) w.Encapsulate(r.bounds);
                var min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
                var max = -min;
                for (int i = 0; i < 8; i++)
                {
                    var corner = w.center + Vector3.Scale(w.extents,
                        new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var l = _alvo.InverseTransformPoint(corner);
                    min = Vector3.Min(min, l);
                    max = Vector3.Max(max, l);
                }
                _centro = (min + max) * 0.5f;
                var ext = (max - min) * 0.5f;

                // eixo longo = maior extensao; os outros dois formam o plano dos aneis
                int eixo = ext.x >= ext.y && ext.x >= ext.z ? 0 : (ext.y >= ext.z ? 1 : 2);
                _eixo = eixo == 0 ? Vector3.right : eixo == 1 ? Vector3.up : Vector3.forward;
                _u = eixo == 0 ? Vector3.up : Vector3.right;
                _v = Vector3.Cross(_eixo, _u);
                _meio = ext[eixo];
                _raio = (ext[(eixo + 1) % 3] + ext[(eixo + 2) % 3]) * 0.5f;
                if (_meio < 0.02f || _raio < 0.01f) { Destroy(gameObject); return; }

                int n = Mathf.Clamp(Mathf.RoundToInt(3 * forca), 3, 5);
                _aneis = new LineRenderer[n];
                for (int i = 0; i < n; i++)
                {
                    _aneis[i] = NewLine(transform, i == 0 ? 6f : 3f, Pontos + 1);
                    if (_aneis[i]) _aneis[i].widthCurve = AnimationCurve.Constant(0f, 1f, 1f);
                }
                Shape(0f);
            }

            private void Update()
            {
                float t = (Time.time - _born) / _life;
                if (t >= 1f || !_alvo) { Destroy(gameObject); return; }
                if (Time.time < _next) return;
                _next = Time.time + Passo;
                Shape(t);
            }

            private void Shape(float t)
            {
                float fade = 1f - t;
                for (int k = 0; k < _aneis.Length; k++)
                {
                    var lr = _aneis[k];
                    if (!lr) continue;
                    // os aneis escorregam do focinho para a cauda enquanto a descarga dura
                    float along = Mathf.Repeat((k + 0.5f) / _aneis.Length + t * 0.6f, 1f);
                    float silhueta = Mathf.Sqrt(Mathf.Sin(along * Mathf.PI)); // fino nas pontas, cheio no meio
                    float r = _raio * (0.85f + silhueta * 0.5f);
                    var centro = _centro + _eixo * Mathf.Lerp(-_meio, _meio, along);
                    for (int i = 0; i <= Pontos; i++)
                    {
                        float a = i / (float)Pontos * Mathf.PI * 2f;
                        float ruido = 1f + UnityEngine.Random.Range(-0.18f, 0.18f);
                        var p = centro + (_u * Mathf.Cos(a) + _v * Mathf.Sin(a)) * r * ruido;
                        lr.SetPosition(i, _alvo.TransformPoint(p));
                    }
                    lr.widthMultiplier = (k == 0 ? 0.055f : 0.035f) * fade;
                }
            }
        }

        /// <summary>
        /// Anel de choque no plano perpendicular ao golpe. Usado onde nao ha bicho para vestir (descarga do tridente
        /// arremessado, que sobe do chao).
        /// </summary>
        internal sealed class AnelFx : MonoBehaviour
        {
            private const int Pontos = 28;
            private LineRenderer _lr;
            private Vector3 _at, _u, _v;
            private float _raio, _life, _born, _semente;

            public void Setup(Vector3 at, Vector3 eixo, float raio, float life)
            {
                _at = at; _raio = raio; _life = life; _born = Time.time;
                _semente = UnityEngine.Random.value * 10f;
                if (eixo.sqrMagnitude < 1e-4f) eixo = Vector3.up;
                eixo.Normalize();
                _u = Vector3.Cross(eixo, Vector3.up);
                if (_u.sqrMagnitude < 1e-4f) _u = Vector3.Cross(eixo, Vector3.forward);
                _u.Normalize();
                _v = Vector3.Cross(eixo, _u);
                _at -= eixo * 0.05f; // um dedo para tras do ponto, para nao brigar com a malha do bicho
                _lr = NewLine(transform, 3.5f, Pontos + 1);
                if (!_lr) { Destroy(gameObject); return; }
                _lr.widthCurve = AnimationCurve.Constant(0f, 1f, 1f);
                Draw(0f);
            }

            private void Update()
            {
                float t = (Time.time - _born) / _life;
                if (t >= 1f) { Destroy(gameObject); return; }
                Draw(t);
            }

            private void Draw(float t)
            {
                float r = Mathf.Lerp(0.2f, _raio, 1f - (1f - t) * (1f - t)); // abre rapido e desacelera
                for (int i = 0; i <= Pontos; i++)
                {
                    float a = i / (float)Pontos * Mathf.PI * 2f;
                    float ondula = 1f + Mathf.Sin(a * 5f + _semente) * 0.12f * (1f - t);
                    _lr.SetPosition(i, _at + (_u * Mathf.Cos(a) + _v * Mathf.Sin(a)) * r * ondula);
                }
                _lr.widthMultiplier = 0.16f * (1f - t);
            }
        }

        private static readonly Dictionary<int, Material> BoltMats = new Dictionary<int, Material>();

        /// <summary>
        /// Material do raio: Unlit com a paleta do jogo e escala de textura ZERO, para a linha inteira ler um unico
        /// pixel (a LineRenderer gera UV de 0 a 1 ao longo dela e varreria a paleta toda). A cor base multiplicada
        /// acima de 1 estoura no bloom do jogo: e o que da o brilho.
        /// </summary>
        private static Material BoltMat(float brilho)
        {
            int key = Mathf.RoundToInt(brilho * 10f);
            if (BoltMats.TryGetValue(key, out var m) && m) return m;
            var src = ModMaterials.Glow ?? ModMaterials.Default;
            if (!src) return null;
            m = new Material(src) { name = "ArqRaioMat" + key };
            m.mainTextureScale = Vector2.zero;
            m.mainTextureOffset = UvBolt;
            if (m.HasProperty("_BaseMap"))
            {
                m.SetTextureScale("_BaseMap", Vector2.zero);
                m.SetTextureOffset("_BaseMap", UvBolt);
            }
            var c = new Color(brilho, brilho, brilho, 1f);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            BoltMats[key] = m;
            return m;
        }

        /// <summary>Uma fita de raio pronta (LineRenderer): grossa no meio, quase zero nas pontas.</summary>
        private static LineRenderer NewLine(Transform parent, float brilho, int pontos)
        {
            var mat = BoltMat(brilho);
            if (!mat) return null;
            var go = new GameObject("linha");
            go.transform.SetParent(parent, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.sharedMaterial = mat;
            lr.useWorldSpace = true;
            lr.alignment = LineAlignment.View;        // sempre de frente para a camera
            lr.textureMode = LineTextureMode.Stretch;
            lr.numCapVertices = 0;
            lr.numCornerVertices = 0;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            lr.positionCount = pontos;
            lr.widthCurve = new AnimationCurve(
                new Keyframe(0f, 0.12f), new Keyframe(0.5f, 1f), new Keyframe(1f, 0.12f));
            return lr;
        }

        /// <summary>
        /// Raio vivo: sorteia o caminho de novo ~25 vezes por segundo, entao a descarga se contorce em vez de ficar
        /// parada. Nucleo branco estourado (brilho 6, pega o bloom), halo colorido mais largo atras, e ramificacoes
        /// que trocam de lugar a cada sorteio. Pisca de vez em quando, e vai sumindo ate o fim da vida.
        /// </summary>
        internal sealed class RaioFx : MonoBehaviour
        {
            private const float Passo = 0.04f;   // de quanto em quanto tempo o caminho muda
            private LineRenderer _core, _halo;
            private LineRenderer[] _forks;
            private Vector3 _a, _b, _dir, _side, _up;
            private float _spread, _life, _born, _next;
            private int _n;

            public void Setup(Vector3 a, Vector3 b, float life)
            {
                _a = a; _b = b; _life = life; _born = Time.time;
                var axis = b - a;
                float len = axis.magnitude;
                if (len < 0.01f) { Destroy(gameObject); return; }
                _dir = axis / len;
                _side = Vector3.Cross(_dir, Vector3.up);
                if (_side.sqrMagnitude < 1e-4f) _side = Vector3.Cross(_dir, Vector3.forward);
                _side.Normalize();
                _up = Vector3.Cross(_dir, _side);
                _n = Mathf.Clamp(Mathf.RoundToInt(len * 2.5f) + 4, 8, 20);
                _spread = Mathf.Min(0.7f, len * 0.1f);

                _halo = NewLine(transform, 1.6f, _n + 1);
                _core = NewLine(transform, 6f, _n + 1);
                if (!_core || !_halo) { Destroy(gameObject); return; }
                _forks = new LineRenderer[3];
                for (int i = 0; i < _forks.Length; i++) _forks[i] = NewLine(transform, 4f, 3);
                Shape(1f);
            }

            private void Update()
            {
                float t = (Time.time - _born) / _life;
                if (t >= 1f) { Destroy(gameObject); return; }
                if (Time.time < _next) return;
                _next = Time.time + Passo * UnityEngine.Random.Range(0.6f, 1.4f);
                // some por um quadro de vez em quando: o "pisca" do raio
                bool apagado = UnityEngine.Random.value < 0.12f;
                Shape(apagado ? 0f : 1f - t * 0.75f);
            }

            /// <summary>Sorteia o caminho inteiro de novo e aplica a espessura do momento.</summary>
            private void Shape(float forca)
            {
                var pts = new Vector3[_n + 1];
                pts[0] = _a;
                pts[_n] = _b;
                for (int i = 1; i < _n; i++)
                {
                    float k = i / (float)_n;
                    float barriga = Mathf.Sin(k * Mathf.PI); // pontas presas nos alvos
                    var jit = _side * UnityEngine.Random.Range(-1f, 1f) + _up * UnityEngine.Random.Range(-1f, 1f);
                    pts[i] = Vector3.Lerp(_a, _b, k) + jit * _spread * barriga;
                }
                _core.SetPositions(pts);
                _halo.SetPositions(pts);
                _core.widthMultiplier = 0.09f * forca;
                _halo.widthMultiplier = 0.26f * forca;

                for (int f = 0; f < _forks.Length; f++)
                {
                    var lr = _forks[f];
                    if (!lr) continue;
                    var from = pts[UnityEngine.Random.Range(1, _n)];
                    var off = _dir * UnityEngine.Random.Range(0.2f, 0.7f)
                              + _side * UnityEngine.Random.Range(-1f, 1f)
                              + _up * UnityEngine.Random.Range(-1f, 1f);
                    lr.SetPosition(0, from);
                    lr.SetPosition(1, from + off * _spread * 0.9f);
                    lr.SetPosition(2, from + off * _spread * 1.8f);
                    lr.widthMultiplier = 0.05f * forca * UnityEngine.Random.Range(0.5f, 1.3f);
                }
            }
        }

        /// <summary>Feixe reto ou em zigue-zague de a ate b que some sozinho (corda do arpao e afins).</summary>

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

    [HarmonyPatch]
    internal static class P_ProjectileSource
    {
        static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(ProjectileManager), nameof(ProjectileManager.AddProjectile));
            yield return AccessTools.Method(typeof(ProjectileManager), nameof(ProjectileManager.AddProjectiles));
        }

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var projectileCtor = AccessTools.Constructor(typeof(Projectile), Type.EmptyTypes);
            var trackSource = AccessTools.Method(typeof(WeaponPowers), nameof(WeaponPowers.TrackSource));
            foreach (var instruction in instructions)
            {
                yield return instruction;
                if (instruction.opcode != OpCodes.Newobj || !Equals(instruction.operand, projectileCtor)) continue;
                // WeaponInfo is argument 2 on both instance methods.
                yield return new CodeInstruction(OpCodes.Dup);
                yield return new CodeInstruction(OpCodes.Ldarg_2);
                yield return new CodeInstruction(OpCodes.Call, trackSource);
            }
        }
    }

    [HarmonyPatch(typeof(ProjectileManager), nameof(ProjectileManager.RpcLogic___ObserverProjectileHitDynamic___353006558))]
    internal static class P_CannonKeepServerProjectile
    {
        static bool Prefix(ProjectileManager __instance, NetworkConnection __0, uint __1,
            Dictionary<NetworkConnection, Dictionary<uint, Projectile>> ____playerProjectiles)
        {
            // The firing client's hit message must not remove the server's shell before its impact.
            return !__instance.IsServerInitialized ||
                   !____playerProjectiles.TryGetValue(__0, out var projectiles) ||
                   !projectiles.TryGetValue(__1, out var projectile) ||
                   WeaponPowers.ShotId(projectile) != WeaponPowers.Canhao;
        }
    }

    [HarmonyPatch(typeof(Weapon), "GunClippingRay")]
    internal static class P_CannonClippedMuzzle
    {
        static void Postfix(Weapon __instance, RaycastHit __result)
        {
            // The base game handles point-blank damage and skips the traveling projectile.
            if (__instance.ID == WeaponPowers.Canhao && __result.collider)
                ProjectileVisuals.Smoke(__result.point, __result.normal, 0.65f);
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
        static void Prefix(Projectile projectile, out Projectile __state)
        {
            __state = WeaponPowers.Current;
            WeaponPowers.Current = projectile;
        }

        static void Finalizer(Projectile __state) => WeaponPowers.Current = __state;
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

    /// <summary>
    /// Peso do golpe fora de criatura. Todo o retorno do tridente vinha de Creature.ObserverHit, entao acertar NPC,
    /// parede, barco ou chao nao dava nada e parecia que a arma passava sem hitbox. Aqui o impacto sai em qualquer
    /// alvo solido; a corrente de raio continua so em criatura, que e onde ela faz sentido.
    /// </summary>
    [HarmonyPatch(typeof(Melee), "HitTarget")]
    internal static class P_MeleeHitAnything
    {
        static void Postfix(Melee __instance, int side)
        {
            try
            {
                if (!__instance || __instance.ID != WeaponPowers.Tridente) return;
                var holder = __instance.Holder;
                if (!holder || holder.Owner == null || !holder.Owner.IsLocalClient || !holder.CamObject) return;

                var alvos = R.Get<Transform[]>(typeof(Melee), __instance, "_curTarget");
                if (alvos == null || side >= alvos.Length) return;
                var alvo = alvos[side];
                if (!alvo) return;                 // golpe no vazio: nada mesmo
                if (ItemManager.Get(alvo)) return; // item ou criatura: ja recebe o efeito completo

                var pontos = R.Get<Vector3[]>(typeof(Melee), __instance, "_targetHitPoint");
                var at = pontos != null && side < pontos.Length ? alvo.TransformPoint(pontos[side]) : alvo.position;
                ModSounds.PlayAt("tridente_hit", at, 0.7f);
                WeaponPowers.Impact(at, holder, holder.CamObject.forward, 0.7f);
                Plugin.L.LogInfo($"[poderes] tridente acertou '{alvo.name}' (tag {alvo.tag}) em {at}");
            }
            catch (Exception e) { Plugin.L.LogWarning("[poderes] acerto solido: " + e.Message); }
        }
    }

    /// <summary>
    /// Guarda o momento do disparo para os efeitos de acerto do arpão.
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
                CorujaPose.Attach(creature); // pose procedural da coruja (1.1.5): em todo cliente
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
