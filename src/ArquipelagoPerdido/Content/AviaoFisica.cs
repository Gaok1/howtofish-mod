using System;
using System.Collections.Generic;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>O que a fisica do aviao pergunta ao mundo (no jogo: agua com ondas e chao do Level; no teste: plano).</summary>
    internal interface IAviaoMundo
    {
        /// <summary>Altura da agua em (x, z).</summary>
        float Agua(Vector3 p);

        /// <summary>Chao embaixo de p (raio para baixo a partir de ~2,5 m acima). Falso se nao ha chao.</summary>
        bool Chao(Vector3 p, out float altura, out Vector3 normal);

        /// <summary>Algo solido no caminho de 'de' ate 'ate' (esfera de raio r)?</summary>
        bool Obstaculo(Vector3 de, Vector3 ate, float r, out Vector3 normal);

        /// <summary>Vento (rajadas) no ponto, em m/s.</summary>
        Vector3 Vento(Vector3 p, float t);
    }

    /// <summary>Numeros do voo. Valores padrao: aviao de ~700 kg, 11 m de envergadura, motor de popa de 4 kN.</summary>
    internal sealed class AviaoParams
    {
        // massa e inercia (eixos do corpo do Unity: x = arfagem, y = guinada, z = rolagem)
        public float Massa = 700f;
        public Vector3 Inercia = new Vector3(1900f, 2600f, 1700f);
        public float AlturaCG = 0.6f;            // CG acima da origem do modelo (linha d'agua)

        // asa
        public float Area = 18f, Envergadura = 11f, Corda = 1.65f, Rho = 1.225f;
        public float CL0 = 0.25f, CLa = 4.8f, AlfaEstol = 15f * Mathf.Deg2Rad, AlfaEstolNeg = -12f * Mathf.Deg2Rad;
        public float CD0 = 0.045f, KInduzido = 0.06f;
        public float FlapCL = 0.6f, FlapCD = 0.06f, FlapCm = -0.09f, FlapEstol = 2f * Mathf.Deg2Rad;

        // estabilidade e comandos (derivadas por radiano; comandos por curso inteiro)
        public float Cm0 = 0.05f, Cma = -0.9f, Cmq = -14f, CmProfundor = 0.42f;
        public float Cnb = 0.09f, Cnr = -0.14f, CnLeme = 0.07f, CnAileron = -0.008f;
        public float Clb = -0.07f, Clp = -0.5f, Clr = 0.07f, ClAileron = 0.055f;
        public float CYb = -0.7f;
        public float SoproCauda = 21f;           // vento da helice na cauda (m/s equivalentes com motor cheio)
        public float EstolSacode = 0.05f;        // rolagem aleatoria no estol (asa que cai)

        // motor
        public float TracaoParada = 4000f, VelHelice = 90f, Marcha = 0.12f, TempoRotacao = 0.8f, TempoPartida = 1.3f;
        public float FatorP = 0.004f;            // guinada para a esquerda com motor cheio e pouca velocidade
        public float BracoTracao = 0.15f;        // fracao do momento da linha de tracao alta (nariz desce ao acelerar)
        public float Teto = 260f, TetoFaixa = 160f;
        public Vector3 Helice = new Vector3(0, 2.6f, 0.5f);   // cubo da helice (origem do modelo)

        // agua
        public float RhoAgua = 1000f, FundoMax = 0.8f, AmortAgua = 0.9f;
        public float LemeAgua = 2600f, GiroAgua = 3200f, Planeio = 0.55f;
        public List<Vector4> Celulas = new List<Vector4>();   // (x, y, z, area) no espaco do modelo; y = fundo
        public float EscalaArea = 1f;                          // calibrada para boiar na linha d'agua

        // chao (esquis)
        public List<Vector3> Apoios = new List<Vector3>();     // pontos de contato (espaco do modelo)
        public float Mola = 36000f, Amort = 3600f, AtritoFrente = 0.15f, AtritoLado = 0.7f, LemeChao = 1800f, Freio = 4f;

        // batidas
        public List<Vector3> Quinas = new List<Vector3>();     // nariz, pontas de asa, helice, cauda (espaco do modelo)
        // vida do casco (0..100): pancada pequena tira um pouco e volta devagar (o Helio amarrou tudo com folga);
        // so uma sequencia de pancadas fortes ou uma muito forte quebra. Dano = fator * (impacto - limiar)^2.
        public float VidaMax = 100f, VidaVolta = 0.6f;
        public float AguaLimiar = 4.5f, AguaFator = 2.6f, AguaQuebra = 11f;   // descida (m/s) do CG ao tocar a agua
        public float AguaRapida = 30f, AguaRapidaFator = 0.04f;               // tocar a agua muito rapido (m/s)
        public float MergulhoArf = -25f, MergulhoVel = 22f;                   // nariz enfiado: arfagem (graus) e velocidade
        public float RampaQuebra = -20f, RampaVel = 39f;                      // trajetoria descendo forte acima de ~140 km/h
        public float NarizAguaArf = -12f, NarizAguaVel = 15f, NarizAguaFator = 0.06f;
        public float ChaoLimiar = 3.5f, ChaoFator = 2.6f, ChaoQuebra = 9.5f;  // descida nos esquis (m/s)
        public float QuinaLimiar = 12f, QuinaFator = 0.2f, QuinaAguaLimiar = 14f, QuinaAguaFator = 0.08f;
        public float NarizChaoLimiar = 6f, NarizChaoFator = 0.12f, NarizChaoQuebra = 28f;
        public float FrenteLimiar = 4f, FrenteFator = 0.22f, FrenteQuebra = 24f;  // objeto de frente (m/s contra a normal)
        public float CapotaInc = 75f;                                         // de lado na agua: virou
        public float RaioNariz = 0.8f;
        public Vector3 Nariz = new Vector3(0, 0.6f, 3.5f);

        /// <summary>Calibra a area das celulas para o aviao parado boiar com a origem na linha d'agua.</summary>
        public void Calibrar()
        {
            float vol = 0f;
            foreach (var c in Celulas) vol += c.w * Mathf.Clamp(-c.y, 0f, FundoMax);
            EscalaArea = vol > 1e-4f ? Massa / (RhoAgua * vol) : 1f;
        }
    }

    internal enum AviaoEvento : byte { Nenhum, ToqueAgua, ToqueChao, Batida, MotorPega, MotorMorre, EstolComeca, EstolAcaba, Engasgo, Pancada }

    /// <summary>
    /// Fisica do aviao anfibio (quem roda e o piloto; os outros so interpolam). Corpo rigido integrado a mao, com
    /// sub-passos: sustentacao com estol (curva que despenca depois do angulo critico, asa caindo), arrasto, momentos de
    /// estabilidade e comando (eficacia cresce com a velocidade e com o sopro da helice na cauda), motor com inercia de
    /// rotacao e partida engasgando, flutuacao por celulas do casco (com ondas), planeio e "corcova" de arrasto da agua,
    /// esquis com atrito pequeno para a frente e grande de lado, e batidas (pouso duro, quina no chao, parede).
    /// So matematica de Vector3/Mathf (sem chamadas nativas de Quaternion): roda tambem num teste fora do jogo.
    /// </summary>
    internal sealed class AviaoFisica
    {
        public readonly AviaoParams P;
        private readonly IAviaoMundo _mundo;

        // estado (pos = CG no mundo; rot = corpo -> mundo; w = velocidade angular no corpo, rad/s)
        public Vector3 Pos, Vel, W;
        public Quaternion Rot = Quaternion.identity;
        public float Rotacao;            // 0..1
        public bool Motor;
        public float Acelerador;         // alavanca 0..1
        public float Flap, FlapAlvo;     // 0..1
        public float Profundor, Aileron, Leme;   // comandos suavizados -1..1
        public float Tempo;

        // entradas (o piloto escreve)
        public float InArfagem, InRolagem, InGuinada;   // +1 = puxa (sobe), rola a direita, nariz a direita
        public bool InFreio;                           // garras de gelo nos esquis / ancora de lona na agua

        // saidas
        public float VelAr, Alfa, Beta, Altura, FracaoAgua, FracaoChao;
        public bool Estol, AvisoEstol, NaAgua, NoChao;
        public string MotivoBatida;
        public float Vida = 100f;        // casco: chega a 0 e quebra
        public string UltimaPancada;
        public float UltimoDano;
        public readonly List<(AviaoEvento ev, float forca)> Eventos = new List<(AviaoEvento, float)>();

        // janelas das pancadas: dentro de uma janela so cobra o que passar do maior dano ja cobrado nela
        private enum Tipo { Agua, Chao, Frente, Nariz, Quina0, Quina1, Quina2, Quina3, Quina4, Total }
        private readonly float[] _janela = new float[(int)Tipo.Total], _cobrado = new float[(int)Tipo.Total];
        private float _partida = -1f, _estolLado = 1f, _ruido;
        private bool _estavaAgua, _estavaChao, _estavaEstol;
        private readonly System.Random _rng = new System.Random(41);

        public AviaoFisica(AviaoParams p, IAviaoMundo mundo) { P = p; _mundo = mundo; }

        /// <summary>Origem do modelo (linha d'agua) a partir do CG.</summary>
        public Vector3 Origem => Pos + Rodar(Rot, new Vector3(0, -P.AlturaCG, 0));

        public void PorNaOrigem(Vector3 origem, Quaternion rot)
        {
            Rot = Norm(rot);
            Pos = origem + Rodar(Rot, new Vector3(0, P.AlturaCG, 0));
            Vel = Vector3.zero; W = Vector3.zero;
            Profundor = Aileron = Leme = 0f;
            _estavaAgua = _estavaChao = true;
        }

        // ------------------------------------------------------------------ passo

        public void Passo(float dt, int sub = 4)
        {
            Eventos.Clear();
            MotivoBatida = null;
            float h = dt / sub;
            for (int i = 0; i < sub && MotivoBatida == null; i++) Sub(h);
        }

        private void Sub(float h)
        {
            Tempo += h;
            for (int i = 0; i < _janela.Length; i++) _janela[i] = Mathf.Max(0f, _janela[i] - h);
            Vida = Mathf.Min(P.VidaMax, Vida + P.VidaVolta * h);
            Comandos(h);
            MotorPasso(h);

            Vector3 F = new Vector3(0, -9.81f * P.Massa, 0);   // mundo
            Vector3 T = Vector3.zero;                          // corpo
            Vector3 vb = Desrodar(Rot, Vel);

            Aero(vb, ref F, ref T);
            Tracao(vb, ref F, ref T);
            Agua(h, ref F, ref T);
            Esquis(ref F, ref T);
            if (MotivoBatida != null) return;

            // translacao
            Vel += F / P.Massa * h;
            // rotacao: I dw/dt = T - w x (I w)
            var Iw = Vector3.Scale(P.Inercia, W);
            var dw = T - Vector3.Cross(W, Iw);
            W += new Vector3(dw.x / P.Inercia.x, dw.y / P.Inercia.y, dw.z / P.Inercia.z) * h;
            W = Vector3.ClampMagnitude(W, 6f);
            Pos += Vel * h;
            Rot = Norm(Mul(Rot, Pequena(W * h)));

            Paredes(h);
            Altura = Pos.y - P.AlturaCG - _mundo.Agua(Pos);
            Transicoes();
        }

        private void Comandos(float h)
        {
            Profundor = Mathf.MoveTowards(Profundor, Mathf.Clamp(InArfagem, -1f, 1f), 3.2f * h);
            Aileron = Mathf.MoveTowards(Aileron, Mathf.Clamp(InRolagem, -1f, 1f), 4f * h);
            Leme = Mathf.MoveTowards(Leme, Mathf.Clamp(InGuinada, -1f, 1f), 3.2f * h);
            Flap = Mathf.MoveTowards(Flap, Mathf.Clamp01(FlapAlvo), 0.45f * h);
        }

        private void MotorPasso(float h)
        {
            if (!Motor && Acelerador > 0.05f && _partida < 0f)
            {
                _partida = 0f;   // girando a manivela
                Eventos.Add((AviaoEvento.Engasgo, 0f));
            }
            if (_partida >= 0f && !Motor)
            {
                _partida += h;
                // tosse: a rotacao sobe e cai antes de pegar
                Rotacao = 0.18f * Mathf.Abs(Mathf.Sin(_partida * 9f)) * Mathf.Clamp01(_partida / P.TempoPartida);
                if (_partida >= P.TempoPartida)
                {
                    Motor = true; _partida = -1f;
                    Eventos.Add((AviaoEvento.MotorPega, 0f));
                }
                if (Acelerador <= 0.01f && _partida > 0.3f) { _partida = -1f; }
                return;
            }
            float alvo = Motor ? Mathf.Lerp(P.Marcha, 1f, Acelerador) : 0f;
            // acima do teto o motor engasga de frio
            if (Motor && Altura > P.Teto) alvo *= Mathf.Clamp01(1f - (Altura - P.Teto) / P.TetoFaixa) * (0.75f + 0.25f * Mathf.Sin(Tempo * 23f));
            Rotacao = Mathf.MoveTowards(Rotacao, alvo, h / P.TempoRotacao);
        }

        /// <summary>Desliga o motor (sair do aviao, batida).</summary>
        public void Desligar()
        {
            if (Motor) Eventos.Add((AviaoEvento.MotorMorre, 0f));
            Motor = false; _partida = -1f; Acelerador = 0f;
        }

        // ------------------------------------------------------------------ ar

        private void Aero(Vector3 vb, ref Vector3 F, ref Vector3 T)
        {
            var vento = Desrodar(Rot, _mundo.Vento(Pos, Tempo));
            var va = vb - vento;                     // velocidade do aviao em relacao ao ar (corpo)
            float V = va.magnitude;
            VelAr = V;
            Alfa = Mathf.Atan2(-va.y, Mathf.Max(0.1f, va.z));
            Beta = Mathf.Atan2(va.x, Mathf.Max(0.1f, Mathf.Abs(va.z)));
            if (V < 0.5f) { Estol = false; AvisoEstol = false; return; }

            float q = 0.5f * P.Rho * V * V;
            float qs = q * P.Area;
            float alfaS = P.AlfaEstol - P.FlapEstol * Flap;
            float cl = Sustentacao(Alfa, alfaS, out bool estol);
            Estol = estol && V > 6f;
            AvisoEstol = V > 6f && (Alfa > alfaS - 3f * Mathf.Deg2Rad || Alfa < P.AlfaEstolNeg + 2f * Mathf.Deg2Rad) && !NoChao && FracaoAgua < 0.05f;
            float sa = Mathf.Sin(Alfa);
            float cd = P.CD0 + P.KInduzido * cl * cl + P.FlapCD * Flap + 1.2f * sa * sa;

            var dir = va / V;
            var liftDir = Vector3.Cross(dir, Vector3.right);
            float ln = liftDir.magnitude;
            liftDir = ln > 1e-4f ? liftDir / ln : Vector3.up;
            var fb = liftDir * (qs * cl) - dir * (qs * cd) + Vector3.right * (qs * P.CYb * Beta);
            F += Rodar(Rot, fb);

            // momentos (coeficientes padrao: Cm+ = nariz sobe, Cn+ = nariz a direita, Cl+ = asa direita desce)
            float vv = Mathf.Max(V, 8f);
            float pRol = -W.z, qArf = -W.x, rGui = W.y;
            // a cauda tambem sente o sopro da helice (taxiar e decolar com leme e profundor)
            float sopro = P.SoproCauda * Rotacao;
            float qCauda = 0.5f * P.Rho * (V * V + sopro * sopro) * P.Area;
            float cm = P.Cm0 + P.Cma * Mathf.Clamp(Alfa, -0.6f, 0.6f) + P.Cmq * qArf * P.Corda / (2f * vv) + P.FlapCm * Flap;
            float momArf = qs * P.Corda * cm + qCauda * P.Corda * P.CmProfundor * Profundor;
            float cn = P.Cnb * Beta + P.Cnr * rGui * P.Envergadura / (2f * vv) + P.CnAileron * Aileron;
            float momGui = qs * P.Envergadura * cn + qCauda * P.Envergadura * P.CnLeme * Leme;
            float cl2 = P.Clb * Beta + P.Clp * pRol * P.Envergadura / (2f * vv) + P.Clr * rGui * P.Envergadura / (2f * vv) + P.ClAileron * Aileron;
            if (Estol)
            {
                // uma asa estola antes da outra: o aviao cai para um lado
                _ruido += (float)(_rng.NextDouble() - 0.5) * 0.2f;
                _ruido = Mathf.Clamp(_ruido * 0.995f, -1f, 1f);
                float fundo = Mathf.Clamp01((Mathf.Abs(Alfa) - alfaS) / (8f * Mathf.Deg2Rad) + 0.3f);
                cl2 += P.EstolSacode * fundo * (_estolLado + 0.6f * _ruido);
            }
            float momRol = qs * P.Envergadura * cl2;
            T += new Vector3(-momArf, momGui, -momRol);
        }

        /// <summary>CL: reta ate o estol, despenca uns 35% em ~6 graus e segue como placa plana (sen 2a).</summary>
        private float Sustentacao(float a, float alfaS, out bool estol)
        {
            float cl0 = P.CL0 + P.FlapCL * Flap;
            float placa = 1.15f * Mathf.Sin(2f * a);
            estol = false;
            if (a > alfaS)
            {
                estol = true;
                float clMax = cl0 + P.CLa * alfaS;
                float t = Mathf.Clamp01((a - alfaS) / (6f * Mathf.Deg2Rad));
                float baixo = Mathf.Lerp(clMax, clMax * 0.62f, t);
                return a < alfaS + 20f * Mathf.Deg2Rad ? Mathf.Max(baixo, placa * 0.9f) : placa;
            }
            if (a < P.AlfaEstolNeg)
            {
                estol = true;
                float clMin = cl0 + P.CLa * P.AlfaEstolNeg;
                float t = Mathf.Clamp01((P.AlfaEstolNeg - a) / (6f * Mathf.Deg2Rad));
                return Mathf.Min(Mathf.Lerp(clMin, clMin * 0.6f, t), placa * 0.9f);
            }
            return cl0 + P.CLa * a;
        }

        private void Tracao(Vector3 vb, ref Vector3 F, ref Vector3 T)
        {
            if (Rotacao <= 0.001f) return;
            float util = Mathf.Clamp01((Rotacao - 0.08f) / 0.92f);
            float tr = P.TracaoParada * util * Mathf.Clamp01(1f - Mathf.Max(0f, vb.z) / P.VelHelice);
            F += Rodar(Rot, new Vector3(0, 0, tr));
            // linha de tracao alta: acelerar abaixa o nariz (atenuado) + fator P puxando para a esquerda
            var braco = P.Helice - new Vector3(0, P.AlturaCG, 0);
            var mom = Vector3.Cross(braco, new Vector3(0, 0, tr)) * P.BracoTracao;
            float fatorP = -P.FatorP * Rotacao * Mathf.Clamp01(1f - Mathf.Abs(vb.z) / 30f) * 0.5f * P.Rho * 400f * P.Area * P.Envergadura;
            T += mom + new Vector3(0, fatorP, 0);
        }

        // ------------------------------------------------------------------ agua

        private void Agua(float h, ref Vector3 F, ref Vector3 T)
        {
            float fbTot = 0f;
            int molhadas = 0;
            var origem = Origem;
            Vector3 frente = Rodar(Rot, Vector3.forward), lado = Rodar(Rot, Vector3.right);
            float vFrente = Vector3.Dot(Vel, frente);
            float planeio = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(5f, 16f, Mathf.Abs(vFrente)));
            float cel = P.Celulas.Count > 0 ? 1f / P.Celulas.Count : 0f;
            foreach (var c in P.Celulas)
            {
                var local = new Vector3(c.x, c.y, c.z);
                var pt = origem + Rodar(Rot, local);
                float fundo = _mundo.Agua(pt) - pt.y;
                if (fundo <= 0f) continue;
                molhadas++;
                float d = Mathf.Min(fundo, P.FundoMax);
                float area = c.w * P.EscalaArea;
                float fb = P.RhoAgua * 9.81f * area * d;
                fbTot += fb;
                var r = pt - Pos;
                var vPt = Vel + Rodar(Rot, Vector3.Cross(W, Desrodar(Rot, r)));
                // empuxo + amortecimento vertical + sustentacao do planeio
                float amort = 2f * P.AmortAgua * Mathf.Sqrt(P.RhoAgua * 9.81f * area * P.Massa * cel);
                var f = Vector3.up * (fb * (1f + P.Planeio * planeio) - amort * vPt.y);
                // arrasto: corcova (~8 m/s) e depois o casco "sai na rampa"; de lado a quilha segura
                float vf = Vector3.Dot(vPt, frente), vl = Vector3.Dot(vPt, lado);
                float corcova = 0.04f + 0.17f * Mathf.Exp(-Sq((Mathf.Abs(vf) - 8f) / 5f)) + 0.0002f * vf * vf;
                float arrF = (fb * corcova * (float)Math.Tanh(vf / 1.5f) + fb * 0.03f * Mathf.Clamp(vf, -2f, 2f)) * (InFreio ? 2f : 1f);
                float arrL = fb * (0.25f * (float)Math.Tanh(vl / 0.4f) + 0.05f * vl * Mathf.Abs(vl));
                f += -frente * arrF - lado * arrL;
                F += f;
                T += Desrodar(Rot, Vector3.Cross(r, f));
            }
            FracaoAgua = Mathf.Clamp01(fbTot / (P.Massa * 9.81f));
            NaAgua = molhadas > 0;
            if (NaAgua)
            {
                // leme d'agua e amortecimento de giro (o casco nao roda como piao)
                float vel = Mathf.Abs(vFrente);
                T += new Vector3(0, P.LemeAgua * Leme * FracaoAgua * Mathf.Clamp(vel / 4f, 0.35f, 1f), 0);
                T += new Vector3(-W.x * P.GiroAgua * 1.5f, -W.y * P.GiroAgua, -W.z * P.GiroAgua) * FracaoAgua;
            }
        }

        // ------------------------------------------------------------------ esquis

        private void Esquis(ref Vector3 F, ref Vector3 T)
        {
            var origem = Origem;
            int tocando = 0;
            float nTot = 0f;
            Vector3 frente = Rodar(Rot, Vector3.forward);
            float impacto = 0f;
            foreach (var a in P.Apoios)
            {
                var pt = origem + Rodar(Rot, a);
                if (!_mundo.Chao(pt, out float hc, out Vector3 n)) continue;
                if (hc < _mundo.Agua(pt) - 0.05f) continue;   // chao no fundo do mar: quem segura e a agua
                float pen = hc - pt.y;
                if (pen <= 0f) continue;
                var r = pt - Pos;
                var vPt = Vel + Rodar(Rot, Vector3.Cross(W, Desrodar(Rot, r)));
                float vn = Vector3.Dot(vPt, n);
                impacto = Mathf.Max(impacto, -vn);
                if (!_estavaChao && vn < -0.3f) Eventos.Add((AviaoEvento.ToqueChao, Mathf.Max(-vn, 1f)));
                float N = Mathf.Max(0f, P.Mola * Mathf.Min(pen, 0.5f) - P.Amort * vn);
                tocando++;
                nTot += N;
                var vt = vPt - n * vn;
                var fr = Vector3.ProjectOnPlane(frente, n).normalized;
                var la = Vector3.Cross(n, fr);
                float vf = Vector3.Dot(vt, fr), vl = Vector3.Dot(vt, la);
                var f = n * N - fr * (P.AtritoFrente * (InFreio ? P.Freio : 1f) * N * (float)Math.Tanh(vf / 0.3f)) - la * (P.AtritoLado * N * (float)Math.Tanh(vl / 0.3f));
                F += f;
                T += Desrodar(Rot, Vector3.Cross(r, f));
            }
            // pouso duro: os esquis de tabua envergam e o trem de osso range; so racha numa descida muito forte
            if (impacto > P.ChaoQuebra) { Bater("pouso_duro", impacto); return; }
            if (impacto > P.ChaoLimiar) Dano(Tipo.Chao, "pouso_duro", P.ChaoFator * Sq(impacto - P.ChaoLimiar), impacto);
            FracaoChao = Mathf.Clamp01(nTot / (P.Massa * 9.81f));
            NoChao = tocando > 0;
            if (NoChao)
            {
                // patim de cauda que vira com o leme + giro amortecido no chao
                T += new Vector3(0, P.LemeChao * Leme * FracaoChao - W.y * 1500f * FracaoChao, 0);
            }
        }

        // ------------------------------------------------------------------ batidas

        private void Paredes(float h)
        {
            float v = Vel.magnitude;
            var origem = Origem;
            // quinas (0 nariz, 1-2 pontas de asa, 3 cauda, 4 helice) no chao ou na agua: raspar range e freia,
            // so a frente batendo forte no chao quebra de uma vez
            for (int i = 0; i < P.Quinas.Count && i < 5; i++)
            {
                var pt = origem + Rodar(Rot, P.Quinas[i]);
                var r = pt - Pos;
                var vPt = Vel + Rodar(Rot, Vector3.Cross(W, Desrodar(Rot, r)));
                float vq = vPt.magnitude;
                if (_mundo.Chao(pt, out float hc, out var nc) && hc > pt.y && hc > _mundo.Agua(pt) - 0.05f)
                {
                    if (i == 0)
                    {
                        if (vq > P.NarizChaoQuebra) { Bater("quina_chao", v); return; }
                        if (vq > P.NarizChaoLimiar) Dano(Tipo.Nariz, "quina_chao", P.NarizChaoFator * Sq(vq - P.NarizChaoLimiar), v);
                    }
                    else if (vq > P.QuinaLimiar) Dano(Tipo.Quina0 + i, "quina_chao", P.QuinaFator * Sq(vq - P.QuinaLimiar), v);
                    if (MotivoBatida != null) return;
                    // a quina apoia no chao (mola dura) e arrasta com atrito alto: nao atravessa a neve
                    float pen = Mathf.Min(hc - pt.y, 0.5f);
                    float vn = Vector3.Dot(vPt, nc);
                    float N = Mathf.Max(0f, P.Mola * pen - P.Amort * vn);
                    var vt = vPt - nc * vn;
                    float vtm = vt.magnitude;
                    var f = nc * N - (vtm > 1e-3f ? vt / vtm : Vector3.zero) * (0.6f * N * (float)Math.Tanh(vtm / 0.5f));
                    Vel += f / P.Massa * h;
                    var dw = Vector3.Cross(Desrodar(Rot, r), Desrodar(Rot, f));
                    W += new Vector3(dw.x / P.Inercia.x, dw.y / P.Inercia.y, dw.z / P.Inercia.z) * h;
                    continue;
                }
                if (i != 0 && _mundo.Agua(pt) > pt.y + 0.15f && vq > P.QuinaAguaLimiar)
                {
                    Dano(Tipo.Quina0 + i, "quina_agua", P.QuinaAguaFator * Sq(vq - P.QuinaAguaLimiar), v);
                    if (MotivoBatida != null) return;
                }
            }
            // objeto na frente (penhasco, iceberg, casa, barco): devagar quica e range; so de frente e forte quebra
            if (v > 2f)
            {
                var nariz = origem + Rodar(Rot, P.Nariz);
                var passo = Vel * h * 1.5f + Vel.normalized * 0.4f;
                if (_mundo.Obstaculo(nariz - Vel.normalized * 0.4f, nariz + passo, P.RaioNariz, out var n))
                {
                    float vn = -Vector3.Dot(Vel, n);
                    if (vn > P.FrenteQuebra) { Bater("parede", v); return; }
                    if (vn > 0f)
                    {
                        if (vn > P.FrenteLimiar) Dano(Tipo.Frente, "parede", P.FrenteFator * Sq(vn - P.FrenteLimiar), v);
                        if (MotivoBatida != null) return;
                        // quica para tras (pouco) e perde a velocidade de lado; a pancada torce o nariz
                        var tang = Vel + n * vn;
                        Vel = tang * 0.6f + n * (vn * 0.3f);
                        W = W * 0.5f + new Vector3(0f, (_rng.NextDouble() < 0.5 ? -1f : 1f) * 0.04f * vn, 0f);
                    }
                }
            }
        }

        /// <summary>Pancada que nao quebra na hora: tira vida do casco (dentro da janela so a diferenca).</summary>
        private void Dano(Tipo tipo, string motivo, float dano, float forca)
        {
            int k = (int)tipo;
            float cobrar = dano;
            if (_janela[k] > 0f) cobrar = dano - _cobrado[k];
            if (cobrar <= 0.5f) return;
            _cobrado[k] = dano;
            _janela[k] = 0.5f;
            Vida -= cobrar;
            UltimaPancada = motivo;
            UltimoDano = cobrar;
            Eventos.Add((AviaoEvento.Pancada, cobrar));
            if (Vida <= 0f) { Vida = 0f; Bater(motivo, forca); }
        }

        private void Bater(string motivo, float forca)
        {
            if (MotivoBatida != null) return;
            MotivoBatida = motivo;
            Vida = 0f;
            Eventos.Add((AviaoEvento.Batida, forca));
        }

        private void Transicoes()
        {
            if (NaAgua) Agua_Pancadas(!_estavaAgua);
            if (Estol && !_estavaEstol)
            {
                _estolLado = _rng.NextDouble() < 0.5 ? -1f : 1f;
                Eventos.Add((AviaoEvento.EstolComeca, VelAr));
            }
            if (!Estol && _estavaEstol) Eventos.Add((AviaoEvento.EstolAcaba, 0f));
            _estavaAgua = NaAgua;
            _estavaChao = NoChao;
            _estavaEstol = Estol;
        }

        /// <summary>
        /// Agua: e uma baleeira, o casco e as boias aguentam pouso duro, quique e entrada torta (range, tranco, perde
        /// velocidade). Quebra de uma vez so com descida muito forte, nariz enfiado rapido, mergulho acima de ~140 km/h
        /// ou virando de lado.
        /// </summary>
        private void Agua_Pancadas(bool tocou)
        {
            if (MotivoBatida != null) return;
            float V = Vel.magnitude, arf = Arfagem();
            if (Mathf.Abs(Inclinacao()) > P.CapotaInc && FracaoAgua > 0.2f) { Bater("capotou", V); return; }
            if (tocou)
            {
                float vDesce = -Vel.y;
                float rampa = V > 0.5f ? Mathf.Asin(Mathf.Clamp(Vel.y / V, -1f, 1f)) * Mathf.Rad2Deg : 0f;
                Eventos.Add((AviaoEvento.ToqueAgua, V));
                if (vDesce > P.AguaQuebra || (arf < P.MergulhoArf && V > P.MergulhoVel) || (rampa < P.RampaQuebra && V > P.RampaVel))
                { Bater("capotou", V); return; }
                float dano = vDesce > P.AguaLimiar ? P.AguaFator * Sq(vDesce - P.AguaLimiar) : 0f;
                if (V > P.AguaRapida) dano += P.AguaRapidaFator * Sq(V - P.AguaRapida) * (1f + Mathf.Max(0f, -rampa - 5f) / 5f);
                if (dano > 0f) Dano(Tipo.Agua, "capotou", dano, V);
                if (MotivoBatida != null) return;
                // tranco: o casco bate e segura (perde um pouco da velocidade para a frente)
                if (vDesce > 2.5f)
                {
                    float perde = Mathf.Clamp01(0.03f * vDesce);
                    Vel = new Vector3(Vel.x * (1f - perde), Vel.y, Vel.z * (1f - perde));
                }
                return;
            }
            // ja na agua: nariz cavando rapido (porpoise forte) machuca; mergulho de nariz quebra
            if (arf < P.MergulhoArf && V > P.MergulhoVel) { Bater("capotou", V); return; }
            if (arf < P.NarizAguaArf && V > P.NarizAguaVel)
                Dano(Tipo.Agua, "capotou", P.NarizAguaFator * (P.NarizAguaArf - arf) * (V - P.NarizAguaVel), V);
        }

        /// <summary>Arfagem do nariz em graus (+ = nariz para cima).</summary>
        public float Arfagem()
        {
            var f = Rodar(Rot, Vector3.forward);
            return Mathf.Asin(Mathf.Clamp(f.y, -1f, 1f)) * Mathf.Rad2Deg;
        }

        /// <summary>Inclinacao das asas em graus (+ = asa direita para baixo).</summary>
        public float Inclinacao()
        {
            var r = Rodar(Rot, Vector3.right);
            return -Mathf.Asin(Mathf.Clamp(r.y, -1f, 1f)) * Mathf.Rad2Deg;
        }

        public float Rumo()
        {
            var f = Rodar(Rot, Vector3.forward);
            return Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
        }

        // ------------------------------------------------------------------ quaternions sem chamada nativa

        private static float Sq(float x) => x * x;

        internal static Quaternion Mul(Quaternion a, Quaternion b) => new Quaternion(
            a.w * b.x + a.x * b.w + a.y * b.z - a.z * b.y,
            a.w * b.y + a.y * b.w + a.z * b.x - a.x * b.z,
            a.w * b.z + a.z * b.w + a.x * b.y - a.y * b.x,
            a.w * b.w - a.x * b.x - a.y * b.y - a.z * b.z);

        internal static Quaternion Conj(Quaternion q) => new Quaternion(-q.x, -q.y, -q.z, q.w);

        internal static Quaternion Norm(Quaternion q)
        {
            float m = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
            return m < 1e-8f ? new Quaternion(0, 0, 0, 1) : new Quaternion(q.x / m, q.y / m, q.z / m, q.w / m);
        }

        internal static Vector3 Rodar(Quaternion q, Vector3 v)
        {
            var u = new Vector3(q.x, q.y, q.z);
            var t = 2f * Vector3.Cross(u, v);
            return v + q.w * t + Vector3.Cross(u, t);
        }

        internal static Vector3 Desrodar(Quaternion q, Vector3 v) => Rodar(Conj(q), v);

        /// <summary>Rotacao pequena a partir de um vetor eixo*angulo (rad).</summary>
        internal static Quaternion Pequena(Vector3 e)
        {
            float a = e.magnitude;
            if (a < 1e-9f) return new Quaternion(0, 0, 0, 1);
            float s = Mathf.Sin(a * 0.5f) / a;
            return new Quaternion(e.x * s, e.y * s, e.z * s, Mathf.Cos(a * 0.5f));
        }

        internal static Quaternion EixoAngulo(Vector3 eixo, float graus) => Pequena(eixo.normalized * graus * Mathf.Deg2Rad);

        /// <summary>So guinada (rumo em graus, horario visto de cima como o Unity).</summary>
        internal static Quaternion Guinada(float graus) => EixoAngulo(Vector3.up, graus);
    }
}
