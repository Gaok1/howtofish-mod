using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ArquipelagoPerdido.Content;
using ArquipelagoPerdido.Islands;
using ArquipelagoPerdido.Util;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Dev
{
    /// <summary>
    /// Carta do Radar Nautico (Islands/RadarCarta, RadarRelevo, RadarVeiculos):
    ///  radar_medir [ids] [meia] [passo]   mede o relevo pelos colisores do chao (raio de cima a cada 'passo' m, num
    ///                                     quadrado de lado 2*meia em volta do centro da ilha) e grava em
    ///                                     dev/out/relevo/&lt;id&gt;.bin (float32, linha 0 = norte) + &lt;id&gt;.json.
    ///                                     ids: 40,41,42 (padrao) ou 0..4 (ilhas do jogo, para conferir a escala)
    ///  carta [cx cz zoom]                 abre a carta direto (sem a trava) e poe a vista
    ///  carta_foto nome [cx cz zoom]       foto da carta desenhada numa RenderTexture (dev/out/nome.png)
    ///  carta_fechar | tecla_m             fecha / aperta M (no teclado do Input System, ou de mentira se nao der)
    ///  qa_radar                           a trava do M em todos os casos, icones, relevo e fotos
    /// </summary>
    internal sealed partial class DevBridge
    {
        private IEnumerator Radar(string[] a)
        {
            switch (a[0].ToLowerInvariant())
            {
                case "radar_medir": return RadarMedir(a.Length > 1 ? a[1] : "40,41,42", a.Length > 2 ? F(a[2]) : 0f, a.Length > 3 ? F(a[3]) : 0.5f);
                case "carta": return Carta(a, 1);
                case "carta_foto": return CartaFoto(a[1], a, 2);
                case "carta_fechar": RadarCarta.QaFechar(); return Esperar(0.3f);
                case "tecla_m": return TeclaM();
                case "qa_radar": return QaRadar();
                default: return null;
            }
        }

        // ------------------------------------------------------------------ medicao do relevo

        private static readonly Dictionary<int, float> MeiaPadrao = new Dictionary<int, float>
        {
            { 0, 30f }, { 1, 34f }, { 2, 36f }, { 3, 42f }, { 4, 85f }, { 40, 80f }, { 41, 135f }, { 42, 80f },
        };

        private IEnumerator RadarMedir(string ids, float meia, float passo)
        {
            var dir = Path.Combine(Out, "relevo");
            Directory.CreateDirectory(dir);
            int mask = GameInfo.LevelLayer;
            var camadas = Enumerable.Range(0, 32).Where(i => (mask & (1 << i)) != 0).Select(LayerMask.LayerToName);
            float agua = ModIslands.WaterY;
            Log($"  camadas do chao: {string.Join(",", camadas)}  agua {agua:0.00}");
            var hits = new RaycastHit[24];
            foreach (var s in ids.Split(','))
            {
                byte id = byte.Parse(s.Trim());
                if (!OpenWorld.Loaded.TryGetValue(id, out var spot) || !spot.Scene.IsValid()) { Log($"  ilha {id} nao carregada"); continue; }
                var centro = IslandManager.GetIslandInfo(id).IslandPosition;
                float m = meia > 0f ? meia : (MeiaPadrao.TryGetValue(id, out var mp) ? mp : 80f);
                int n = Mathf.RoundToInt(2f * m / passo);
                var alt = new float[n * n];
                float topo = agua + 120f;
                int terra = 0;
                float max = -100f;
                for (int row = 0; row < n; row++)
                {
                    float z = centro.z + m - (row + 0.5f) * passo;
                    for (int col = 0; col < n; col++)
                    {
                        float x = centro.x - m + (col + 0.5f) * passo;
                        int k = Physics.RaycastNonAlloc(new Vector3(x, topo, z), Vector3.down, hits, 200f, mask, QueryTriggerInteraction.Ignore);
                        float h = -100f;
                        for (int i = 0; i < k; i++)
                        {
                            var c = hits[i].collider;
                            if (!c || c.gameObject.scene != spot.Scene) continue; // so a ilha (nem barco, nem aviao, nem itens)
                            h = Mathf.Max(h, hits[i].point.y - agua);
                        }
                        alt[row * n + col] = h;
                        if (h > 0f) terra++;
                        if (h > max) max = h;
                    }
                    if (row % 40 == 39) yield return null;
                }
                var bytes = new byte[alt.Length * 4];
                Buffer.BlockCopy(alt, 0, bytes, 0, bytes.Length);
                File.WriteAllBytes(Path.Combine(dir, id + ".bin"), bytes);
                var nome = ModIslands.ById.TryGetValue(id, out var def) ? def.Key : "ilha" + id;
                File.WriteAllText(Path.Combine(dir, id + ".json"),
                    $"{{\"id\": {id}, \"nome\": \"{nome}\", \"cx\": {centro.x.ToString(Inv)}, \"cz\": {centro.z.ToString(Inv)}, " +
                    $"\"meia\": {m.ToString(Inv)}, \"passo\": {passo.ToString(Inv)}, \"n\": {n}, \"agua\": {agua.ToString(Inv)}, " +
                    $"\"ilha\": [{spot.Pos.x.ToString(Inv)}, {spot.Pos.z.ToString(Inv)}]}}", new UTF8Encoding(false));
                Log($"  ilha {id} ({nome}): centro {centro.x:0.0},{centro.z:0.0} (Island em {spot.Pos.x:0.0},{spot.Pos.z:0.0}), {n}x{n} a {passo} m, {terra * passo * passo:0} m2 acima da agua, topo {max:0.0} m");
            }
        }

        // ------------------------------------------------------------------ carta e fotos

        private static IEnumerator Carta(string[] a, int at)
        {
            if (!RadarCarta.Pronta) { Log("  sem Radar Nautico"); yield break; }
            if (!RadarCarta.Aberta) RadarCarta.QaAbrir();
            yield return null;
            if (a.Length > at + 2) RadarCarta.QaVer(new Vector2(F(a[at]), F(a[at + 1])), F(a[at + 2]));
            yield return null;
            yield return null;
            Log($"  carta {(RadarCarta.Aberta ? "aberta" : "FECHADA")}");
        }

        /// <summary>Pega a foto num OnGUI (a carta e IMGUI: so desenha no Repaint).</summary>
        private sealed class FotoCarta : MonoBehaviour
        {
            public Texture2D Foto;
            public bool Pedido;

            private void OnGUI()
            {
                if (!Pedido || Event.current.type != EventType.Repaint) return;
                Pedido = false;
                try { Foto = RadarCarta.QaFoto(); }
                catch (Exception e) { Log("  foto da carta: " + e.Message); }
            }
        }

        private IEnumerator CartaFoto(string nome, string[] a, int at)
        {
            yield return Carta(a, at);
            if (!RadarCarta.Aberta) yield break;
            var f = GetComponent<FotoCarta>();
            if (!f) f = gameObject.AddComponent<FotoCarta>();
            f.Foto = null;
            f.Pedido = true;
            for (int i = 0; i < 30 && !f.Foto; i++) yield return null;
            if (!f.Foto) { Log("  foto da carta: o OnGUI nao rodou"); yield break; }
            Save(f.Foto, nome, 1600);
            f.Foto = null;
        }

        // ------------------------------------------------------------------ M

        private static int teclaOk = -1; // 1 = o teclado do Input System aceita a tecla de mentira, 0 = nao

        /// <summary>Aperta M de verdade no teclado do Input System (o radar e o MoneyManager leem dele); sem isso, o M de mentira da trava.</summary>
        private static IEnumerator TeclaM()
        {
            var kb = Keyboard.current;
            if (kb != null && teclaOk != 0)
            {
                var antes = InputSystem.settings.backgroundBehavior;
                InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                if (!kb.enabled) InputSystem.EnableDevice(kb);
                yield return null;
                bool viu = false;
                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.M));
                for (int i = 0; i < 3 && !viu; i++) { yield return null; viu = kb.mKey.isPressed; }
                InputSystem.QueueStateEvent(kb, new KeyboardState());
                yield return null;
                yield return null;
                InputSystem.settings.backgroundBehavior = antes;
                if (viu) { teclaOk = 1; yield break; }
                teclaOk = 0;
                Log("  (o teclado nao pegou a tecla de mentira: M direto na trava da carta)");
            }
            RadarCarta.QaM = true;
            yield return null;
            yield return null;
        }

        // ------------------------------------------------------------------ qa_radar

        private static Item FindRadarPrefab() => FindItem("map");

        private static IEnumerable<Item> Bar(Player p) => p.Inventory._items.Select(kv => kv.Value).Where(i => i);

        /// <summary>Tira radar e mochila da mao e da barra (apaga), sai do aviao e do barco.</summary>
        private IEnumerator LimparRadar(Vector3 chao)
        {
            var p = Player.LocalPlayer;
            if (AviaoPiloto.Dentro) { Content.Aviao.Instancia?.SairLocal(); yield return new WaitForSecondsRealtime(1f); }
            RadarCarta.QaFechar();
            var held = p.Holding.HeldItem;
            if (held && (held is Map || held.ID == BackpackItem.Id))
            {
                var tag = BackpackItem.Of(held);
                if (tag) R.GetStatic<Dictionary<int, BackpackData>>(typeof(Backpack), "All").Remove(tag.Uid);
                held.Despawn();
                yield return new WaitForSecondsRealtime(0.5f);
            }
            foreach (var it in Bar(p).Where(i => i is Map || i.ID == BackpackItem.Id).ToList())
            {
                // mochila de teste: o conteudo sai junto, senao a guarda do anfitriao devolve outra igual em 10 s
                var tag = BackpackItem.Of(it);
                if (tag) R.GetStatic<Dictionary<int, BackpackData>>(typeof(Backpack), "All").Remove(tag.Uid);
                p.Inventory.RemoveItem(it);
                Server.Instance.Despawn(it.gameObject);
            }
            if (p.Holding.HeldItem) { p.Inventory.LocalTrySelectSlot(-1); yield return new WaitForSecondsRealtime(0.6f); }
            RadarCarta.QaAlvo(null);
            p.LocalTeleport(chao, 0f, true);
            yield return new WaitForSecondsRealtime(1.2f);
            RadarCarta.QaEsquecer();
        }

        /// <summary>
        /// A seta de destino aponta certo na tela do radar: o _mapRotation gira com o rumo do radar (_curRot), a seta
        /// gira -rumo do destino; na tela o angulo tem de ser _curRot - rumo do destino.
        /// </summary>
        private static bool SetaCerta(RadarUI radar, Transform seta, Vector2 eu, Vector2 alvo, out string conta)
        {
            var d = alvo - eu;
            float rumo = Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg;
            float giro = R.Get<float>(typeof(RadarUI), radar, "_curRot");
            float tela = (Quaternion.Inverse(radar.transform.rotation) * seta.rotation).eulerAngles.z;
            float erro = Mathf.Abs(Mathf.DeltaAngle(tela, giro - rumo));
            conta = $"rumo do destino {(rumo + 360f) % 360f:0}°, radar girado {giro:0}°, seta na tela {tela:0}° (erro {erro:0.0}°)";
            return erro < 3f;
        }

        /// <summary>Aperta M e diz se a carta abriu e se o aviso saiu.</summary>
        private IEnumerator ApertarM(Action<bool, bool> fim, float espera = 0.4f)
        {
            RadarCarta.QaFechar();
            yield return null;
            int avisos = RadarCarta.Avisos;
            RadarCarta.QaEsquecer();
            yield return TeclaM();
            for (float t = 0; t < espera && !RadarCarta.Aberta; t += 0.05f) yield return new WaitForSecondsRealtime(0.05f);
            // alguns quadros com a carta aberta: o OnGUI dela desenha (icones, seta)
            for (int i = 0; i < 4; i++) yield return null;
            fim(RadarCarta.Aberta, RadarCarta.Avisos > avisos);
        }

        private IEnumerator QaRadar()
        {
            Log("[qa] carta do radar");
            var p = Player.LocalPlayer;
            Ok(RadarCarta.Pronta, "Radar Nautico instalado e a trava presa na carta");
            if (!RadarCarta.Pronta || !p) yield break;
            Ok(RadarRelevo.Trocadas >= 3, $"relevo novo carregado ({RadarRelevo.Trocadas} ilhas)");
            var radar = FindRadarPrefab();
            Ok(radar is Map, "item Radar (Map) achado");
            if (!(radar is Map)) yield break;

            // em terra, na Geleira (spawn do jogador)
            var gel = OpenWorld.Loaded.TryGetValue(41, out var g) ? g : null;
            var chao = gel?.PlayerPoint ? gel.PlayerPoint.position : p.Transform.position;
            yield return LimparRadar(chao);
            bool aberta = false, aviso = false;
            void Pegar(bool ab, bool av) { aberta = ab; aviso = av; }

            // 1) sem nada
            var dinheiro = MoneyManager.Money;
            yield return ApertarM(Pegar);
            Ok(!aberta, "sem radar: M nao abre a carta");
            Ok(aviso, "sem radar: M avisa no chat");
            Ok(MoneyManager.Money == dinheiro, $"sem radar: M nao da dinheiro (${dinheiro} -> ${MoneyManager.Money})");

            // 2) barco com e sem o radar do barco
            var barco = BoatManager.Boat;
            if (barco && barco.VisualBoat)
            {
                bool tinha = barco.BoatRadarUnlocked;
                p.LocalTeleport(barco.VisualBoat.position + Vector3.up * 1.6f, barco.VisualBoat.eulerAngles.y, true);
                for (float t = 0; t < 4f && !p.Movement.OnBoat; t += 0.2f) yield return new WaitForSecondsRealtime(0.2f);
                Ok(p.Movement.OnBoat, "jogador a bordo do barco");
                barco._boatRadarUnlocked.Value = false;
                yield return new WaitForSecondsRealtime(0.3f);
                yield return ApertarM(Pegar);
                Ok(!aberta && aviso, "no barco sem o radar do barco: nao abre e avisa");
                barco._boatRadarUnlocked.Value = true;
                yield return new WaitForSecondsRealtime(0.3f);
                yield return ApertarM(Pegar);
                Ok(aberta, "no barco com o radar do barco: abre");
                yield return CartaFoto("radar_barco", new[] { "x" }, 9);
                RadarCarta.QaFechar();

                // pilotando o barco com destino: a seta amarela do proprio Radar Nautico (nao mexemos nela)
                barco.TrySetDriver(p);
                for (float t = 0; t < 3f && !Boat.IsDrivingLocally; t += 0.2f) yield return new WaitForSecondsRealtime(0.2f);
                Ok(Boat.IsDrivingLocally, "pilotando o barco");
                var bp = barco.VisualBoat.position;
                var alvoB = new Vector2(bp.x + 150f, bp.z + 90f);
                RadarCarta.QaAlvo(alvoB);
                yield return new WaitForSecondsRealtime(0.5f);
                var radarB = barco.GetComponentInChildren<RadarUI>(true);
                var setaB = radarB ? radarB.GetComponentsInChildren<UnityEngine.UI.Image>(true).FirstOrDefault(i => i.name == "ArqHelmWaypoint") : null;
                Ok(setaB && setaB.enabled, "barco com destino: seta amarela no radar do leme");
                if (setaB && setaB.enabled)
                {
                    var bp2 = barco.VisualBoat.position;
                    Ok(SetaCerta(radarB, setaB.transform, new Vector2(bp2.x, bp2.z), alvoB, out var contaB), "barco: a seta aponta para o destino (" + contaB + ")");
                }
                Ok(!RadarVeiculos.QaSeta || !RadarVeiculos.QaSeta.enabled || RadarVeiculos.QuadroSeta < Time.frameCount - 5, "barco: a seta do aviao nao aparece");
                RadarCarta.QaAlvo(null);
                barco.TrySetDriver(null);
                for (float t = 0; t < 3f && Boat.IsDrivingLocally; t += 0.2f) yield return new WaitForSecondsRealtime(0.2f);
                barco._boatRadarUnlocked.Value = tinha;
                p.LocalTeleport(chao, 0f, true);
                yield return new WaitForSecondsRealtime(1.2f);
            }
            else Ok(false, "barco no mundo");

            // 3) dentro do aviao
            bool liberado = AviaoRede.TemEstado && AviaoRede.Atual.Liberado;
            if (!liberado) { AviaoRede.Liberar(true); for (float t = 0; t < 5f && !Content.Aviao.Instancia; t += 0.2f) yield return new WaitForSecondsRealtime(0.2f); }
            if (Content.Aviao.Instancia)
            {
                yield return AviaoEntrar(0);
                Ok(AviaoPiloto.Dentro, "dentro do aviao");
                yield return ApertarM(Pegar);
                Ok(aberta, "dentro do aviao: abre");
                Ok(RadarCarta.QaSetaAviao(), "dentro do aviao: a seta da carta vira o aviao");
                var av = Content.Aviao.Instancia.transform.position;
                yield return CartaFoto("radar_aviao_dentro", new[] { "x", av.x.ToString(Inv), av.z.ToString(Inv), "8" }, 1);
                RadarCarta.QaFechar();
                Content.Aviao.Instancia.SairLocal();
                for (float t = 0; t < 3f && AviaoPiloto.Dentro; t += 0.2f) yield return new WaitForSecondsRealtime(0.2f);
                p.LocalTeleport(chao, 0f, true);
                yield return new WaitForSecondsRealtime(1.2f);
            }
            else Ok(false, "aviao no mundo");

            // 4) mochila vazia (como cliente: pergunta ao anfitriao)
            yield return Hold("arqmochila");
            var bag = BackpackItem.Of(p.Holding.HeldItem);
            Ok(bag, "mochila na mao");
            if (!bag) yield break;
            Backpack.QaAsClient = true;
            Backpack.QaForgetRadar();
            Ok(Backpack.CarriesRadar() == null, "cliente que nunca abriu a mochila nao sabe o que tem nela");
            yield return ApertarM(Pegar, 2.5f);
            Ok(!aberta && aviso, "mochila sem radar (cliente): pergunta, nao abre e avisa");
            Ok(Backpack.CarriesRadar() == false, "cliente ficou sabendo que a mochila nao tem radar");
            Backpack.QaAsClient = false;
            // a mochila vai para a barra
            p.Inventory.LocalTrySelectSlot(-1);
            yield return new WaitForSecondsRealtime(0.8f);
            Ok(!p.Holding.HeldItem && Bar(p).Any(i => i.ID == BackpackItem.Id), "mochila guardada na barra");

            // 5) radar na mao e no carrossel
            yield return Hold("map");
            Ok(p.Holding.HeldItem is Map, "radar na mao");
            yield return new WaitForSecondsRealtime(0.5f);
            yield return ApertarM(Pegar);
            Ok(aberta, "radar na mao: abre");
            Ok(RadarVeiculos.QuadroBarco > Time.frameCount - 30, "radar pequeno na mao mostra o barco");
            Ok(!Content.Aviao.Instancia || RadarVeiculos.QuadroAviao > Time.frameCount - 30, "radar pequeno na mao mostra o aviao");
            Ok(RadarCarta.QuadroBarco > Time.frameCount - 30, "carta desenha o barco");
            Ok(!Content.Aviao.Instancia || RadarCarta.QuadroAviao > Time.frameCount - 30, "carta desenha o aviao");
            Ok(!RadarCarta.QaSetaAviao(), "fora do aviao a seta e a do jogador");
            yield return CartaFoto("radar_geral", new[] { "x" }, 9);
            if (gel != null) yield return CartaFoto("radar_geleira", new[] { "x", gel.Pos.x.ToString(Inv), gel.Pos.z.ToString(Inv), "12" }, 1);
            if (OpenWorld.Loaded.TryGetValue(40, out var rec)) yield return CartaFoto("radar_recife", new[] { "x", rec.Pos.x.ToString(Inv), rec.Pos.z.ToString(Inv), "22" }, 1);
            if (OpenWorld.Loaded.TryGetValue(42, out var cem)) yield return CartaFoto("radar_cemiterio", new[] { "x", cem.Pos.x.ToString(Inv), cem.Pos.z.ToString(Inv), "18" }, 1);
            yield return FotoRadarPequeno("radar_pequeno");
            RadarCarta.QaFechar();

            // 5b) pilotando o aviao com destino: a seta amarela na borda do radar pequeno, que acompanha a curva
            if (Content.Aviao.Instancia)
            {
                // embarcar pede a mao vazia: o radar vai para a barra e volta para a mao ja sentado (so o teste
                // passa por cima do "sentado nao tira item"), para ter um radar pequeno na tela dentro do aviao
                p.Inventory.LocalTrySelectSlot(-1);
                yield return new WaitForSecondsRealtime(0.8f);
                yield return AviaoEntrar(0);
                Ok(AviaoPiloto.Dentro && AviaoPiloto.Lugar == 0, "pilotando o aviao");
                var slot = p.Inventory._items.FirstOrDefault(kv => kv.Value is Map).Key;
                p.Inventory.LocalTrySelectSlot(slot);
                for (float t = 0; t < 2f && !(p.Holding.HeldItem is Map); t += 0.1f) yield return new WaitForSecondsRealtime(0.1f);
                Ok(p.Holding.HeldItem is Map, "radar na mao dentro do aviao (so no teste)");
                var radarM = p.Holding.HeldItem ? p.Holding.HeldItem.GetComponentInChildren<RadarUI>(true) : null;
                var av = Content.Aviao.Instancia;
                var ap = av.transform.position;
                var alvoA = new Vector2(ap.x + 220f, ap.z - 60f);
                RadarCarta.QaAlvo(alvoA);
                Ok(RadarDestino.Tem(out var dest) && Mathf.Abs(dest.x - alvoA.x) < 0.01f, "RadarDestino.Tem le o destino da carta");
                RadarDestino.Rumo(ap, out var graus, out var metros);
                Log($"  destino a {metros:0} m, rumo {graus:0}°");
                yield return new WaitForSecondsRealtime(0.5f);
                bool viu = RadarVeiculos.QaSeta && RadarVeiculos.QaSeta.enabled && RadarVeiculos.QuadroSeta > Time.frameCount - 10;
                Ok(viu, "aviao com destino: seta amarela no radar pequeno");
                if (viu && radarM)
                {
                    var a0 = av.transform.position;
                    Ok(SetaCerta(radarM, RadarVeiculos.QaSeta.transform, new Vector2(a0.x, a0.z), alvoA, out var conta0), "aviao parado: a seta aponta para o destino (" + conta0 + ")");
                    float yaw0 = av.transform.eulerAngles.y;
                    // taxiando em curva na agua
                    Content.Aviao.QaComandos = new Vector3(0f, 0f, 1f);
                    if (av.F != null) av.F.Acelerador = 0.45f;
                    for (float t = 0; t < 7f && Mathf.Abs(Mathf.DeltaAngle(yaw0, av.transform.eulerAngles.y)) < 35f; t += 0.25f)
                        yield return new WaitForSecondsRealtime(0.25f);
                    float virou = Mathf.DeltaAngle(yaw0, av.transform.eulerAngles.y);
                    var a1 = av.transform.position;
                    Ok(Mathf.Abs(virou) > 15f, $"aviao virou ({virou:0}°)");
                    Ok(SetaCerta(radarM, RadarVeiculos.QaSeta.transform, new Vector2(a1.x, a1.z), alvoA, out var conta1), "aviao virando: a seta continua no destino (" + conta1 + ")");
                    yield return FotoRadarPequeno("radar_pequeno_aviao");
                    if (av.F != null) av.F.Acelerador = 0f;
                    Content.Aviao.QaComandos = null;
                    Content.Aviao.QaFreio = true;
                    yield return new WaitForSecondsRealtime(4f);
                    Content.Aviao.QaFreio = false;
                }
                else if (!radarM) Ok(false, "radar pequeno na mao dentro do aviao");
                RadarCarta.QaAlvo(null);
                yield return null;
                yield return null;
                Ok(!RadarVeiculos.QaSeta || !RadarVeiculos.QaSeta.enabled, "sem destino, sem seta no aviao");
                av.SairLocal();
                for (float t = 0; t < 4f && AviaoPiloto.Dentro; t += 0.2f) yield return new WaitForSecondsRealtime(0.2f);
                if (AviaoPiloto.Dentro) { AviaoRede.ResgatarNaRampa(); yield return new WaitForSecondsRealtime(1f); }
                p.LocalTeleport(chao, 0f, true);
                yield return new WaitForSecondsRealtime(1.2f);
            }

            p.Inventory.LocalTrySelectSlot(-1);
            yield return new WaitForSecondsRealtime(0.8f);
            var naBarra = Bar(p).FirstOrDefault(i => i is Map);
            Ok(!(p.Holding.HeldItem is Map) && naBarra, "radar guardado na barra (mao vazia)");
            yield return ApertarM(Pegar);
            Ok(aberta, "radar na barra: abre");
            RadarCarta.QaFechar();

            // 6) radar dentro da mochila (anfitriao e cliente)
            var bagItem = Bar(p).FirstOrDefault(i => i.ID == BackpackItem.Id);
            if (naBarra && bagItem)
            {
                var ask = AccessTools.Method(typeof(Backpack), "Ask");
                var op = AccessTools.Inner(typeof(Backpack), "Op");
                ask.Invoke(null, new object[] { Enum.ToObject(op, 1), bagItem.ObjectId, naBarra.ObjectId });
                for (float t = 0; t < 3f && Bar(p).Any(i => i is Map); t += 0.2f) yield return new WaitForSecondsRealtime(0.2f);
                Ok(!Bar(p).Any(i => i is Map) && !(p.Holding.HeldItem is Map), "radar guardado na mochila (sumiu da barra)");
                Ok(Backpack.CarriesRadar() == true, "anfitriao sabe que a mochila tem radar");
                yield return ApertarM(Pegar);
                Ok(aberta, "radar na mochila (anfitriao): abre");
                RadarCarta.QaFechar();

                Backpack.QaAsClient = true;
                Backpack.QaForgetRadar();
                yield return ApertarM(Pegar, 2.5f);
                Ok(aberta, "radar na mochila (cliente, pergunta ao anfitriao): abre");
                Ok(Backpack.CarriesRadar() == true, "cliente ficou sabendo do radar na mochila");
                RadarCarta.QaFechar();
                Backpack.QaAsClient = false;
            }
            else Ok(false, "radar e mochila na barra para guardar");

            // 7) sem radar de novo: a dica do canto some e M volta a avisar
            yield return LimparRadar(chao);
            yield return ApertarM(Pegar);
            Ok(!aberta && aviso, "sem radar de novo: nao abre e avisa");
            if (!liberado) AviaoRede.Liberar(false);
        }

        /// <summary>Foto do radar pequeno na mao (camera do jogador).</summary>
        private IEnumerator FotoRadarPequeno(string nome)
        {
            var p = Player.LocalPlayer;
            var c = p.Camera.CamTransform;
            yield return FreeCam(c.position, c.rotation, nome, 60f);
        }

        private IEnumerator Hold(string item) => Exec("hold " + item);
    }
}
