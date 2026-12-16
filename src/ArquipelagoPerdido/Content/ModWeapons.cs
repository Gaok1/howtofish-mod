using System;
using System.Collections.Generic;
using System.Linq;
using ArquipelagoPerdido.Assets;
using ArquipelagoPerdido.Util;
using FishNet.Object;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    internal sealed class WeaponDef
    {
        public string Key, BaseName, Pt, En;
        public byte Id;
        public int Cost;
        public float DmgMul = 1f;
        /// <summary>1.2.3: escala da tabela propria de custos de upgrade (Upgrades.ModCosts): peixe medio da ilha / peixe medio
        /// do Vulcao (~1,3 Recife, ~2,25 Geleira, ~3,5 Cemiterio). Antes a arma herdava a tabela da arma base (faca, pistola):
        /// levar a Garrucha de 0 a 12 custava ~5 peixes do Cemiterio.</summary>
        public float CostScale = 1f;
        public float ReloadScale = 1f; // tempos dos clipes Reload/ReloadLast e dos sons deles (WeaponAnims)
        /// <summary>Tamanho do modelo novo em relacao a arma base (comprimento).</summary>
        public float SizeMul = 1f;
        public Item Prefab;
        /// <summary>Ajustes finos de orientacao do modelo (conferidos em foto in-game).</summary>
        public bool FlipUp, FlipFwd;
        public Vector3 Offset;
        /// <summary>Atributos proprios (alcance, coice...) aplicados no clone.</summary>
        public Action<Item> Tweak;
        /// <summary>Sons proprios (nomes em assets/sounds, sem extensao).</summary>
        public string Fire, Swing, Equip;
        public string[] Reload;
        /// <summary>1.2.4: registrada depois dos peixes Late (a ordem de rede do que ja existia nao muda).</summary>
        public bool Late;
    }

    /// <summary>
    /// Armas novas: clones das armas do jogo (mesma animacao, tiro, rede e upgrades) com o visual trocado.
    /// O modelo novo e "assado" no espaco da malha original e preso inteiro no osso principal da arma.
    /// </summary>
    /// <summary>Esconde (todo quadro) os renderers da arma base que nao sao o modelo novo nem as maos.</summary>
    internal sealed class HideBaseParts : MonoBehaviour
    {
        public Renderer Keep;
        /// <summary>Renderers extras do modelo novo (pecas que aparecem e somem, ex.: carregador do arpao).</summary>
        public const string PartPrefix = "ArqPart_";
        /// <summary>1.2.0 (arpao): miras e laser da arma base ficam visiveis. O jogo nao tem reticula na tela, entao sem
        /// a alca de mira nao da pra saber pra onde o tiro vai. A mira de ferro da sniper continua escondida: o arpao tem
        /// a alca propria (HarpoonSight); red dot, luneta e laser comprados sao os do jogo.</summary>
        public bool KeepSights;
        [SerializeField] private List<Renderer> _parts = new List<Renderer>();

        private static bool IsSight(Transform t)
        {
            for (; t; t = t.parent)
            {
                if (t.name == "DefaultSight") return false;
                if (t.name == "Sights" || t.name == "LaserSight") return true;
            }
            return false;
        }

        public int Collect(Item it)
        {
            _parts.Clear();
            foreach (var r in it.GetComponentsInChildren<Renderer>(true))
            {
                if (r == Keep || r is ParticleSystemRenderer || r is LineRenderer) continue;
                if (r.name.StartsWith(PartPrefix, StringComparison.Ordinal)) continue;
                if (KeepSights && IsSight(r.transform)) continue;
                if (r.name.IndexOf("Hand", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (r is SkinnedMeshRenderer sk && sk.sharedMesh && sk.sharedMesh.name.IndexOf("Hand", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                r.forceRenderingOff = true;
                _parts.Add(r);
            }
            return _parts.Count;
        }

        private void LateUpdate()
        {
            for (int i = 0; i < _parts.Count; i++)
                if (_parts[i] && !_parts[i].forceRenderingOff) _parts[i].forceRenderingOff = true;
        }
    }

    internal static class ModWeapons
    {
        public static readonly List<WeaponDef> All = new List<WeaponDef>
        {
            new WeaponDef { Key = "tridente", BaseName = "Knife", Id = 230, Pt = "Tridente de Coral", En = "Coral Trident", Cost = 22000, DmgMul = 1.7f, CostScale = 1.2f, SizeMul = 2.6f, Swing = "tridente_swing", // sem som de equipar: o jogo nao tem um (1.1.7)
                Tweak = it => MulMelee(it, "_range", 1.8f) },
            new WeaponDef { Key = "arpao", BaseName = "Sniperrifle", Id = 231, Pt = "Arpão", En = "Harpoon Gun", Cost = 25000, DmgMul = 1.8f, CostScale = 1.3f, ReloadScale = 0.65f, SizeMul = 1.0f, Fire = "arpao_tiro2", Reload = new[] { "arpao_recarga_a", "arpao_recarga_b" },
                Tweak = it => Mag(it, 1, 2) },
            new WeaponDef { Key = "garrucha", BaseName = "Pistol", Id = 234, Pt = "Garrucha Pirata", En = "Pirate Flintlock", Cost = 50000, DmgMul = 11f, CostScale = 3.5f, SizeMul = 1.15f, Fire = "garrucha_tiro2", Reload = new[] { "garrucha_vareta", "garrucha_cao" },
                Tweak = it => { SetGun(it, "_recoilKnockback", 9); MulInfo(it, 5f); Mag(it, 2, 2); } }, // 1.2.3: garrucha de dois canos (herdava o pente 10/17 da pistola: ~2.800 de DPS, o dobro do Fuzil)
            new WeaponDef { Key = "canhao_mao", BaseName = "Shotgun", Id = 235, Pt = "Canhão de Mão", En = "Hand Cannon", Cost = 70000, DmgMul = 2.8f, CostScale = 3.5f, SizeMul = 1.15f, Fire = "canhao_tiro2", Reload = new[] { "canhao_recarga", "escopeta_fecha" },
                Tweak = it => { SetGun(it, "_recoilKnockback", 12); SetGun(it, "_projectileCountPerShot", 1); Mag(it, 1, 2); MulGun(it, "_spread", 0.2f); MulGun(it, "_timeBetweenShots", 1.6f); } },
            // 1.2.80: no lugar da Besta Baleeira, com o mesmo ID (a besta comprada vira esta). Sniper do jogo com pente de 5,
            // luneta de fabrica e lentidao no acerto (Kar98.cs). Dano: 1.300 onde o Arpao (x1,8) da 1.150.
            new WeaponDef { Key = "kar98", BaseName = "Sniperrifle", Id = 236, Pt = "Kar 98 da Coruja", En = "Owl Kar 98", Cost = 38000, DmgMul = 2.03f, CostScale = 2.25f, SizeMul = 1.0f,
                Tweak = it => { Mag(it, 5, 5); Kar98.BuiltInScope(it); } },
            // 1.2.4: ferramenta da coleta do Cristal Glacial (monte de neve), nao arma: dano minimo em criatura e sem
            // afiacao. So na loja da Geleira.
            new WeaponDef { Key = "picareta", BaseName = "Knife", Id = 245, Pt = "Picareta de Gelo", En = "Ice Pick", Cost = 2000, DmgMul = 0.1f, Late = true,
                Tweak = NoSharpening },
        };

        public static Item Get(string key) => All.FirstOrDefault(w => w.Key == key)?.Prefab;

        /// <summary>O item e a Picareta de Gelo (so ela cava o monte de neve).</summary>
        public static bool IsPickaxe(Item it) => it && ById(it.ID)?.Key == "picareta";

        /// <summary>Registra as armas de uma leva: late = false no lugar de sempre, true depois dos peixes Late.</summary>
        public static int Register(Dictionary<byte, Item> allItems, Dictionary<byte, Item> idTo, Dictionary<string, Item> nameTo, Action<NetworkObject> addNet, bool late)
        {
            int ok = 0;
            foreach (var d in All)
            {
                if (d.Late != late) continue;
                try
                {
                    if (!nameTo.TryGetValue(d.BaseName.Replace(" ", "").ToLower(), out var baseItem) || !baseItem)
                    {
                        Plugin.L.LogWarning($"[armas] base '{d.BaseName}' nao achada para {d.Key}");
                        continue;
                    }
                    var it = Holder.Clone(baseItem, "Arq" + d.Key.Replace("_", ""));
                    R.Set(typeof(Item), it, "_id", d.Id);
                    R.Set(typeof(Item), it, "_cost", d.Cost);
                    R.Set(typeof(Item), it, "_worth", d.Cost / 4);
                    R.Set(typeof(Item), it, "_currency", Currency.Dollar);
                    R.Set(typeof(Item), it, "_nameLocalized", ModText.Make(d.Pt, d.En));
                    ModText.ItemNames[d.Id] = (d.Pt, d.En);
                    Buff(it, d.DmgMul);
                    Upgrades.ModCosts(it, d.CostScale);
                    d.Tweak?.Invoke(it);
                    try { ApplySounds(it, d); } catch (Exception e) { Plugin.L.LogWarning($"[armas] sons {d.Key}: {e.Message}"); }
                    if (it.GetComponentInChildren<Melee>(true)) Plugin.L.LogInfo($"[anim] {d.Key} golpe atual: {WeaponAnims.DumpMelee(it)}");
                    // osso novo do ferrolho (carregador do arpao): tem de existir antes dos clipes, que resolvem ossos por nome
                    if (d.Key == "arpao") { HarpoonMag.AddBone(it); HarpoonGatling.AddBones(it); HarpoonGatling.Setup(it); }
                    try { WeaponAnims.Apply(it, d); } catch (Exception e) { Plugin.L.LogWarning($"[anim] {d.Key}: {e}"); }
                    var file = "weapon_" + d.Key;
                    if (Htfm.Exists(file) && IsRigged(file)) ApplyRigged(it, d, Htfm.Load(file), file);
                    else if (Htfm.Exists(file)) ApplyModel(it, d, Htfm.Load(file));
                    else Plugin.L.LogWarning($"[armas] modelo {file} ausente: {d.Key} fica com a cara da {d.BaseName}");
                    if (it.GetComponent<Weapon>() && !it.GetComponent<AimConverge>()) it.gameObject.AddComponent<AimConverge>(); // cano segue a mira (pose nova do osso Gun)

                    d.Prefab = it;
                    ModContent.WarnIfTaken(allItems, d.Id, d.Key);
                    allItems[d.Id] = it;
                    idTo[d.Id] = it;
                    nameTo[it.name.ToLower()] = it;
                    var nob = it.GetComponent<NetworkObject>();
                    if (nob) addNet(nob);
                    ok++;
                }
                catch (Exception e) { Plugin.L.LogError($"[armas] {d.Key}: {e}"); }
            }
            return ok;
        }

        /// <summary>Troca os sons de tiro/recarga (sequencias do jogo, que tocam no ritmo da animacao) e o golpe.</summary>
        private static void ApplySounds(Item it, WeaponDef d)
        {
            var w = it.GetComponentInChildren<Weapon>(true);
            if (w && d.Fire != null)
            {
                var clip = ModSounds.Get(d.Fire);
                if (clip)
                    foreach (var f in new[] { "_fireAudioSeq", "_fireLastAudioSeq" })
                    {
                        var seq = R.Get<AudioSequence>(typeof(Weapon), w, f);
                        if (seq != null) seq.Steps = new[] { new AudioSequenceStep { Clips = new[] { clip }, Timer = 0f, Volume = 1f } };
                    }
            }
            if (w && d.Reload != null && d.Reload.Length > 0)
            {
                var clips = d.Reload.Select(ModSounds.Get).Where(c => c).ToArray();
                foreach (var f in new[] { "_reloadAudioSeq", "_reloadLastAudioSeq" })
                {
                    var seq = R.Get<AudioSequence>(typeof(Weapon), w, f);
                    if (seq == null || seq.Steps == null || clips.Length == 0) continue;
                    // mantem o tempo de cada passo (casado com a animacao) e troca o som:
                    // primeiro som no primeiro passo, ultimo no ultimo, o do meio no resto
                    int n = seq.Steps.Length;
                    for (int i = 0; i < n; i++)
                    {
                        int k = i == 0 ? 0 : (i == n - 1 ? clips.Length - 1 : Mathf.Min(clips.Length - 1, Mathf.Max(1, clips.Length / 2)));
                        seq.Steps[i].Clips = new[] { clips[k] };
                    }
                    Plugin.L.LogInfo($"[armas] {d.Key}: recarga {f} com {n} passos");
                }
            }
            var m = it.GetComponentInChildren<Melee>(true);
            if (m && d.Swing != null)
            {
                // com _swingSounds > 0 o jogo sorteia entre <nome>1 .. <nome>N a cada golpe (Melee.cs:336).
                // Conta quantas variacoes existem em assets/sounds, para o golpe nao repetir sempre o mesmo clipe.
                int n = 0;
                while (n < 9 && ModSounds.Get(d.Swing + (n + 1))) n++;
                R.Set(typeof(Melee), m, "_swingSound", "Arq_" + d.Swing);
                R.Set(typeof(Melee), m, "_swingSounds", n);
                Plugin.L.LogInfo($"[armas] {d.Key}: golpe com {(n > 0 ? n + " variacoes" : "um som so")}");
            }
        }

        /// <summary>Tamanho do pente (carregamento pela boca = 1 tiro; pente estendido = 2).</summary>
        private static void Mag(Item it, int normal, int extended)
        {
            var a = it.GetComponentInChildren<Attachments>(true);
            if (!a) return;
            R.Set(typeof(Attachments), a, "_defaultAmmoPerMag", normal);
            R.Set(typeof(Attachments), a, "_extendedAmmoPerMag", extended);
        }

        private static void MulMelee(Item it, string field, float mul)
        {
            var m = it.GetComponentInChildren<Melee>(true);
            if (m) R.Set(typeof(Melee), m, field, R.Get<float>(typeof(Melee), m, field) * mul);
        }

        /// <summary>
        /// Sem afiacao: so o primeiro nivel fica. A loja de afiacao nao tem o que vender (GetNextSharpnessUpgrade da null)
        /// e o Upgrades.Extend pula tabela de um nivel so.
        /// </summary>
        private static void NoSharpening(Item it)
        {
            var m = it.GetComponentInChildren<Melee>(true);
            var arr = m ? R.Get<SharpnessUpgrade[]>(typeof(Melee), m, "_sharpnessUpgrades") : null;
            if (arr != null && arr.Length > 1) R.Set(typeof(Melee), m, "_sharpnessUpgrades", new[] { arr[0] });
        }

        private static void SetGun(Item it, string field, int v)
        {
            var w = it.GetComponentInChildren<Weapon>(true);
            if (w) R.Set(typeof(Weapon), w, field, v);
        }

        private static void MulGun(Item it, string field, float mul)
        {
            var w = it.GetComponentInChildren<Weapon>(true);
            if (w) R.Set(typeof(Weapon), w, field, R.Get<float>(typeof(Weapon), w, field) * mul);
        }

        /// <summary>Empurrao do projetil nos itens/peixes atingidos.</summary>
        private static void MulInfo(Item it, float mul)
        {
            var w = it.GetComponentInChildren<Weapon>(true);
            var info = w ? R.Get<WeaponInfo>(typeof(Weapon), w, "_weaponInfo") : null;
            if (info != null) info.ProjectileForce *= mul;
        }

        public static WeaponDef ById(byte id) => All.FirstOrDefault(w => w.Id == id);

        private static void Buff(Item it, float mul)
        {
            var m = it.GetComponentInChildren<Melee>(true);
            if (m)
            {
                var arr = R.Get<SharpnessUpgrade[]>(typeof(Melee), m, "_sharpnessUpgrades");
                if (arr != null)
                    foreach (var u in arr) R.Set(u, "_damage", Mathf.RoundToInt(u.Damage * mul));
            }
            var a = it.GetComponentInChildren<Attachments>(true);
            if (a)
            {
                var arr = R.Get<BulletUpgrade[]>(typeof(Attachments), a, "_bulletUpgrades");
                if (arr != null)
                    foreach (var u in arr) R.Set(u, "_damage", Mathf.RoundToInt(u.Damage * mul));
            }
        }

        /// <summary>
        /// Acha a malha principal da arma (a do _mesh, skinada nos ossos da animacao), descobre o osso dominante e o
        /// eixo comprido dela, e troca por uma malha nova toda presa nesse osso, no mesmo espaco e no mesmo eixo.
        /// Modelo do mod: origem = punho, +Z = frente (cano/lamina), +Y = cima (export "world").
        /// </summary>
        private static void ApplyModel(Item it, WeaponDef d, HtfmModel model)
        {
            var baseMesh = R.Get<Mesh>(typeof(Item), it, "_mesh");
            var renderers = R.Get<List<Renderer>>(typeof(Item), it, "_renderers");
            var main = renderers.OfType<SkinnedMeshRenderer>().FirstOrDefault(s => s && s.sharedMesh == baseMesh)
                       ?? it.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(s => s.sharedMesh == baseMesh);
            if (!main || !baseMesh) { Plugin.L.LogWarning($"[armas] {d.Key}: malha principal nao achada"); return; }

            // osso principal (as malhas do jogo nao sao legiveis: nada de pesos/vertices, so bindposes e caixa)
            var bindposes = baseMesh.bindposes;
            var bones = main.bones;
            int dom = -1;
            for (int i = 0; i < bones.Length && dom < 0; i++) if (bones[i] && bones[i].name == "Gun") dom = i;
            for (int i = 0; i < bones.Length && dom < 0; i++) if (bones[i] && bones[i].name == baseMesh.name) dom = i;
            if (dom < 0 && main.rootBone) dom = Array.IndexOf(bones, main.rootBone);
            if (dom < 0) dom = 0;
            var bp = dom < bindposes.Length ? bindposes[dom] : Matrix4x4.identity;

            // caixa da malha original no espaco do osso
            var bb = baseMesh.bounds;
            Vector3 mn = Vector3.positiveInfinity, mx = Vector3.negativeInfinity;
            for (int c = 0; c < 8; c++)
            {
                var corner = bb.center + Vector3.Scale(bb.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1));
                var p = bp.MultiplyPoint3x4(corner);
                mn = Vector3.Min(mn, p); mx = Vector3.Max(mx, p);
            }
            var mean = (mn + mx) * 0.5f;
            var size = mx - mn;
            int fa = size.x >= size.y && size.x >= size.z ? 0 : (size.y >= size.z ? 1 : 2);
            int ua = -1;
            for (int i = 0; i < 3; i++) if (i != fa && (ua < 0 || size[i] > size[ua])) ua = i;
            var fwd = Axis(fa, mean[fa] >= 0 ? 1 : -1);
            var up = Axis(ua, mean[ua] >= 0 ? 1 : -1);
            string how = "caixa";

            // armas de fogo: a frente e a do FirePoint (de onde o jogo dispara), nao o eixo mais comprido
            var att = it.GetComponentInChildren<Attachments>(true);
            var fp = att ? att.FirePoint : null;
            if (fp && bones[dom])
            {
                fwd = Snap(bones[dom].InverseTransformDirection(fp.forward));
                up = Snap(bones[dom].InverseTransformDirection(fp.up));
                if (Mathf.Abs(Vector3.Dot(fwd, up)) > 0.5f) up = Vector3.Cross(fwd, Vector3.Cross(up, fwd)).normalized;
                how = "firepoint";
            }
            if (d.FlipUp) up = -up;
            if (d.FlipFwd) fwd = -fwd;
            float origLen = Mathf.Abs(Vector3.Dot(size, new Vector3(Mathf.Abs(fwd.x), Mathf.Abs(fwd.y), Mathf.Abs(fwd.z))));

            // modelo novo: mesh estatica por material
            var mesh = Build(model, out var mats);
            float ourLen = Mathf.Max(0.01f, mesh.bounds.size.z);
            float s = origLen / ourLen * d.SizeMul;
            var rot = Quaternion.LookRotation(fwd, up);
            // armas de fogo: centro do modelo novo no centro da arma original (as maos seguram a arma no lugar dela);
            // corpo-a-corpo: origem (punho) no osso, que e onde a mao fecha
            var t0 = fp ? mean - rot * (mesh.bounds.center * s) : Vector3.zero;
            t0 += rot * (d.Offset * s);
            var toBone = Matrix4x4.TRS(t0, rot, Vector3.one * s);
            var toMesh = bp.inverse * toBone;

            var nv = mesh.vertices;
            var nn = mesh.normals;
            var nt = mesh.tangents;
            for (int i = 0; i < nv.Length; i++)
            {
                nv[i] = toMesh.MultiplyPoint3x4(nv[i]);
                nn[i] = toMesh.MultiplyVector(nn[i]).normalized;
                if (i < nt.Length)
                {
                    var t3 = toMesh.MultiplyVector(new Vector3(nt[i].x, nt[i].y, nt[i].z)).normalized;
                    nt[i] = new Vector4(t3.x, t3.y, t3.z, nt[i].w);
                }
            }
            mesh.vertices = nv;
            mesh.normals = nn;
            if (nt.Length == nv.Length) mesh.tangents = nt;
            mesh.boneWeights = Enumerable.Repeat(new BoneWeight { boneIndex0 = dom, weight0 = 1f }, nv.Length).ToArray();
            mesh.bindposes = bindposes;
            mesh.RecalculateBounds();
            mesh.name = "Arq_" + d.Key;

            main.sharedMesh = mesh;
            main.sharedMaterials = mats.Select(ModMaterials.For).ToArray();
            main.localBounds = new Bounds(main.localBounds.center, main.localBounds.size * Mathf.Max(1.5f, d.SizeMul * 1.5f));
            R.Set(typeof(Item), it, "_mesh", mesh);
            // skins do jogo pintam a malha original: desligadas nas armas novas
            R.Set(typeof(Item), it, "_skinRenderers", new List<Renderer>());

            // colisores do item acompanham o tamanho novo (pegar do chao/boiar)
            if (d.SizeMul > 1.05f)
            {
                var pick = R.Get<Collider>(typeof(Item), it, "_pickUpCollider") as BoxCollider;
                if (pick) pick.size = Vector3.Scale(pick.size, new Vector3(1.3f, 1.3f, d.SizeMul));
            }
            Plugin.L.LogInfo($"[armas] {d.Key}: osso {bones[dom].name}, caixa {size}, {how} frente {fwd} cima {up}, escala {s:0.###}");
        }

        /// <summary>Modelo v2: feito no espaco da malha da arma base e pesado nos ossos dela (campo "skeleton").</summary>
        private static bool IsRigged(string file)
        {
            try
            {
                return System.IO.File.ReadAllText(System.IO.Path.Combine(Htfm.ModelsDir, file + ".htfm")).Contains("\"skeleton\"");
            }
            catch { return false; }
        }

        /// <summary>
        /// Arma v2: a malha nova entra no lugar da original com os MESMOS ossos e bindposes, cada peca no seu osso
        /// (canos, cao, ferrolho, cartuchos...), entao a animacao de tiro/recarga do jogo mexe as pecas do modelo.
        /// </summary>
        private static void ApplyRigged(Item it, WeaponDef d, HtfmModel model, string file)
        {
            var baseMesh = R.Get<Mesh>(typeof(Item), it, "_mesh");
            var renderers = R.Get<List<Renderer>>(typeof(Item), it, "_renderers");
            var main = renderers.OfType<SkinnedMeshRenderer>().FirstOrDefault(s => s && s.sharedMesh == baseMesh)
                       ?? it.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(s => s.sharedMesh == baseMesh);
            if (!main || !baseMesh) { Plugin.L.LogWarning($"[armas] {d.Key}: malha principal nao achada"); return; }
            var fileBones = NpcSkins.ReadBones(file);
            var boneList = main.bones.ToList();
            var bindList = baseMesh.bindposes.ToList();
            var map = new int[fileBones.Length];
            var faltam = new List<string>();
            int gun = boneList.FindIndex(b => b && (b.name == "Gun" || b.name == "Knife" || b.name == "Bow"));
            for (int i = 0; i < fileBones.Length; i++) map[i] = boneList.FindIndex(b => b && b.name == fileBones[i]);
            // ossos criados pelo mod como filhos de um osso da arma, com local identidade (ex.: Ferrolho sob Gun; os Gat*
            // da gatling, alguns filhos de outro osso novo): entram no fim da lista com a bindpose do pai, quantas
            // passadas forem precisas para o pai entrar antes do filho
            var mine = it.GetComponentsInChildren<Transform>(true);
            for (bool grew = true; grew;)
            {
                grew = false;
                for (int i = 0; i < fileBones.Length; i++)
                {
                    if (map[i] >= 0) continue;
                    var extra = mine.FirstOrDefault(t => t.name == fileBones[i] && t.parent && boneList.Contains(t.parent));
                    if (!extra) continue;
                    boneList.Add(extra);
                    bindList.Add(bindList[boneList.IndexOf(extra.parent)]);
                    map[i] = boneList.Count - 1;
                    grew = true;
                }
            }
            for (int i = 0; i < fileBones.Length; i++)
                if (map[i] < 0) { faltam.Add(fileBones[i]); map[i] = Mathf.Max(0, gun); }
            int gunFile = Array.IndexOf(fileBones, "Gun");
            if (gunFile < 0) gunFile = Array.IndexOf(fileBones, "Bow");
            var bindposes = bindList.ToArray();
            var allBones = boneList.ToArray();
            main.bones = allBones;

            // pecas opcionais (carregador do arpao) viram renderers proprios, ligados e desligados por instancia
            bool Optional(string name) => name == "weapon_kar98_scope" || d.Key == "arpao" && (name == "weapon_arpao_cano" || name.StartsWith("weapon_arpao_mag_", StringComparison.Ordinal)
                                                                || name.StartsWith("weapon_arpao_gat_", StringComparison.Ordinal));
            var extras = new List<SkinnedMeshRenderer>();
            foreach (var (p, _) in model.Parts.Where(x => Optional(x.part.name)))
            {
                var pm = SkinnedPart(new[] { p }, d, map, gunFile, bindposes, out _);
                var go = new GameObject(HideBaseParts.PartPrefix + p.name);
                go.layer = main.gameObject.layer;
                go.transform.SetParent(main.transform.parent, false);
                go.transform.localPosition = main.transform.localPosition;
                go.transform.localRotation = main.transform.localRotation;
                go.transform.localScale = main.transform.localScale;
                var smr = go.AddComponent<SkinnedMeshRenderer>();
                smr.sharedMesh = pm;
                smr.bones = allBones;
                smr.rootBone = main.rootBone;
                smr.sharedMaterials = new[] { ModMaterials.For("default") };
                smr.updateWhenOffscreen = true;
                smr.shadowCastingMode = main.shadowCastingMode;
                extras.Add(smr);
            }
            var mesh = SkinnedPart(model.Parts.Select(x => x.part).Where(p => !Optional(p.name)), d, map, gunFile, bindposes, out int nVerts);

            main.sharedMesh = mesh;
            main.sharedMaterials = new[] { ModMaterials.For("default") };
            main.updateWhenOffscreen = true;
            // icone do inventario e vitrine da loja: uma malha so, entao a da Kar 98 ja leva a luneta
            R.Set(typeof(Item), it, "_mesh", d.Key == "kar98" ? SkinnedPart(model.Parts.Select(x => x.part), d, map, gunFile, bindposes, out _) : mesh);
            R.Set(typeof(Item), it, "_skinRenderers", new List<Renderer>());
            if (extras.Count > 0)
            {
                var rs = R.Get<List<Renderer>>(typeof(Item), it, "_renderers");
                if (rs != null) rs.AddRange(extras);
            }

            // acessorios da arma base (cano/mira de fabrica, miras compradas) ficariam soltos no modelo novo: o jogo
            // religa esses objetos ao trocar acessorio, entao um componente os mantem escondidos o tempo todo
            var hide = it.gameObject.GetComponent<HideBaseParts>() ?? it.gameObject.AddComponent<HideBaseParts>();
            hide.Keep = main;
            hide.KeepSights = d.Key == "arpao";
            int hidden = hide.Collect(it);
            if (d.Key == "arpao")
            {
                try { HarpoonSight.Setup(it, main, mesh); }
                catch (Exception e) { Plugin.L.LogWarning("[mira] arpao: " + e); }
                HarpoonMag.Setup(it, extras);
                try { HarpoonGatling.SetupVisual(it, main, model, extras); }
                catch (Exception e) { Plugin.L.LogWarning("[gatling] visual: " + e); }
            }
            if (d.SizeMul > 1.05f)
            {
                var pick = R.Get<Collider>(typeof(Item), it, "_pickUpCollider") as BoxCollider;
                if (pick) pick.size = Vector3.Scale(pick.size, new Vector3(1.3f, 1.3f, d.SizeMul));
            }
            if (d.Key == "kar98") KarScope.Attach(it, extras.FirstOrDefault());
            if (d.Key == "canhao_mao") FuseFx.Attach(it, main, baseMesh, model);
            Plugin.L.LogInfo($"[armas] {d.Key}: modelo v2 com ossos [{string.Join(",", fileBones)}] -> renderer; {nVerts} vert, {mesh.triangles.Length / 3} tri, {extras.Count} pecas opcionais, {hidden} renderers extras escondidos{(faltam.Count > 0 ? ", ossos faltando: " + string.Join(",", faltam) : "")}");
        }

        /// <summary>Malha skinada das partes dadas, com os pesos do arquivo remapeados para os ossos do renderer.</summary>
        private static Mesh SkinnedPart(IEnumerable<HtfmPart> parts, WeaponDef d, int[] map, int gunFile, Matrix4x4[] bindposes, out int nVerts)
        {
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var bws = new List<BoneWeight>();
            var tris = new List<int>();
            var glow = new List<bool>();
            foreach (var p in parts)
            {
                bool forceGun = false; // v2 animado: o arpao e o osso Bolt e some/volta pelos clipes proprios
                int b0 = verts.Count;
                int n = p.v.Length / 3;
                for (int i = 0; i < n; i++)
                {
                    verts.Add(new Vector3(p.v[3 * i], p.v[3 * i + 1], p.v[3 * i + 2]));
                    norms.Add(p.n != null ? new Vector3(p.n[3 * i], p.n[3 * i + 1], p.n[3 * i + 2]) : Vector3.up);
                    uvs.Add(p.uv != null ? new Vector2(p.uv[2 * i], p.uv[2 * i + 1]) : Vector2.zero);
                    var w = p.bw != null ? HtfmModel.Bw(p.bw, i) : new BoneWeight { boneIndex0 = gunFile >= 0 ? gunFile : 0, weight0 = 1f };
                    if (forceGun) w = new BoneWeight { boneIndex0 = gunFile, weight0 = 1f };
                    bws.Add(new BoneWeight
                    {
                        boneIndex0 = map[Mathf.Clamp(w.boneIndex0, 0, map.Length - 1)], weight0 = w.weight0,
                        boneIndex1 = map[Mathf.Clamp(w.boneIndex1, 0, map.Length - 1)], weight1 = w.weight1,
                        boneIndex2 = map[Mathf.Clamp(w.boneIndex2, 0, map.Length - 1)], weight2 = w.weight2,
                        boneIndex3 = map[Mathf.Clamp(w.boneIndex3, 0, map.Length - 1)], weight3 = w.weight3,
                    });
                    glow.Add(p.material == "glow" && d.Key != "canhao_mao"); // pavio do canhao so brilha aceso (FuseFx)
                }
                foreach (var t in p.t) tris.Add(b0 + t);
            }
            var mesh = new Mesh { name = "Arq_" + d.Key };
            if (verts.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.boneWeights = bws.ToArray();
            mesh.bindposes = bindposes;
            MeshFix.Finish(mesh, glow);
            mesh.RecalculateBounds();
            nVerts = verts.Count;
            return mesh;
        }

        private static Vector3 Snap(Vector3 v)
        {
            v.Normalize();
            int i = Mathf.Abs(v.x) >= Mathf.Abs(v.y) && Mathf.Abs(v.x) >= Mathf.Abs(v.z) ? 0 : (Mathf.Abs(v.y) >= Mathf.Abs(v.z) ? 1 : 2);
            return Mathf.Abs(v[i]) > 0.85f ? Axis(i, v[i] > 0 ? 1 : -1) : v;
        }

        private static Vector3 Axis(int i, int sign)
        {
            var v = Vector3.zero;
            v[i] = sign;
            return v;
        }

        /// <summary>Malha estatica com uma submalha por material (default/glow).</summary>
        private static Mesh Build(HtfmModel model, out List<string> mats)
        {
            mats = new List<string>();
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var subs = new List<List<int>>();
            var glow = new List<bool>();
            foreach (var (p, _) in model.Parts)
            {
                // glow vem da UV2 (emissao na paleta) com o mesmo material Default: uma submalha so
                var kind = "default";
                int si = mats.IndexOf(kind);
                if (si < 0) { mats.Add(kind); subs.Add(new List<int>()); si = mats.Count - 1; }
                int b0 = verts.Count;
                int n = p.v.Length / 3;
                for (int i = 0; i < n; i++)
                {
                    verts.Add(new Vector3(p.v[3 * i], p.v[3 * i + 1], p.v[3 * i + 2]));
                    norms.Add(p.n != null ? new Vector3(p.n[3 * i], p.n[3 * i + 1], p.n[3 * i + 2]) : Vector3.up);
                    uvs.Add(p.uv != null ? new Vector2(p.uv[2 * i], p.uv[2 * i + 1]) : Vector2.zero);
                    glow.Add(p.material == "glow");
                }
                foreach (var t in p.t) subs[si].Add(b0 + t);
            }
            var m = new Mesh { name = model.Name };
            m.SetVertices(verts);
            m.SetNormals(norms);
            m.SetUVs(0, uvs);
            m.subMeshCount = subs.Count;
            for (int i = 0; i < subs.Count; i++) m.SetTriangles(subs[i], i);
            MeshFix.Finish(m, glow);
            m.RecalculateBounds();
            return m;
        }
    }
}
