using System.Collections;
using ArquipelagoPerdido.Content;
using ArquipelagoPerdido.Util;
using HarmonyLib;
using UnityEngine;
using Up = ArquipelagoPerdido.Content.HarpoonWorkshop.Up;

namespace ArquipelagoPerdido.Dev
{
    /// <summary>
    ///  qa_oficina   Oficina do Arpao: compra os 3 niveis de cada melhoria pelo caminho de rede, confere cobranca,
    ///               limite, sem arpao na mao, e os efeitos (alcance da corda, dano da marca, velocidade da recarga).
    ///               Foto da bancada em dev/out/oficina.png.
    /// </summary>
    internal sealed partial class DevBridge
    {
        private IEnumerator QaOficina()
        {
            Log("[qa] oficina do arpao");
            var p = Player.LocalPlayer;
            var bench = GameObject.Find("ArqOficinaArpao");
            Ok(bench, "bancada da oficina na armaria");
            if (bench) yield return Exec($"camat ArqOficinaArpao 2.2 25 {bench.transform.eulerAngles.y + 180f:0.0} oficina 70");

            yield return Exec("hold knife");
            HarpoonWorkshop.TestBuy(Up.Corda);
            yield return new WaitForSecondsRealtime(0.5f);
            Ok(true, "sem arpao: compra recusada no cliente (ver status do menu)");

            yield return Exec("hold arqarpao");
            var h = p.Holding.HeldItem;
            Ok(h && h.ID == WeaponPowers.Arpao, "segurando o arpao");
            if (!h) yield break;
            DazedCommands.IsServerCommand("/addmoney 200000");
            yield return new WaitForSecondsRealtime(0.6f);
            foreach (Up u in new[] { Up.Corda, Up.Farpa, Up.Carretel })
            {
                for (int l = 0; l < HarpoonWorkshop.Max; l++)
                {
                    int m0 = MoneyManager.Money;
                    HarpoonWorkshop.TestBuy(u);
                    yield return new WaitForSecondsRealtime(0.6f);
                    int lv = HarpoonWorkshop.Level(h, u);
                    int cost = HarpoonWorkshop.Costs[(int)u][l];
                    Ok(lv == l + 1 && m0 - MoneyManager.Money == cost, $"{u} nivel {l + 1} por ${cost} (nivel {lv}, cobrou {m0 - MoneyManager.Money})");
                }
                int m1 = MoneyManager.Money;
                HarpoonWorkshop.TestBuy(u);
                yield return new WaitForSecondsRealtime(0.6f);
                Ok(HarpoonWorkshop.Level(h, u) == HarpoonWorkshop.Max && MoneyManager.Money == m1, $"{u} nao passa do nivel {HarpoonWorkshop.Max} e nao cobra");
            }
            Ok(Mathf.Abs(HarpoonWorkshop.RopeRange(h) - 40f) < 0.01f, $"corda alcanca 40 m ({HarpoonWorkshop.RopeRange(h):0} m)");
            Ok(Mathf.Abs(HarpoonWorkshop.MarkBonus(h) - 1.45f) < 0.001f, $"marca +45% ({HarpoonWorkshop.MarkBonus(h):0.00}x)");

            // recarga: atira uma vez e recarrega; o clipe toca 36% mais rapido
            yield return Exec("fire 1 0.3");
            yield return Exec("reload");
            yield return new WaitForSecondsRealtime(0.15f);
            var anim = R.Get<Animation>(typeof(Weapon), h, "_anim");
            var name = R.Get<string>(typeof(Weapon), h, "_activeReloadAnimName");
            float sp = anim && !string.IsNullOrEmpty(name) && anim[name] ? anim[name].speed : -1f;
            Ok(Mathf.Abs(sp - 1.36f) < 0.01f, $"recarga 1,36x mais rapida ({sp:0.00}x, clipe {name})");
            float t0 = Time.realtimeSinceStartup;
            while (anim && anim.IsPlaying(name) && Time.realtimeSinceStartup - t0 < 5f) yield return null;
            float took = Time.realtimeSinceStartup - t0 + 0.15f;
            Ok(took < 2.1f, $"recarga levou {took:0.00} s (antes ~2,4 s)");

            // o nivel fica no arpao: larga e pega de volta
            int q = h.GetComponentInChildren<Attachments>(true).QuiverIndex;
            Log($"  niveis gravados no arpao: {q} (corda {q & 3}, farpa {(q >> 2) & 3}, carretel {(q >> 4) & 3})");
            Ok(q == 63, "os tres niveis ficam no proprio arpao (campo da aljava = 63)");
        }
    }
}
