using System.Collections;
using ArquipelagoPerdido.Content;
using ArquipelagoPerdido.Util;
using UnityEngine;

namespace ArquipelagoPerdido.Dev
{
    /// <summary>
    ///  qa_mira_ads [arma]   fotos do que o jogador ve com a arma (padrao: arpao e a sniper do jogo como referencia):
    ///                       quadril e mirando com cada mira (ferro, red dot, luneta) e com o laser. Mede, com um tubarao
    ///                       parado a 12 m no centro da tela, o desvio do cano e onde o tiro instantaneo acertaria.
    ///                       Fotos em dev/out/mira_&lt;arma&gt;_&lt;caso&gt;.png.
    /// </summary>
    internal sealed partial class DevBridge
    {
        /// <summary>
        /// qa_mira_cal: parado, mira com a alca propria e com o red dot ate o anel/lente assentar no centro (calibracao
        /// automatica so de teste) e escreve no log o AdsFix a gravar em HarpoonSight.
        /// </summary>
        private IEnumerator QaMiraCal()
        {
            Log("[qa] calibrar mira do arpao");
            var p = Player.LocalPlayer;
            // referencia: onde a caixa do red dot fica na tela com a sniper do jogo mirando
            yield return Exec("hold sniperrifle");
            var sn = p.Holding.HeldItem as Weapon;
            if (sn)
            {
                QaEye(p, 14f, out var e0, out var d0, out _);
                AimAt(e0 + d0 * 12f);
                SetSync(sn.Attachments, "_syncedSight", (byte)1);
                yield return new WaitForSecondsRealtime(0.4f);
                R.Set(typeof(Weapon), sn, "_holdingAdsInput", true);
                yield return new WaitForSecondsRealtime(2.5f);
                var rdS = R.Get<System.Collections.Generic.List<Sight>>(typeof(Attachments), sn.Attachments, "_sights")[1];
                var rr = rdS ? rdS.GetComponentInChildren<MeshRenderer>() : null;
                if (rr)
                {
                    var e = p.Camera.CamTransform.InverseTransformPoint(rr.bounds.center);
                    HarpoonSight.RedDotBox = new Vector2(e.x / e.z, e.y / e.z);
                    Log($"  sniper: caixa do red dot em ({e.x / e.z:0.0000}, {e.y / e.z:0.0000})");
                }
                R.Set(typeof(Weapon), sn, "_holdingAdsInput", false);
                SetSync(sn.Attachments, "_syncedSight", (byte)0);
                yield return new WaitForSecondsRealtime(0.6f);
            }
            yield return Exec("hold arqarpao");
            var w = p.Holding.HeldItem as Weapon;
            var hs = w ? w.GetComponent<HarpoonSight>() : null;
            if (!hs) { Ok(false, "arpao com alca"); yield break; }
            QaEye(p, 14f, out var eye, out var dir, out _);
            AimAt(eye + dir * 12f);
            HarpoonSight.Calibrating = true;
            for (byte s = 0; s < 2; s++)
            {
                SetSync(w.Attachments, "_syncedSight", s);
                yield return new WaitForSecondsRealtime(0.4f);
                R.Set(typeof(Weapon), w, "_holdingAdsInput", true);
                yield return new WaitForSecondsRealtime(6f);
                Log($"  mira {s}: anel a {hs.CenterError().x:0.00} graus do centro");
                R.Set(typeof(Weapon), w, "_holdingAdsInput", false);
                yield return new WaitForSecondsRealtime(0.8f);
            }
            HarpoonSight.Calibrating = false;
            SetSync(w.Attachments, "_syncedSight", (byte)0);
            Log("  AdsFix: " + hs.CalibrationReport());
        }

        /// <summary>qa_mira_anda: mira com a alca e anda para frente e para o lado; mede o erro andando e depois de parar.</summary>
        private IEnumerator QaMiraAnda()
        {
            Log("[qa] mira andando");
            var p = Player.LocalPlayer;
            yield return Exec("hold arqarpao");
            var w = p.Holding.HeldItem as Weapon;
            var hs = w ? w.GetComponent<HarpoonSight>() : null;
            if (!hs) { Ok(false, "arpao com alca"); yield break; }
            foreach (byte s in new byte[] { 0, 1 })
            {
                SetSync(w.Attachments, "_syncedSight", s);
                yield return new WaitForSecondsRealtime(0.5f); // trocar de mira cancela o ADS no jogo
                QaEye(p, 14f, out var eye, out var dir, out _);
                AimAt(eye + dir * 12f);
                R.Set(typeof(Weapon), w, "_holdingAdsInput", true);
                yield return new WaitForSecondsRealtime(1.5f);
                float parado = hs.CenterError().y;
                foreach (var mv in new[] { new Vector2(0f, 1f), new Vector2(1f, 0f), new Vector2(-1f, 0.5f) })
                {
                    float max = 0f, sum = 0f; int n = 0;
                    R.Set(typeof(PlayerMovement), p.Movement, "_moveInput", mv);
                    for (float t = 0f; t < 2.5f; t += 0.1f)
                    {
                        yield return new WaitForSecondsRealtime(0.1f);
                        float er = hs.CenterError().y; max = Mathf.Max(max, er); sum += er; n++;
                    }
                    R.Set(typeof(PlayerMovement), p.Movement, "_moveInput", Vector2.zero);
                    yield return new WaitForSecondsRealtime(1.5f);
                    float depois = hs.CenterError().y;
                    Log($"  mira {s} (aim {R.Get<float>(typeof(Weapon), w, "_aimPercent"):0.00}), andando {mv}: media {sum / Mathf.Max(1, n):0.00}, max {max:0.00} graus; parado antes {parado:0.00}, depois {depois:0.00}");
                    Ok(depois < parado + 0.6f, $"mira {s} volta ao centro depois de andar {mv} ({depois:0.00} graus)");
                }
                R.Set(typeof(Weapon), w, "_holdingAdsInput", false);
                yield return new WaitForSecondsRealtime(0.8f);
            }
            SetSync(w.Attachments, "_syncedSight", (byte)0);
        }

        private IEnumerator QaMiraAds(string only)
        {
            Log("[qa] mira ads");
            var p = Player.LocalPlayer;
            bool godWas = PlayerManager.InGodMode;
            if (!godWas) DazedCommands.IsServerCommand("/godmode");
            foreach (var key in only != null ? new[] { only } : new[] { "sniperrifle", "arqarpao" })
            {
                yield return Exec("hold " + key);
                var w = p.Holding.HeldItem as Weapon;
                if (!w || !w.Attachments) { Ok(false, key + ": arma na mao"); continue; }
                QaEye(p, 14f, out var eye, out var dir, out _);
                Creature shark = null; // alvo fixo: o tubarao nadava e girava a camera
                R.Set(typeof(Weapon), w, "_holdingAdsInput", false);
                yield return new WaitForSecondsRealtime(0.5f);
                AimAt(shark ? shark.transform.position : eye + dir * 12f);
                yield return new WaitForSecondsRealtime(1.2f);
                yield return MiraFoto(p, w, key, "quadril", shark);

                for (byte s = 0; s < 3; s++)
                {
                    SetSync(w.Attachments, "_syncedSight", s);
                    yield return new WaitForSecondsRealtime(0.3f);
                    AimAt(shark ? shark.transform.position : eye + dir * 12f);
                    R.Set(typeof(Weapon), w, "_holdingAdsInput", true);
                    yield return new WaitForSecondsRealtime(1.4f);
                    yield return MiraFoto(p, w, key, "mira" + s, shark);
                    R.Set(typeof(Weapon), w, "_holdingAdsInput", false);
                    yield return new WaitForSecondsRealtime(0.8f);
                }
                SetSync(w.Attachments, "_syncedSight", (byte)0);
                SetSync(w.Attachments, "_syncedLaserSight", true);
                yield return new WaitForSecondsRealtime(0.5f);
                yield return MiraFoto(p, w, key, "laser", shark);
                SetSync(w.Attachments, "_syncedLaserSight", false);
                yield return QaClearSharks();
            }
            if (!godWas) DazedCommands.IsServerCommand("/godmode");
        }

        private static void SetSync<T>(Attachments a, string field, T v)
        {
            var sv = R.Get<FishNet.Object.Synchronizing.SyncVar<T>>(typeof(Attachments), a, field);
            if (sv != null) sv.Value = v;
        }

        private IEnumerator MiraFoto(Player p, Weapon w, string key, string caso, Creature alvo)
        {
            var cam = p.Camera.CamTransform;
            var fp = w.Attachments.FirePoint;
            Vector3 tgt = alvo ? alvo.transform.position : cam.position + cam.forward * 12f;
            float cano = Vector3.Angle(fp.forward, tgt - fp.position);
            float centro = Vector3.Angle(cam.forward, tgt - cam.position);
            string onde = "nada";
            if (Physics.Raycast(fp.position, fp.forward, out var h, 60f, GameInfo.ProjectileHitLayer, QueryTriggerInteraction.Ignore))
                onde = $"{h.collider.name} a {Vector3.Distance(h.point, tgt):0.00} m do alvo";
            float aim = R.Get<float>(typeof(Weapon), w, "_aimPercent");
            var hs = w.GetComponent<HarpoonSight>();
            string alca = hs ? $", alca: anel a {hs.CenterError().x:0.00} e conta a {hs.CenterError().y:0.00} graus do centro" : "";
            Log($"  {key} {caso}: aim {aim:0.00} (botao {R.Get<bool>(typeof(Weapon), w, "_holdingAdsInput")}), cano desvia {cano:0.0} graus, alvo a {centro:0.0} graus do centro, tiro bate em {onde}{alca}");
            if (caso == "laser")
            {
                var ls = R.Get<LaserSight>(typeof(Attachments), w.Attachments, "_laserSight");
                var ln = ls ? R.Get<LineRenderer>(typeof(LaserSight), ls, "_line") : null;
                Log($"    laser: ativo {(ls ? ls.gameObject.activeInHierarchy : false)}, componente {(ls ? ls.enabled : false)}, linha {(ln ? ln.enabled : false)}, ponto do laser a {(ln ? Vector3.Angle(ln.GetPosition(1) - cam.position, cam.forward) : -1f):0.00} graus do centro da tela");
            }
            yield return Exec($"shot mira_{key}_{caso} 960");
        }
    }
}
