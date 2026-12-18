using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using ArquipelagoPerdido.Util;
using HarmonyLib;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Corpo de quem esta sentado no aviao (o local e os outros jogadores), procedural:
    /// - maos: o piloto segura o manche (direita) e o acelerador (esquerda) e as maos andam com eles (W/S, A/D,
    ///   Shift/Ctrl); a direita vai na alavanca dos flaps enquanto ela mexe (X). Passageiro: maos de repouso viradas
    ///   para a frente do aviao. Vale para as maos de primeira pessoa do local e para os bracos (IK) dos outros.
    /// - pes: do piloto nos pedais (Q/E), dos passageiros no piso do lugar (sem "andar" no ar a 180 km/h).
    /// - tronco: em pe e reto no aviao (sem a inclinacao de corrida que o jogo poe pela velocidade).
    /// - camera de fora (C): o corpo do jogador local aparece (o jogo destroi o corpo "de outro" do local; aqui ele
    ///   fica guardado, escondido, e so liga na camera de fora sentado no aviao).
    /// </summary>
    internal static class AviaoCorpo
    {
        // ajuste fino da pega (espaco do pivo da peca, metros / graus); dev: aviao_mao
        internal static Vector3 AjPosR = Vector3.zero, AjPosL = Vector3.zero, AjRotR = Vector3.zero, AjRotL = Vector3.zero;

        private static readonly AccessTools.FieldRef<PlayerHands, Player> HPlayer = AccessTools.FieldRefAccess<PlayerHands, Player>("_player");
        private static readonly AccessTools.FieldRef<PlayerHands, Transform> HBoneR = AccessTools.FieldRefAccess<PlayerHands, Transform>("_handBoneRight");
        private static readonly AccessTools.FieldRef<PlayerHands, Transform> HBoneL = AccessTools.FieldRefAccess<PlayerHands, Transform>("_handBoneLeft");
        private static readonly AccessTools.FieldRef<PlayerHands, Transform[]> HDedosR = AccessTools.FieldRefAccess<PlayerHands, Transform[]>("_fingerTransformsRight");
        private static readonly AccessTools.FieldRef<PlayerHands, Transform[]> HDedosL = AccessTools.FieldRefAccess<PlayerHands, Transform[]>("_fingerTransformsLeft");
        private static readonly AccessTools.FieldRef<PlayerHands, HandTransforms> HOrigR = AccessTools.FieldRefAccess<PlayerHands, HandTransforms>("_handTransformsOrigRight");
        private static readonly AccessTools.FieldRef<PlayerHands, HandTransforms> HOrigL = AccessTools.FieldRefAccess<PlayerHands, HandTransforms>("_handTransformsOrigLeft");
        private static readonly AccessTools.FieldRef<PlayerHands, float> HAngulo = AccessTools.FieldRefAccess<PlayerHands, float>("_defaultHandAngle");
        private static readonly AccessTools.FieldRef<PlayerLegs, Player> LPlayer = AccessTools.FieldRefAccess<PlayerLegs, Player>("_player");
        private static readonly AccessTools.FieldRef<PlayerLegs, Transform[]> LAlvos = AccessTools.FieldRefAccess<PlayerLegs, Transform[]>("_legTargets");
        private static readonly AccessTools.FieldRef<PlayerLegs, Transform[]> LPolos = AccessTools.FieldRefAccess<PlayerLegs, Transform[]>("_ikPoles");
        private static readonly AccessTools.FieldRef<PlayerLegs, Transform[]> LPes = AccessTools.FieldRefAccess<PlayerLegs, Transform[]>("_footModels");
        private static readonly AccessTools.FieldRef<PlayerLegs, Vector3[]> LPesRot = AccessTools.FieldRefAccess<PlayerLegs, Vector3[]>("_footRotOffsets");
        private static readonly AccessTools.FieldRef<PlayerBody, Player> BPlayer = AccessTools.FieldRefAccess<PlayerBody, Player>("_player");
        private static readonly AccessTools.FieldRef<PlayerBody, Transform> BTronco = AccessTools.FieldRefAccess<PlayerBody, Transform>("_lowerBody");
        private static readonly AccessTools.FieldRef<PlayerBody, Transform> BCabeca = AccessTools.FieldRefAccess<PlayerBody, Transform>("_head");
        private static readonly AccessTools.FieldRef<PlayerBody, Vector3> BTroncoPos = AccessTools.FieldRefAccess<PlayerBody, Vector3>("_origBodyPos");

        private sealed class Mao
        {
            public float K, FlapAte, FlapAnt = -1f;
            // maos do Astra: clipes tocando, modo da mao direita (manche/flap), partida
            public int LugarAnt = -1;
            public string ClipeR, ClipeL;
            public float T0R, T0L, FlapParado;
            public bool NoFlap, Girando;
            public int[] MapaR, MapaL;
        }
        private static readonly ConditionalWeakTable<PlayerHands, Mao> Maos = new ConditionalWeakTable<PlayerHands, Mao>();
        private static Quaternion[] _pegaR, _pegaL;

        /// <summary>Lugar do jogador no aviao (0 piloto, 1-3 passageiros) ou -1.</summary>
        internal static int LugarDe(Player p)
        {
            var a = Aviao.Instancia;
            if (!a || !p) return -1;
            if (p == Player.LocalPlayer) return AviaoPiloto.Dentro ? AviaoPiloto.Lugar : -1;
            return Array.IndexOf(a.Lugares, p.ObjectId);
        }

        /// <summary>Ponto de uma peca animada (marcador na pose de repouso) seguindo o pivo dela.</summary>
        private static bool NaPeca(Aviao a, string peca, string marca, Vector3 aj, out Vector3 pos, out Transform pivo)
        {
            pos = Vector3.zero; pivo = null;
            if (!a.Modelo.Pecas.TryGetValue(peca, out var pc) || !a.Modelo.Tem(marca)) return false;
            pivo = pc.Pivo;
            pos = pivo.TransformPoint(a.Modelo.Marca(marca, pc.PosBase) - pc.PosBase + aj);
            return true;
        }

        private static Quaternion[] Pega(bool direita, int n)
        {
            var cache = direita ? _pegaR : _pegaL;
            if (cache != null && cache.Length >= n) return cache;
            var b = BoatManager.Boat;
            var ht = b ? (direita ? b.HandTransformsRight : b.HandTransformsLeft) : null;
            if (ht == null || !ht.Exists || ht.FingerRots == null || ht.FingerRots.Length < n) return null;
            if (direita) _pegaR = ht.FingerRots; else _pegaL = ht.FingerRots;
            return ht.FingerRots;
        }

        // ------------------------------------------------------------------ maos

        [HarmonyPatch(typeof(PlayerHands), "LateUpdate")]
        private static class Maos_
        {
            private static void Postfix(PlayerHands __instance)
            {
                try { Maos1(__instance); }
                catch (Exception e) { Plugin.L.LogWarning("[aviao] maos: " + e.Message); }
            }
        }

        private static void Maos1(PlayerHands h)
        {
            var st = Maos.GetOrCreateValue(h);
            var a = Aviao.Instancia;
            var p = HPlayer(h);
            int lugar = LugarDe(p);
            bool dentro = lugar >= 0 && p && !(p.Dying && p.Dying.IsDead);
            if (a && AviaoMaosAnim.Ok && (lugar == 0 || st.LugarAnt == 0 || st.ClipeR != null || st.ClipeL != null))
            {
                if (MaosAstra(h, st, a, p, dentro && lugar == 0)) return;
            }
            else st.LugarAnt = lugar;
            st.K = Mathf.MoveTowards(st.K, dentro ? 1f : 0f, Time.deltaTime / 0.35f);
            if (st.K <= 0f || !a) return;
            if (!dentro && lugar < 0) { st.K = 0f; return; }
            float k = st.K * st.K * (3f - 2f * st.K);
            var (o, r) = a.PoseVisual();
            float ang = HAngulo(h);
            var origR = HOrigR(h); var origL = HOrigL(h);
            if (origR == null || origL == null) return;
            var repouso = r * Quaternion.Euler(ang, 0f, 0f);
            Vector3 pR, pL; Quaternion qR, qL;
            bool pegaR = false, pegaL = false;
            if (lugar == 0)
            {
                // a alavanca dos flaps mexendo: a mao direita vai nela ate parar
                if (st.FlapAnt >= 0f && Mathf.Abs(a.FlapV - st.FlapAnt) > 1e-4f) st.FlapAte = Time.time + 0.35f;
                st.FlapAnt = a.FlapV;
                bool flap = Time.time < st.FlapAte;
                if (NaPeca(a, flap ? "alavanca_flap" : "manche", flap ? "mao_flap" : "mao_manche", AjPosR, out pR, out var pivR))
                { qR = pivR.rotation * Quaternion.Euler(AjRotR) * Quaternion.Euler(ang, 0f, 0f) * origR.HandRot; pegaR = true; }
                else { pR = DefPos(p, r, repouso, origR); qR = repouso * origR.HandRot; }
                if (NaPeca(a, "acelerador", "mao_acelerador", AjPosL, out pL, out var pivL))
                { qL = pivL.rotation * Quaternion.Euler(AjRotL) * Quaternion.Euler(ang, 0f, 0f) * origL.HandRot; pegaL = true; }
                else { pL = DefPos(p, r, repouso, origL); qL = repouso * origL.HandRot; }
            }
            else
            {
                // passageiro: maos na pose de descanso do jogo, mas viradas para a frente do aviao (nao para a camera)
                pR = DefPos(p, r, repouso, origR); qR = repouso * origR.HandRot;
                pL = DefPos(p, r, repouso, origL); qL = repouso * origL.HandRot;
            }
            var bR = HBoneR(h); var bL = HBoneL(h);
            if (bR) { bR.position = Vector3.Lerp(bR.position, pR, k); bR.rotation = Quaternion.Slerp(bR.rotation, qR, k); }
            if (bL) { bL.position = Vector3.Lerp(bL.position, pL, k); bL.rotation = Quaternion.Slerp(bL.rotation, qL, k); }
            Dedos(HDedosR(h), pegaR ? Pega(true, HDedosR(h)?.Length ?? 0) : null, k);
            Dedos(HDedosL(h), pegaL ? Pega(false, HDedosL(h)?.Length ?? 0) : null, k);
        }

        private static void Tocar(Mao st, bool direita, string clipe)
        {
            if (!AviaoMaosAnim.Clipes.ContainsKey(clipe)) clipe = null;
            if (direita) { st.ClipeR = clipe; st.T0R = Time.time; }
            else { st.ClipeL = clipe; st.T0L = Time.time; }
        }

        /// <summary>
        /// Maos do piloto com as poses do Astra. Devolve falso quando nao ha nada a fazer (a mao fica com o jogo, ou
        /// cai no caminho dos passageiros).
        /// </summary>
        private static bool MaosAstra(PlayerHands h, Mao st, Aviao a, Player p, bool piloto)
        {
            if (piloto && st.LugarAnt != 0) { Tocar(st, true, "pegar_r"); Tocar(st, false, "pegar_l"); st.NoFlap = false; st.FlapAnt = a.FlapV; }
            if (!piloto && st.LugarAnt == 0) { Tocar(st, true, "soltar_r"); Tocar(st, false, "soltar_l"); }
            st.LugarAnt = piloto ? 0 : LugarDe(p);
            if (!piloto && st.ClipeR == null && st.ClipeL == null) return false;

            // flaps: a direita vai na alavanca quando ela comeca a mexer e volta quando para
            if (piloto)
            {
                bool mexe = st.FlapAnt >= 0f && Mathf.Abs(a.FlapV - st.FlapAnt) > 1e-4f;
                st.FlapAnt = a.FlapV;
                if (mexe) st.FlapParado = Time.time;
                if (mexe && !st.NoFlap && AviaoMaosAnim.Poses.ContainsKey("flap_0")) { st.NoFlap = true; Tocar(st, true, "flap_ida"); }
                if (st.NoFlap && Time.time - st.FlapParado > 0.25f && st.ClipeR == null) { st.NoFlap = false; Tocar(st, true, "flap_volta"); }
                // partida: o motor girando sem pegar (engasgando) -> a esquerda da a partida
                bool girando = a.Rotacao > 0.005f && !a.Motor;
                if (girando && !st.Girando) Tocar(st, false, "partida");
                st.Girando = girando;
            }

            float aperto = a.Estol ? 0.8f : Mathf.Clamp01((a.ApertoAte - Time.time) / 0.5f);
            Func<string, AviaoMaosAnim.Mundo> viva = nome =>
            {
                if (string.IsNullOrEmpty(nome)) return default;
                // as poses de pega viram a mistura viva pelos comandos (o fim do clipe casa com ela)
                if (nome == "manche_0")
                    return AviaoMaosAnim.Apertar(a, AviaoMaosAnim.Manche(a, a.Prof, a.Ail), "manche_aperto", "manche_0", aperto);
                if (nome == "manete_0" || nome == "manete_1")
                    return AviaoMaosAnim.Apertar(a, AviaoMaosAnim.Manete(a, a.Acel), "manete_aperto", "manete_0", aperto);
                if (nome == "flap_0" || nome == "flap_1") return AviaoMaosAnim.Flap(a, a.FlapV);
                return AviaoMaosAnim.Estatica(a, nome);
            };
            var baseR = piloto ? viva(st.NoFlap ? "flap_0" : "manche_0") : default;
            var baseL = piloto ? viva("manete_0") : default;
            Aplicar(h, st, a, true, baseR, piloto ? 1f : 0f, viva);
            Aplicar(h, st, a, false, baseL, piloto ? 1f : 0f, viva);
            return true;
        }

        private static void Aplicar(PlayerHands h, Mao st, Aviao a, bool direita, AviaoMaosAnim.Mundo alvo, float peso, Func<string, AviaoMaosAnim.Mundo> viva)
        {
            string nome = direita ? st.ClipeR : st.ClipeL;
            if (nome != null && AviaoMaosAnim.Clipes.TryGetValue(nome, out var c))
            {
                float t = Time.time - (direita ? st.T0R : st.T0L);
                if (AviaoMaosAnim.Amostrar(a, c, Mathf.Min(t, c.Duracao), viva, out var m, out var pc)) { alvo = m; peso = pc; }
                AviaoMaosAnim.PecaDoClipe(a, c, Mathf.Min(t, c.Duracao));
                if (t >= c.Duracao) { if (direita) st.ClipeR = null; else st.ClipeL = null; }
            }
            if (!alvo.Valida || peso <= 1e-3f) return;
            var osso = direita ? HBoneR(h) : HBoneL(h);
            if (osso)
            {
                osso.position = Vector3.Lerp(osso.position, alvo.Pos, peso);
                osso.rotation = Quaternion.Slerp(osso.rotation, alvo.Rot, peso);
            }
            var dedos = direita ? HDedosR(h) : HDedosL(h);
            if (alvo.Dedos == null || dedos == null) return;
            var mapa = direita ? (st.MapaR ?? (st.MapaR = AviaoMaosAnim.Mapa(dedos, true))) : (st.MapaL ?? (st.MapaL = AviaoMaosAnim.Mapa(dedos, false)));
            for (int i = 0; i < mapa.Length && i < alvo.Dedos.Length; i++)
            {
                int k = mapa[i];
                if (k >= 0 && dedos[k]) dedos[k].localRotation = Quaternion.Slerp(dedos[k].localRotation, alvo.Dedos[i], peso);
            }
        }

        /// <summary>Pose de descanso do jogo (CurDefaultHandPos), com a cabeca virada para a frente do aviao.</summary>
        private static Vector3 DefPos(Player p, Quaternion r, Quaternion repouso, HandTransforms orig)
        {
            var baseP = p.Transform.position + r * Vector3.up * p.Camera.CamHeight;
            return baseP + repouso * orig.HandPos;
        }

        private static void Dedos(Transform[] dedos, Quaternion[] pega, float k)
        {
            if (dedos == null || pega == null) return;
            for (int i = 0; i < dedos.Length && i < pega.Length; i++)
                if (dedos[i]) dedos[i].localRotation = Quaternion.Slerp(dedos[i].localRotation, pega[i], k);
        }

        // ------------------------------------------------------------------ pes

        [HarmonyPatch(typeof(PlayerLegs), "Update")]
        private static class Pes_
        {
            private static void Postfix(PlayerLegs __instance)
            {
                try { Pes1(__instance); }
                catch (Exception e) { Plugin.L.LogWarning("[aviao] pes: " + e.Message); }
            }
        }

        private static void Pes1(PlayerLegs l)
        {
            var p = LPlayer(l);
            int lugar = LugarDe(p);
            var a = Aviao.Instancia;
            if (lugar < 0 || !a) return;
            var alvos = LAlvos(l); var polos = LPolos(l); var pes = LPes(l); var rots = LPesRot(l);
            if (alvos == null || alvos.Length < 2) return;
            var (o, r) = a.PoseVisual();
            var tronco = p.Body ? p.Body.LowerBody : null;
            for (int i = 0; i < 2; i++)
            {
                // 0 = pe direito, 1 = esquerdo (como o PlayerLegs)
                Vector3 pe;
                if (!(lugar == 0 && NaPeca(a, i == 0 ? "pedal_r" : "pedal_l", i == 0 ? "pe_pedal_r" : "pe_pedal_l", Vector3.zero, out pe, out _)))
                    pe = a.Assento(lugar) + r * new Vector3(i == 0 ? 0.14f : -0.14f, 0.06f, 0.1f);
                if (alvos[i]) alvos[i].position = pe;
                if (polos != null && i < polos.Length && polos[i] && tronco)
                    polos[i].position = Vector3.Lerp(pe, tronco.position, 0.5f) + r * Vector3.forward;
                if (pes != null && i < pes.Length && pes[i])
                    pes[i].rotation = Quaternion.LookRotation(r * Vector3.forward, r * Vector3.up) * Quaternion.Euler(rots != null && i < rots.Length ? rots[i] : Vector3.zero);
            }
        }

        // ------------------------------------------------------------------ tronco e cabeca

        [HarmonyPatch(typeof(PlayerBody), "LateUpdate")]
        private static class Tronco_
        {
            private static void Postfix(PlayerBody __instance)
            {
                try
                {
                    var p = BPlayer(__instance);
                    int lugar = LugarDe(p);
                    var a = Aviao.Instancia;
                    if (lugar < 0 || !a) return;
                    var (o, r) = a.PoseVisual();
                    var t = BTronco(__instance);
                    if (t) { t.localPosition = BTroncoPos(__instance); t.rotation = r; }
                    // o corpo do local na camera de fora olha para onde a camera de dentro olharia
                    if (p == Player.LocalPlayer)
                    {
                        var c = BCabeca(__instance);
                        if (c) c.rotation = r * AviaoPiloto.OlharRelativo();
                    }
                }
                catch (Exception e) { Plugin.L.LogWarning("[aviao] tronco: " + e.Message); }
            }
        }

        // ------------------------------------------------------------------ corpo do local na camera de fora

        private static List<GameObject> _guardados;
        private static MonoBehaviour[] _comps;
        private static Player _dono;
        private static bool _visivel, _pintado;

        internal static bool CorpoVisivel => _visivel;
        internal static int CorpoPecas => _guardados?.Count ?? 0;

        /// <summary>O jogo destroi o corpo "de outro" do jogador local; aqui ele fica guardado e desligado.</summary>
        [HarmonyPatch(typeof(Player), "InitializePlayer")]
        private static class Guardar
        {
            private static void Prefix(Player __instance)
            {
                try
                {
                    if (!__instance.Owner.IsLocalClient) return;
                    var lista = R.Get<List<GameObject>>(typeof(Player), __instance, "_otherObjects");
                    if (lista == null || lista.Count == 0) return;
                    _guardados = new List<GameObject>(lista);
                    _dono = __instance;
                    _comps = R.Get<MonoBehaviour[]>(typeof(Player), __instance, "_disableWhenLocal");
                    _visivel = false;
                    _pintado = false;
                    R.Set(typeof(Player), __instance, "_otherObjects", new List<GameObject>());
                    foreach (var g in _guardados) if (g) g.SetActive(false);
                }
                catch (Exception e) { Plugin.L.LogWarning("[aviao] guardar corpo local: " + e.Message); _guardados = null; }
            }
        }

        private static bool Seguro(MonoBehaviour c) => c is PlayerBody || c is PlayerLegs || c is PlayerArms || c is IK;

        /// <summary>Liga/desliga o corpo do local (so na camera de fora, sentado, vivo).</summary>
        internal static void Atualizar()
        {
            var p = Player.LocalPlayer;
            bool quer = p && p == _dono && AviaoPiloto.Dentro && AviaoPiloto.Terceira && !(p.Dying && p.Dying.IsDead);
            if (quer != _visivel) Mostrar(quer);
            if (_visivel) Colocar();
        }

        private static void Mostrar(bool sim)
        {
            if (_guardados == null || !_dono) { _visivel = false; return; }
            try
            {
                _visivel = sim;
                if (sim) Colocar();
                foreach (var g in _guardados) if (g) g.SetActive(sim);
                if (_comps != null) foreach (var c in _comps) if (c && Seguro(c)) c.enabled = sim;
                if (!sim) return;
                // o corpo do local so aparece: sem colisao (hitbox de "outro"), sem fisica, sem plaquinha de nome
                foreach (var g in _guardados)
                {
                    if (!g) continue;
                    foreach (var col in g.GetComponentsInChildren<Collider>(true)) col.enabled = false;
                    foreach (var rb in g.GetComponentsInChildren<Rigidbody>(true)) { rb.isKinematic = true; rb.detectCollisions = false; rb.interpolation = RigidbodyInterpolation.None; }
                }
                var nome = R.Get<Transform>(typeof(OtherPlayer), _dono.Other, "_otherPlayerCanvasHolder");
                if (nome) nome.gameObject.SetActive(false);
                if (!_pintado)
                {
                    _pintado = true;
                    try { AccessTools.Method(typeof(PlayerSkin), "InitializeOther").Invoke(_dono.Skin, null); } catch (Exception e) { Plugin.L.LogWarning("[aviao] pele do corpo local: " + e.Message); }
                    try { _dono.Body.ToggleOldModel(_dono.IsBean); } catch { }
                }
                var h = _dono.Hands;
                if (h && _dono.Arms) _dono.Arms.SetIKTarget(HBoneR(h), HBoneL(h));
                try { _dono.Body.Reset(); } catch { }
                Plugin.L.LogInfo($"[aviao] corpo local visivel na camera de fora ({_guardados.Count} pecas)");
            }
            catch (Exception e) { Plugin.L.LogWarning("[aviao] corpo local: " + e.Message); }
        }

        private static readonly AccessTools.FieldRef<OtherPlayer, CapsuleCollider> ColOutro = AccessTools.FieldRefAccess<OtherPlayer, CapsuleCollider>("_col");

        /// <summary>Poe o corpo "de outro" do local no assento, como o Aviao faz com os outros jogadores sentados.</summary>
        internal static void Colocar()
        {
            var a = Aviao.Instancia;
            if (!a || !_dono || !_dono.Other || AviaoPiloto.Lugar < 0) return;
            var t = _dono.Other.Transform;
            if (!t) return;
            var (o, r) = a.PoseVisual();
            var col = ColOutro(_dono.Other);
            float pes = col ? col.height * 0.5f * Mathf.Abs(col.transform.lossyScale.y) : 0.9f;
            t.position = a.Assento(AviaoPiloto.Lugar) + r * Vector3.up * pes;
            t.rotation = r;
            var cam = _dono.Other.CamProxy;
            if (cam) cam.rotation = r * AviaoPiloto.OlharRelativo();
        }
    }
}
