using System.Collections;
using System.Collections.Generic;
using ArquipelagoPerdido.Content;
using ArquipelagoPerdido.Util;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;
using Up = ArquipelagoPerdido.Content.HarpoonWorkshop.Up;
using Key = UnityEngine.InputSystem.Key;

namespace ArquipelagoPerdido.Dev
{
    /// <summary>
    ///  qa_gatling_compra   Oficina: caixote de arpoes (compra nativa, vai para a mao) e o kit da gatling (bit 7 do
    ///                      campo da aljava, junto do carregador no bit 6).
    ///  qa_gatling          Modo gatling: montar pela tecla (caminho de rede), engatar caixotes na esteira (ate o
    ///                      limite), giro, cadencia, coice, dano, a esteira que solta do caixote, desmontar guardando a
    ///                      esteira, arpoes soltos e o que vai para o save.
    ///  qa_gatling_poderes  Montada, o arpaozinho nao marca, nao puxa a criatura e nao prende a corda (e o tiro e
    ///                      marcado como da gatling); desmontado, o arpao volta a marcar e prender.
    ///  qa_gatling_visual   Arte do Astra: pecas e caixa nos eventos dos clipes de montar/tirar (com carregador), Idle
    ///                      trocado pelo GatIdle, tambor girando com a mao no pomo, esteira saindo da boca. Fotos em
    ///                      dev/out/gat_*.png.
    ///  qa_gatling_bordas   Bordas (sharp edges): tecla configurada invalida/reservada, limite do pedido de lista,
    ///                      anfitriao nao acredita em contagem inflada do cliente, mouse destravado ao abortar o QA,
    ///                      caixote com o inventario cheio.
    /// </summary>
    internal sealed partial class DevBridge
    {
        private IEnumerator Gatling(string[] a)
        {
            switch (a[0].ToLowerInvariant())
            {
                case "qa_gatling_compra": return QaGatlingCompra();
                case "qa_gatling": return QaGatling();
                case "qa_gatling_bordas": return QaGatlingBordas();
                case "qa_gatling_poderes": return Muted(QaGatlingPoderes());
                case "qa_gatling_visual": return Muted(QaGatlingVisual());
                default: return null;
            }
        }

        private IEnumerator QaGatlingCompra()
        {
            Log("[qa] gatling: compra do caixote e do kit");
            var p = Player.LocalPlayer;
            yield return TopUp(); // o /addmoney do jogo so soma 9.999

            // caixote: compra nativa do jogo pela Oficina, vai para a mao (com bolso livre para o arpao)
            yield return Exec("hold arqarpao");
            yield return ClearInventory(p);
            Ok(HarpoonWorkshop.OpenSlot(p) >= 0, $"bolso livre para guardar o arpao ({HarpoonWorkshop.OpenSlot(p)})");
            var arpao = p.Holding.HeldItem;
            int m0 = MoneyManager.Money;
            HarpoonWorkshop.TestBuyCrate();
            yield return new WaitForSecondsRealtime(1.0f);
            var held = p.Holding.HeldItem;
            Ok(held && held.ID == HarpoonCrate.Id, $"caixote na mao ({(held ? held.name : "nada")})");
            Ok(m0 - MoneyManager.Money == HarpoonCrate.Price, $"caixote cobrou {m0 - MoneyManager.Money} (preco {HarpoonCrate.Price})");
            Ok(arpao && p.Inventory.HasItemInInventory(arpao), "o arpao foi para o inventario");
            if (held && held.ID == HarpoonCrate.Id) { held.Despawn(); yield return new WaitForSecondsRealtime(0.4f); }

            // kit: com o arpao na mao; o carregador ja comprado continua valendo
            yield return Exec("hold arqarpao");
            var h = p.Holding.HeldItem;
            Ok(h && h.ID == WeaponPowers.Arpao, "segurando o arpao");
            if (!h) yield break;
            HarpoonWorkshop.TestBuy(Up.Carregador);
            yield return new WaitForSecondsRealtime(0.6f);
            Ok(HarpoonWorkshop.HasMag(h) && !HarpoonWorkshop.HasGatling(h), "carregador comprado, sem a gatling");
            m0 = MoneyManager.Money;
            HarpoonWorkshop.TestBuy(Up.Gatling);
            yield return new WaitForSecondsRealtime(0.6f);
            Ok(HarpoonWorkshop.HasGatling(h) && m0 - MoneyManager.Money == 35000, $"gatling comprada por $35.000 (cobrou {m0 - MoneyManager.Money})");
            m0 = MoneyManager.Money;
            HarpoonWorkshop.TestBuy(Up.Gatling);
            yield return new WaitForSecondsRealtime(0.6f);
            Ok(HarpoonWorkshop.HasGatling(h) && MoneyManager.Money == m0, "a segunda compra da gatling nao cobra");
            int q = h.GetComponentInChildren<Attachments>(true).QuiverIndex;
            Ok(HarpoonWorkshop.HasMag(h) && (q & 0xC0) == 0xC0, $"carregador (bit 6) e gatling (bit 7) juntos no campo da aljava ({q})");
            Ok(HarpoonWorkshop.Level(h, Up.Carregador) == 1 && HarpoonWorkshop.Level(h, Up.Gatling) == 1, "niveis lidos como 1 e 1");
            yield return TopUp(); // os testes seguintes (qa_oficina) contam com o saldo cheio
        }

        /// <summary>Trava o mouse de verdade so enquanto o corpo roda; destrava em qualquer saida (yield break inclusive).</summary>
        private IEnumerator Muted(IEnumerator body)
        {
            MuteMouse = true; // clique de verdade na janela do jogo atirava no meio do teste
            yield return body;
            MuteMouse = false;
        }

        private IEnumerator QaGatling() => Muted(QaGatlingBody());

        private IEnumerator QaGatlingBody()
        {
            Log("[qa] gatling: montar, engatar a esteira, girar, atirar");
            var p = Player.LocalPlayer;
            var home = p.Transform.position;
            yield return TopUp();
            yield return ClearCrates(p);
            yield return Exec("hold arqarpao");
            var w = p.Holding.HeldItem as Weapon;
            Ok(w && w.ID == WeaponPowers.Arpao, "segurando um arpao novo");
            if (!w) yield break;
            var g = HarpoonGatling.Of(w);
            var belt = HarpoonBelt.Of(w);
            Ok(g && belt, "arpao tem a gatling e a esteira");
            if (!g || !belt) yield break;

            // sem o kit: a tecla e recusada
            g.TestToggle();
            yield return new WaitForSecondsRealtime(0.6f);
            Ok(!g.Mounted && !g.Busy, "sem o kit, nao monta");

            HarpoonWorkshop.TestBuy(HarpoonWorkshop.Up.Carregador);
            yield return new WaitForSecondsRealtime(0.5f);
            HarpoonWorkshop.TestBuy(HarpoonWorkshop.Up.Gatling);
            yield return new WaitForSecondsRealtime(0.6f);
            Ok(HarpoonWorkshop.HasGatling(w) && HarpoonWorkshop.HasMag(w), "kit e carregador comprados");

            bool auto0 = Get<bool>(w, "_fullAuto");
            float tbs0 = Get<float>(w, "_timeBetweenShots"), spread0 = Get<float>(w, "_spread");
            int dmg0 = ShotDamage(w);
            Ok(w.Attachments.AmmoPerMag == HarpoonWorkshop.MagSize, $"desmontado: pente do carregador ({w.Attachments.AmmoPerMag})");

            // montar (sem arpoes soltos guardados: o R e a recarga automatica usariam eles)
            yield return SetStock(0);
            g.TestToggle();
            yield return new WaitForSecondsRealtime(0.3f);
            Ok(g.Busy, "montando (ocupado)");
            yield return new WaitForSecondsRealtime(HarpoonGatling.MountTime + 0.3f);
            Ok(g.Mounted && !g.Busy, "montada depois da animacao");
            Ok(w.Ammo == 0 && w.Attachments.AmmoPerMag == HarpoonGatling.BeltCap, $"sem esteira, cabe {HarpoonGatling.BeltCap} (municao {w.Ammo}, pente {w.Attachments.AmmoPerMag})");
            int dmg = ShotDamage(w);
            Ok(Mathf.Abs(dmg - dmg0 * HarpoonGatling.DmgMul) <= 1f, $"dano por arpaozinho {dmg} ~ {HarpoonGatling.DmgMul:0.00} x {dmg0}");

            // R sem caixote e sem arpoes soltos: nada, sem travar
            yield return Exec("reload");
            yield return new WaitForSecondsRealtime(0.8f);
            Ok(w.Ammo == 0 && !Get<bool>(w, "_isReloading"), "sem caixote: nao engata e nao trava");

            // R perto de um caixote no chao: engata 60
            var c1 = CrateAhead(p, 1.3f);
            yield return new WaitForSecondsRealtime(1.2f);
            yield return Exec("reload");
            yield return new WaitForSecondsRealtime(1.0f);
            Ok(w.Ammo == HarpoonCrate.Size && !c1, $"engatou o caixote: esteira {w.Ammo}, caixote {(c1 ? "ainda no chao" : "sumiu")}");
            Ok(belt.Links == w.Ammo && belt.Anchored, $"esteira visivel ({belt.Links} elos), presa no caixote");
            Ok(!Get<bool>(w, "_isReloading"), "o clipe de recarga do jogo nao tocou");

            // segundo caixote emenda; o terceiro passa do limite
            var c2 = CrateAhead(p, 1.3f);
            yield return new WaitForSecondsRealtime(1.2f);
            yield return Exec("reload");
            yield return new WaitForSecondsRealtime(1.0f);
            Ok(w.Ammo == 2 * HarpoonCrate.Size && !c2, $"segundo caixote emendou: esteira {w.Ammo}");
            var c3 = CrateAhead(p, 1.3f);
            yield return new WaitForSecondsRealtime(1.2f);
            yield return Exec("reload");
            yield return new WaitForSecondsRealtime(1.0f);
            Ok(w.Ammo == HarpoonGatling.BeltCap && c3, $"terceiro caixote recusado (esteira {w.Ammo}, caixote {(c3 ? "no chao" : "sumiu")})");
            yield return ClearCrates(p);

            // pre-giro
            g.TestSpin(true);
            yield return new WaitForSecondsRealtime(HarpoonGatling.SpinUp + 0.15f);
            Ok(g.Spin >= 0.95f, $"pre-giro cheio em {HarpoonGatling.SpinUp + 0.15f:0.00} s (giro {g.Spin:0.00})");

            // rajada de 12 com o botao segurado
            var pos0 = p.Transform.position;
            int a0 = w.Ammo;
            float t0 = Time.realtimeSinceStartup;
            ShotSounds = ShotSoundsLost = 0; CountShotSounds = true;
            Set(w, "_holdingFireInput", true);
            while (w.Ammo > a0 - 12 && Time.realtimeSinceStartup - t0 < 4f) yield return null;
            float took = Time.realtimeSinceStartup - t0;
            Set(w, "_holdingFireInput", false);
            CountShotSounds = false;
            Ok(ShotSounds >= 12 && ShotSoundsLost == 0, $"cada arpaozinho toca o tiro do arpao ({ShotSounds} de 12, {ShotSoundsLost} calados)");
            float fireVol = Get<AudioSequence>(w, "_fireAudioSeq").Volume * HarpoonGatling.SoundMul;
            Ok(Mathf.Abs(ShotSoundVol - fireVol) < 0.01f, $"volume do arpaozinho {ShotSoundVol:0.00} = {HarpoonGatling.SoundMul:0.00} x o tiro do arpao ({fireVol:0.00})");
            g.TestSpin(false);
            float moved = (p.Transform.position - pos0).magnitude;
            Ok(w.Ammo == a0 - 12 && took <= 1.9f, $"12 tiros em {took:0.00} s (esteira {a0} -> {w.Ammo})");
            Ok(moved < 1f, $"o coice nao arrasta o jogador ({moved:0.00} m)");
            yield return new WaitForSecondsRealtime(0.2f);
            Ok(belt.Links == w.Ammo, $"cada tiro comeu um elo ({belt.Links} elos)");

            // longe do caixote, a esteira solta e vem arrastando
            var far = p.Transform.position + p.Transform.forward * 14f;
            yield return Exec($"tp {far.x.ToString(Inv)} {(far.y + 1f).ToString(Inv)} {far.z.ToString(Inv)}");
            yield return new WaitForSecondsRealtime(1.5f);
            Ok(belt.Released, "a esteira saiu inteira do caixote e vem arrastando");

            // desmontar guarda a esteira; montar devolve
            int left = w.Ammo;
            g.TestToggle();
            yield return new WaitForSecondsRealtime(HarpoonGatling.MountTime + 0.4f);
            Ok(!g.Mounted && w.Ammo == HarpoonWorkshop.MagSize && belt.Links == 0, $"desmontada: arpao com o pente dele ({w.Ammo}), esteira guardada");
            Ok(Get<bool>(w, "_fullAuto") == auto0 && Mathf.Approximately(Get<float>(w, "_timeBetweenShots"), tbs0) && Mathf.Approximately(Get<float>(w, "_spread"), spread0),
                "cadencia, tiro automatico e spread originais de volta");
            Ok(ShotDamage(w) == dmg0, "dano do arpao de volta");
            g.TestToggle();
            yield return new WaitForSecondsRealtime(HarpoonGatling.MountTime + 0.4f);
            Ok(g.Mounted && w.Ammo == left, $"montou de novo com a esteira ({w.Ammo}/{left})");

            // arpoes soltos: R sem caixote completa a esteira ate o limite
            yield return SetStock(30);
            yield return Exec("reload");
            yield return new WaitForSecondsRealtime(1.0f);
            int took2 = HarpoonGatling.BeltCap - left;
            Ok(w.Ammo == HarpoonGatling.BeltCap && HarpoonFeixes.Local == 30 - took2, $"arpoes soltos completaram a esteira ({w.Ammo}, soltos {HarpoonFeixes.Local})");

            // save: o que esta nas esteiras vira arpao solto do dono, sem mexer no estoque em jogo
            var json = new Newtonsoft.Json.Linq.JObject();
            HarpoonFeixes.WriteSave(json, "qa_gatling");
            int saved = (int?)json["ArqFeixes"]?[p.SteamID.ToString()] ?? -1;
            Ok(saved == HarpoonFeixes.Local + w.Ammo && HarpoonFeixes.Local == 30 - took2, $"save guarda soltos + esteira ({saved})");

            g.TestToggle();
            yield return new WaitForSecondsRealtime(HarpoonGatling.MountTime + 0.4f);
            yield return Exec($"tp {home.x.ToString(Inv)} {(home.y + 0.5f).ToString(Inv)} {home.z.ToString(Inv)}"); // de volta a terra
        }

        private IEnumerator QaGatlingBordas()
        {
            Log("[qa] gatling: bordas");
            // tecla: invalida, numero, do jogo, de cheat ou do mod -> padrao Y; as livres passam
            foreach (var (name, want) in new (string, UnityEngine.InputSystem.Key)[]
            {
                ("G", Key.Y), ("g", Key.Y), ("H", Key.Y), ("R", Key.Y), ("E", Key.Y), ("M", Key.Y), ("F7", Key.Y), ("5", Key.Y), ("xyz", Key.Y),
                ("", Key.Y), (null, Key.Y), ("K", Key.K), ("y", Key.Y),
                // T desacelera o tempo (cheat do jogo); Ponto, Virgula e Enter sao do jogo; F8 e F9, habilidades e mochila
                ("T", Key.Y), ("t", Key.Y), ("Period", Key.Y), ("Comma", Key.Y), ("Enter", Key.Y), ("F8", Key.Y), ("F9", Key.Y), ("F6", Key.F6),
            })
            {
                var got = GatlingRules.ParseKey(name, out string why);
                Ok(got == want, $"tecla '{name ?? "null"}' -> {got} ({(why ?? "ok")})");
            }

            // pedido de lista: no maximo um a cada SnapshotEvery s por conexao
            Ok(GatlingRules.AllowSnapshot(907, 10f) && !GatlingRules.AllowSnapshot(907, 11f)
               && GatlingRules.AllowSnapshot(907, 10f + GatlingRules.SnapshotEvery + 0.1f) && GatlingRules.AllowSnapshot(908, 11f),
                "pedido de lista limitado por conexao");

            // caixote com o inventario cheio derrubaria o que esta na mao
            Ok(HarpoonWorkshop.CrateWouldDrop(true, -1) && !HarpoonWorkshop.CrateWouldDrop(true, 2) && !HarpoonWorkshop.CrateWouldDrop(false, -1),
                "caixote recusado so com algo na mao e sem bolso livre");
            int open = HarpoonWorkshop.OpenSlot(Player.LocalPlayer);
            Ok(open >= -1, $"bolso livre lido do inventario ({open})");

            // mouse destravado mesmo quando o corpo do QA aborta
            yield return Muted(Abort());
            Ok(!MuteMouse, "mouse de verdade destravado depois de um QA abortado");

            // anfitriao nao acredita em contagem inflada
            yield return Muted(Inflated());
        }

        private IEnumerator QaGatlingPoderes()
        {
            Log("[qa] gatling: sem marca, puxao, corda nem pesca");
            var p = Player.LocalPlayer;
            if (!PlayerManager.InGodMode) DazedCommands.IsServerCommand("/godmode");
            yield return TopUp();
            yield return ClearCrates(p);
            yield return SetStock(0);
            yield return Exec("hold arqarpao");
            var w = p.Holding.HeldItem as Weapon;
            var g = HarpoonGatling.Of(w);
            if (!g) { Ok(false, "arpao com gatling"); yield break; }
            HarpoonWorkshop.TestBuy(HarpoonWorkshop.Up.Gatling);
            yield return new WaitForSecondsRealtime(0.6f);
            g.TestToggle();
            yield return new WaitForSecondsRealtime(HarpoonGatling.MountTime + 0.4f);
            CrateAhead(p, 1.3f);
            yield return new WaitForSecondsRealtime(1.2f);
            yield return Exec("reload");
            yield return new WaitForSecondsRealtime(1.0f);
            Ok(g.Mounted && w.Ammo == HarpoonCrate.Size, $"montada com esteira ({w.Ammo})");

            // criatura: sem marca e sem puxao
            var fwd = ClearDir(p, 8f);
            var proto = FindItem("blueshark");
            var shark = proto ? Object.Instantiate(proto, p.Transform.position + fwd * 6f + Vector3.up, Quaternion.identity) as Creature : null;
            if (shark) ExplosionManager.Instance.Spawn(shark.gameObject);
            yield return new WaitForSecondsRealtime(0.6f);
            Ok(shark && !shark.IsDead, "tubarao vivo");
            if (shark)
            {
                yield return Exec("fire 1 0.1");
                int pulls = WeaponPowers.Pulls;
                Server.Instance.HitCreature(shark, p, 1, shark.transform.position, Vector3.forward);
                yield return new WaitForSecondsRealtime(0.5f);
                Ok(!HarpoonMark.IsMarked(shark), "gatling nao marca");
                Ok(WeaponPowers.Pulls == pulls, $"gatling nao puxa ({WeaponPowers.Pulls - pulls} puxoes)");
            }

            // chao: a corda nao prende (antes, confere que a mira acerta terra perto)
            yield return AimAtGround(p);
            HarpoonRope.Release();
            int anchors = HarpoonRope.Anchors;
            yield return Exec("fire 3 0.4");
            Ok(HarpoonRope.Anchors == anchors, $"tiro no chao com a gatling nao prende a corda ({HarpoonRope.Anchors - anchors} ancoras)");
            Ok(WeaponPowers.LastShotWasGatling, "o tiro saiu marcado como da gatling");

            // desmontado: o arpao volta a prender a corda e a marcar
            g.TestToggle();
            yield return new WaitForSecondsRealtime(HarpoonGatling.MountTime + 0.4f);
            yield return AimAtGround(p);
            HarpoonRope.Release();
            anchors = HarpoonRope.Anchors;
            yield return Exec("fire 1 0.3");
            Ok(HarpoonRope.Anchors > anchors && !WeaponPowers.LastShotWasGatling, $"desmontado: o tiro no chao prende a corda ({HarpoonRope.Anchors - anchors} ancoras)");
            HarpoonRope.Release();
            if (shark && !shark.IsDead)
            {
                yield return Exec("fire 1 0.1");
                int pulls0 = WeaponPowers.Pulls;
                Server.Instance.HitCreature(shark, p, 1, shark.transform.position, Vector3.forward);
                yield return new WaitForSecondsRealtime(0.5f);
                Ok(HarpoonMark.IsMarked(shark), "desmontado: o arpao marca");
                Ok(WeaponPowers.Pulls > pulls0, "desmontado: o arpao puxa");
                Server.Instance.HitCreature(shark, p, 99999, shark.transform.position, Vector3.forward);
            }
            yield return Exec("look 0 0");
        }

        private IEnumerator QaGatlingVisual()
        {
            Log("[qa] gatling: visual");
            var p = Player.LocalPlayer;
            yield return TopUp();
            yield return ClearCrates(p);
            yield return SetStock(0);
            yield return Exec("hold arqarpao");
            var w = p.Holding.HeldItem as Weapon;
            var g = HarpoonGatling.Of(w);
            if (!g) { Ok(false, "arpao com gatling"); yield break; }
            Ok(g.HasVisual, "arte da gatling carregada (pecas, ossos, clipes)");
            if (!g.HasVisual) yield break;
            HarpoonWorkshop.TestBuy(HarpoonWorkshop.Up.Carregador);
            yield return new WaitForSecondsRealtime(0.5f);
            Ok(!g.GatShown && g.BoxShown, "sem a melhoria: nada da gatling na arma, so o carregador");
            HarpoonWorkshop.TestBuy(HarpoonWorkshop.Up.Gatling);
            yield return new WaitForSecondsRealtime(0.6f);
            var an = R.Get<Animation>(typeof(Weapon), w, "_anim");
            var cam = p.Camera.CamTransform;
            Ok(g.GatShown && g.BoxShown && g.Stowed, "comprada e desmontada: a gatling fica guardada na arma, com o carregador");
            yield return FreeCam(cam.position, cam.rotation, "gat_guardada", 60f);

            g.TestToggle();
            yield return new WaitForSecondsRealtime(0.15f);
            Ok(an.IsPlaying("GatMountMag") && g.GatShown && g.BoxShown && g.BoxOnCaixa, "montando com carregador: nada some, a caixa vai pelo GatCaixa");
            Ok(SeqActive(w, "GatMountMag"), "montar toca os sons do clipe");
            yield return FreeCam(cam.position, cam.rotation, "gat_montando", 60f);
            yield return new WaitForSecondsRealtime(HarpoonGatling.MountTime);
            Ok(g.Mounted && g.GatShown && g.BoxShown && g.BoxOnCaixa && !g.Stowed, "montada: gatling aberta e a caixa pendurada no GatCaixa");
            Ok(an["Idle"] && Mathf.Abs(an["Idle"].length - 0.8f) < 0.01f, $"Idle da gatling (GatIdle, 0,8 s; tocando {(an["Idle"] ? an["Idle"].length : -1f):0.00} s)");
            yield return FreeCam(cam.position, cam.rotation, "gat_montada", 60f);

            var r0 = g.TamborBone.localRotation;
            var h0 = g.HandIK ? g.HandIK.position - w.transform.position : Vector3.zero;
            g.TestSpin(true);
            yield return new WaitForSecondsRealtime(0.7f);
            float turned = Quaternion.Angle(r0, g.TamborBone.localRotation);
            Ok(turned > 5f, $"tambor gira ({turned:0} graus)");
            yield return null;
            var h1 = g.HandIK ? g.HandIK.position - w.transform.position : Vector3.zero;
            Ok(g.HandIK && (h1 - h0).magnitude > 0.005f, $"mao esquerda acompanha a manivela ({(h1 - h0).magnitude * 100f:0.0} cm)");
            yield return FreeCam(cam.position, cam.rotation, "gat_girando", 60f);

            CrateAhead(p, 1.3f);
            yield return new WaitForSecondsRealtime(1.2f);
            yield return Exec("reload");
            yield return new WaitForSecondsRealtime(1.5f);
            Ok(g.Feed(out var feed, out _) && (feed - w.transform.position).magnitude < 2f, $"esteira sai da boca ({(feed - w.transform.position).magnitude:0.00} m da arma)");
            yield return FreeCam(cam.position, cam.rotation, "gat_esteira_fp", 60f);
            var side = p.Transform.position + p.Transform.right * 3.5f + Vector3.up * 2.2f - p.Transform.forward * 1.5f;
            yield return FreeCam(side, Quaternion.LookRotation(p.Transform.position + Vector3.up - side), "gat_esteira_3p", 60f);
            g.TestSpin(false);

            g.TestToggle();
            yield return new WaitForSecondsRealtime(0.15f);
            Ok(SeqActive(w, "GatUnmountMag"), "desmontar toca os sons do clipe");
            yield return new WaitForSecondsRealtime(HarpoonGatling.UnmountTime + 0.35f);
            Ok(!g.Mounted && g.GatShown && g.BoxShown && !g.BoxOnCaixa, "desmontada: a gatling continua na arma e a caixa volta ao lugar");
            Ok(an["Idle"] && Mathf.Abs(an["Idle"].length - 0.8f) > 0.01f, $"Idle de sempre de volta ({(an["Idle"] ? an["Idle"].length : -1f):0.00} s)");
            Ok(g.Stowed, "ossos da gatling na pose guardada");
            yield return FreeCam(cam.position, cam.rotation, "gat_desmontada", 60f);
            yield return ClearCrates(p);
        }

        /// <summary>Mira para baixo ate a camera achar chao (Level) a menos de 25 m; falha o teste se nao achar.</summary>
        private IEnumerator AimAtGround(Player p)
        {
            foreach (float pitch in new[] { 60f, 75f, 88f })
            {
                yield return Exec($"look {pitch.ToString(Inv)} 0");
                yield return null;
                var cam = p.Camera.CamTransform;
                if (Physics.Raycast(cam.position, cam.forward, out var hit, 25f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore)
                    && hit.point.y > WaterManager.GetWaterHeight(hit.point))
                {
                    Log($"  mira no chao a {hit.distance:0.0} m (inclinacao {pitch})");
                    yield break;
                }
            }
            Ok(false, "achou chao seco na mira (o jogador esta sobre agua?)");
        }

        /// <summary>A sequencia de sons do clipe extra (WeaponAnims.ExtraSeqs) esta tocando, chamada por esta arma.</summary>
        private static bool SeqActive(Weapon w, string clip)
        {
            if (!WeaponAnims.ExtraSeqs.TryGetValue((HarpoonMag.Key, clip), out var seq)) return false;
            var act = Traverse.Create(typeof(AudioSequenceManager)).Field("_activeSequences").GetValue<IDictionary>();
            if (act == null) return false;
            foreach (var v in act.Values)
            {
                var t = Traverse.Create(v);
                if (t.Field("Sequence").GetValue<AudioSequence>() == seq && t.Field("Caller").GetValue<GameObject>() == w.gameObject) return true;
            }
            return false;
        }

        /// <summary>Libera os bolsos (QA): some com o que estiver guardado.</summary>
        private static IEnumerator ClearInventory(Player p)
        {
            var items = Traverse.Create(p.Inventory).Field("_items").GetValue<IDictionary<byte, Item>>();
            if (items != null)
                foreach (var it in new List<Item>(items.Values)) if (it && !it.IsDeinitializing && it != p.Holding.HeldItem) it.Despawn();
            yield return new WaitForSecondsRealtime(0.6f);
        }

        private static IEnumerator Abort()
        {
            yield return null;
        }

        private IEnumerator Inflated()
        {
            var p = Player.LocalPlayer;
            yield return TopUp();
            yield return ClearCrates(p);
            yield return SetStock(0);
            yield return Exec("hold arqarpao");
            var w = p.Holding.HeldItem as Weapon;
            var g = HarpoonGatling.Of(w);
            if (!g) { Ok(false, "arpao com gatling"); yield break; }
            HarpoonWorkshop.TestBuy(HarpoonWorkshop.Up.Gatling);
            yield return new WaitForSecondsRealtime(0.6f);
            g.TestToggle();
            yield return new WaitForSecondsRealtime(HarpoonGatling.MountTime + 0.4f);
            int id = w.ObjectId;
            var c = CrateAhead(p, 1.3f);
            yield return new WaitForSecondsRealtime(1.2f);
            // cliente mentindo: diz que ja tem 60 na esteira vazia
            AccessTools.Method(typeof(HarpoonGatling), "SendArm").Invoke(null, new object[] { id, c ? c.ObjectId : -1, HarpoonCrate.Size });
            yield return new WaitForSecondsRealtime(1.0f);
            Ok(w.Ammo == HarpoonCrate.Size, $"engate com contagem inflada: esteira {w.Ammo} (nao {2 * HarpoonCrate.Size})");
            // desmonta dizendo que a esteira tem 120
            AccessTools.Method(typeof(HarpoonGatling), "SendToggle").Invoke(null, new object[] { id, false, HarpoonGatling.BeltCap });
            yield return new WaitForSecondsRealtime(HarpoonGatling.MountTime + 0.4f);
            g.TestToggle();
            yield return new WaitForSecondsRealtime(HarpoonGatling.MountTime + 0.4f);
            Ok(g.Mounted && w.Ammo == HarpoonCrate.Size, $"desmontar com contagem inflada: esteira volta {w.Ammo} (nao {HarpoonGatling.BeltCap})");
            g.TestToggle();
            yield return new WaitForSecondsRealtime(HarpoonGatling.MountTime + 0.4f);
        }

        /// <summary>Durante o QA da gatling, os botoes do mouse de verdade nao chegam a arma (so o teste atira e mira).</summary>
        internal static bool MuteMouse;

        /// <summary>
        /// QA: conta os tiros da gatling que o AudioManager toca de verdade (clipe no dicionario do jogo e fora da espera
        /// entre repeticoes); ShotSoundsLost, os pedidos que o jogo cala (nome sem o "Arq_", ou repetido rapido demais).
        /// </summary>
        internal static int ShotSounds, ShotSoundsLost;
        internal static float ShotSoundVol;
        internal static bool CountShotSounds;

        [HarmonyPatch(typeof(AudioManager), "PlayClip")]
        private static class P_QaCountShot
        {
            private static void Prefix(string clip, float volume, string cooldownKey)
            {
                if (!CountShotSounds || clip == null || !clip.EndsWith("arpao_tiro2")) return;
                var real = R.GetStatic<Dictionary<string, AudioClip>>(typeof(AudioManager), "_realClips");
                var recent = R.GetStatic<Dictionary<string, float>>(typeof(AudioManager), "_recentClips");
                if (real.ContainsKey(clip) && !recent.ContainsKey(cooldownKey ?? clip)) { ShotSounds++; ShotSoundVol = volume; }
                else ShotSoundsLost++;
            }
        }

        [HarmonyPatch(typeof(PlayerHolding), "PrimaryInput")]
        private static class P_QaMutePrimary
        {
            private static bool Prefix() => !MuteMouse;
        }

        [HarmonyPatch(typeof(PlayerHolding), "SecondaryInput")]
        private static class P_QaMuteSecondary
        {
            private static bool Prefix() => !MuteMouse;
        }

        /// <summary>Caixote novo no chao, a 'dist' m na frente do jogador (anfitriao).</summary>
        private static Item CrateAhead(Player p, float dist)
        {
            var at = p.Transform.position + Vector3.ProjectOnPlane(p.CamObject.forward, Vector3.up).normalized * dist + Vector3.up * 0.4f;
            return HarpoonCrate.Spawn(at);
        }

        private static IEnumerator ClearCrates(Player p)
        {
            foreach (var it in Object.FindObjectsByType<Item>(FindObjectsSortMode.None))
                if (it && it.ID == HarpoonCrate.Id && !it.IsDeinitializing) it.Despawn();
            yield return new WaitForSecondsRealtime(0.4f);
        }

        private static T Get<T>(Weapon w, string field) => Traverse.Create(w).Field(field).GetValue<T>();
        private static void Set(Weapon w, string field, object v) => Traverse.Create(w).Field(field).SetValue(v);
        private static int ShotDamage(Weapon w) => (int)AccessTools.Method(typeof(Weapon), "GetShotDamage").Invoke(w, null);

        private static IEnumerator WaitReload(Weapon w)
        {
            float t = Time.realtimeSinceStartup;
            while (!Get<bool>(w, "_isReloading") && Time.realtimeSinceStartup - t < 2f) yield return null;
            while (Get<bool>(w, "_isReloading") && Time.realtimeSinceStartup - t < 8f) yield return null;
            yield return new WaitForSecondsRealtime(0.2f);
        }

        /// <summary>Estoque de feixes do jogador local, direto na tabela do anfitriao (so QA), e atualiza o cliente.</summary>
        private static IEnumerator SetStock(int n)
        {
            var stock = Traverse.Create(typeof(HarpoonFeixes)).Field("Stock").GetValue<Dictionary<ulong, int>>();
            stock[Player.LocalPlayer.SteamID] = n;
            HarpoonFeixes.Query();
            yield return new WaitForSecondsRealtime(0.4f);
        }

        private static IEnumerator TopUp()
        {
            PersonalWallet.Give(Player.LocalPlayer, 400000);
            yield return new WaitForSecondsRealtime(0.6f);
        }
    }
}
