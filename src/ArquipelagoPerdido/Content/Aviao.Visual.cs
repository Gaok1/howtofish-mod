using System.Collections.Generic;
using ArquipelagoPerdido.Util;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>Pecas que mexem, sons, respingos e o painel de texto do aviao (em todas as maquinas).</summary>
    internal sealed partial class Aviao
    {
        private float _helice, _bussola, _sinoT, _proxSino, _proxRespingo, _proxFumaca, _proxRange;
        private Vector2 _amuleto, _amuletoV;
        private Vector3 _velAnt;
        private float _bolinha;

        // ------------------------------------------------------------------ pecas

        private void Animar()
        {
            var m = Modelo;
            if (m == null) return;
            float dt = Time.deltaTime;
            // helice: marcha lenta ~6 voltas/s, cheia ~25 (o olho ve o efeito estroboscopico, como de verdade)
            _helice = (_helice + Rotacao * 9000f * dt) % 360f;
            m.Girar("helice", _helice);
            m.Girar("aileron_r", Ail * 22f);
            m.Girar("aileron_l", -Ail * 22f);
            m.Girar("flap_l", -FlapV * 35f);
            m.Girar("flap_r", -FlapV * 35f);
            m.Girar("profundor", Prof * 25f);
            m.Girar("leme", -LemeV * 25f);
            m.Girar("manche", -Prof * 15f, -Ail * 15f);
            m.Girar("acelerador", Acel * 50f);
            m.Girar("alavanca_flap", FlapV * 40f);
            m.Girar("pedal_r", LemeV * 15f);
            m.Girar("pedal_l", -LemeV * 15f);
            // velocimetro: 0 a 200 km/h em 300 graus; altimetro: uma volta a cada 100 m
            m.Girar("ponteiro_vel", Mathf.Clamp(VelAr * 3.6f / 200f, 0f, 1f) * 300f);
            m.Girar("ponteiro_alt", Mathf.Repeat(Mathf.Max(0f, Alt), 100f) / 100f * 360f);
            // bussola: o peixinho aponta sempre para o norte (+Z do mundo)
            var f = transform.forward;
            float rumo = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
            _bussola = Mathf.LerpAngle(_bussola, -rumo, 1f - Mathf.Exp(-4f * dt));
            m.Girar("bussola", _bussola);

            // forca especifica no corpo (sem a gravidade): bolinha do inclinometro e amuleto pendurado
            var vel = (VisPos - _visAntPos) / Mathf.Max(dt, 1e-3f);
            _visAntPos = VisPos;
            var acc = (vel - _velAnt) / Mathf.Max(dt, 1e-3f);
            _velAnt = vel;
            acc = Vector3.ClampMagnitude(acc, 40f);
            var fe = transform.InverseTransformDirection(acc - Physics.gravity);
            float alvo = Mathf.Clamp(-fe.x / 9.81f * 0.08f, -0.05f, 0.05f);
            _bolinha = Mathf.Lerp(_bolinha, alvo, 1f - Mathf.Exp(-5f * dt));
            m.Deslizar("bolinha", new Vector3(_bolinha, 0f, 0f));
            // pendulo: mola na direcao da forca especifica
            var alvoA = new Vector2(Mathf.Atan2(fe.z, Mathf.Max(fe.y, 1f)), Mathf.Atan2(-fe.x, Mathf.Max(fe.y, 1f))) * Mathf.Rad2Deg;
            alvoA = Vector2.ClampMagnitude(alvoA, 35f);
            _amuletoV += ((alvoA - _amuleto) * 30f - _amuletoV * 2.2f) * dt;
            _amuleto += _amuletoV * dt;
            m.Girar("amuleto", _amuleto.x, _amuleto.y);
            // sino do estol: chacoalha quando a asa esta perto de estolar
            _sinoT += dt;
            m.Girar("sino", Aviso ? Mathf.Sin(_sinoT * 32f) * 22f : Mathf.Sin(_sinoT * 3f) * 1.5f);
        }

        private Vector3 _visAntPos;

        // ------------------------------------------------------------------ sons

        private AudioSource _somMotor, _somMotorCheio, _somVento, _somAgua, _somEsqui;

        private AudioSource Laco(string nome, float min, float max)
        {
            var clip = ModSounds.Get(nome);
            if (!clip) return null;
            var go = new GameObject("som_" + nome);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = Modelo.Marca("piv_helice", new Vector3(0, 2.4f, 0.5f));
            var s = go.AddComponent<AudioSource>();
            s.clip = clip;
            s.loop = true;
            s.playOnAwake = false;
            s.volume = 0f;
            s.spatialBlend = 1f;
            s.rolloffMode = AudioRolloffMode.Linear;
            s.minDistance = min;
            s.maxDistance = max;
            s.dopplerLevel = 0.3f;
            s.outputAudioMixerGroup = ModSounds.FxGroup();
            return s;
        }

        private void CriarSons()
        {
            _somMotor = Laco("aviao_motor_lenta", 8f, 220f);
            _somMotorCheio = Laco("aviao_motor_cheio", 10f, 320f);
            _somVento = Laco("aviao_vento", 3f, 60f);
            _somAgua = Laco("aviao_taxi_agua", 4f, 60f);
            _somEsqui = Laco("aviao_esqui", 4f, 50f);
        }

        private static void Tocar(AudioSource s, float vol, float pitch)
        {
            if (!s) return;
            s.volume = Mathf.MoveTowards(s.volume, vol, Time.deltaTime * 2.5f);
            s.pitch = pitch;
            if (s.volume > 0.001f && !s.isPlaying) s.Play();
            else if (s.volume <= 0.001f && s.isPlaying) s.Stop();
        }

        private void AtualizarSons()
        {
            float r = Rotacao;
            // lenta e cheia se cruzam conforme a rotacao; o pitch sobe com ela
            float cheio = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.25f, 0.75f, r));
            Tocar(_somMotor, r > 0.02f ? 0.75f * (1f - cheio) + 0.15f : 0f, 0.75f + r * 0.6f);
            Tocar(_somMotorCheio, r > 0.02f ? 0.85f * cheio : 0f, 0.8f + r * 0.4f);
            bool dentro = AviaoPiloto.Lugar >= 0;
            float ar = Mathf.InverseLerp(12f, 55f, VelAr);
            Tocar(_somVento, ar * (dentro ? 0.8f : 0.35f), 0.8f + ar * 0.5f);
            Tocar(_somAgua, NaAgua ? Mathf.InverseLerp(0.5f, 12f, Vel) * 0.8f : 0f, 0.8f + Mathf.InverseLerp(0f, 20f, Vel) * 0.5f);
            Tocar(_somEsqui, NoChao && !NaAgua ? Mathf.InverseLerp(0.5f, 15f, Vel) * 0.8f : 0f, 0.9f + Mathf.InverseLerp(0f, 20f, Vel) * 0.3f);

            if (Aviso && Time.time >= _proxSino)
            {
                _proxSino = Time.time + 0.55f;
                ModSounds.PlayAt("aviao_estol", transform.position + transform.up * 1.4f, dentro ? 0.9f : 0.5f, AudioDistance.Short);
            }
            // respingo na proa taxiando rapido
            if (NaAgua && Vel > 6f && Time.time >= _proxRespingo)
            {
                _proxRespingo = Time.time + Mathf.Lerp(0.35f, 0.12f, Mathf.InverseLerp(6f, 22f, Vel));
                foreach (var lado in new[] { "respingo_l", "respingo_r" })
                {
                    var p = transform.TransformPoint(Modelo.Marca(lado, new Vector3(lado.EndsWith("l") ? -0.8f : 0.8f, 0f, 2.2f)));
                    p.y = WaterManager.GetWaterHeight(p);
                    ParticleManager.Play("WaterSplash", p);
                }
            }
            // fumacinha do escapamento
            if (Motor && Time.time >= _proxFumaca)
            {
                _proxFumaca = Time.time + Mathf.Lerp(0.9f, 0.25f, r);
                if (Modelo.Tem("escape")) ParticleManager.Play("Smoke", transform.TransformPoint(Modelo.Marca("escape", Vector3.zero)));
            }
            // estrutura rangendo em manobra forte ou no estol
            if ((Estol || Mathf.Abs(Ail) > 0.9f && VelAr > 40f) && Time.time >= _proxRange)
            {
                _proxRange = Time.time + Random.Range(1.2f, 2.6f);
                ModSounds.PlayAt(Estol ? "aviao_tremor" : "aviao_range", transform.position + transform.up, 0.7f, AudioDistance.Short);
            }
        }

        /// <summary>Sons dos eventos da fisica (so na maquina do piloto; os outros ouvem pelos lacos e pelos toques).</summary>
        internal void Sons(List<(AviaoEvento ev, float forca)> eventos)
        {
            foreach (var (ev, forca) in eventos)
            {
                var pos = transform.position;
                switch (ev)
                {
                    case AviaoEvento.Engasgo: ModSounds.PlayAt("aviao_motor_partida", pos + transform.up * 2f, 1f, AudioDistance.Long); break;
                    case AviaoEvento.MotorMorre: ModSounds.PlayAt("aviao_motor_corta", pos + transform.up * 2f, 0.9f); break;
                    case AviaoEvento.ToqueAgua:
                        ModSounds.PlayAt("aviao_pouso_agua", pos, Mathf.Clamp(forca / 15f, 0.4f, 1f));
                        ParticleManager.Play("WaterSplash", new Vector3(pos.x, WaterManager.GetWaterHeight(pos), pos.z));
                        break;
                    case AviaoEvento.ToqueChao: ModSounds.PlayAt("aviao_pouso_terra", pos, Mathf.Clamp(forca / 4f, 0.4f, 1f)); break;
                    case AviaoEvento.EstolComeca: AviaoPiloto.Tremer(0.6f); ApertoAte = Time.time + 1.2f; break;
                    case AviaoEvento.Pancada:
                        // casco rangendo e tranco (nao quebrou)
                        ModSounds.PlayAt("aviao_range", pos + transform.up, Mathf.Clamp(0.45f + forca / 40f, 0.45f, 1f), AudioDistance.Medium);
                        if (forca > 12f) ModSounds.PlayAt("aviao_tremor", pos, Mathf.Clamp(forca / 60f, 0.3f, 0.9f), AudioDistance.Medium);
                        AviaoPiloto.Tremer(Mathf.Clamp(0.25f + forca / 35f, 0.25f, 1.2f));
                        _pancadaAte = Time.time + 3f;
                        ApertoAte = Time.time + Mathf.Clamp(0.5f + forca / 30f, 0.5f, 1.6f);
                        break;
                }
            }
        }

        /// <summary>Ate quando as maos apertam os comandos (tranco, estol, batida): para a mistura das maos.</summary>
        internal float ApertoAte;

        private void BatidaFx(Vector3 onde)
        {
            ApertoAte = Time.time + 1.5f;
            ModSounds.PlayAt("aviao_batida", onde, 1f, AudioDistance.Long);
            ParticleManager.Play("Smoke", onde + Vector3.up);
            if (WaterManager.GetWaterHeight(onde) > onde.y - 1f) ParticleManager.Play("WaterSplash", onde);
            AviaoPiloto.Tremer(1.5f);
        }

        // ------------------------------------------------------------------ painel de texto

        private GUIStyle _estilo, _estiloAviso;

        private float _pancadaAte;

        private void OnGUI()
        {
            if (AviaoPiloto.Lugar < 0 || !Player.LocalPlayer) return;
            if (_estilo == null)
            {
                _estilo = new GUIStyle(GUI.skin.box) { fontSize = Mathf.RoundToInt(Screen.height / 52f), alignment = TextAnchor.MiddleCenter, richText = true };
                _estilo.normal.textColor = new Color(0.93f, 0.97f, 1f);
                _estiloAviso = new GUIStyle(_estilo) { fontSize = Mathf.RoundToInt(Screen.height / 30f) };
                _estiloAviso.normal.textColor = new Color(1f, 0.35f, 0.3f);
            }
            bool pt = ModText.IsPortuguese;
            string flaps = FlapV < 0.25f ? "0" : FlapV < 0.75f ? "1/2" : (pt ? "todo" : "full");
            string linha = (pt ? "VEL " : "SPD ") + Mathf.RoundToInt(VelAr * 3.6f) + " km/h   ALT " + Mathf.RoundToInt(Mathf.Max(0f, Alt)) + " m   "
                + (pt ? "MOTOR " : "THROTTLE ") + Mathf.RoundToInt(Acel * 100f) + "%" + (Motor ? "" : (pt ? " (desligado)" : " (off)")) + "   FLAPS " + flaps;
            // casco: so aparece depois de uma pancada (ou enquanto estiver machucado)
            if (Casco < 99.5f || Time.time < _pancadaAte)
            {
                int c = Mathf.RoundToInt(Casco);
                string cor = c > 60 ? "#e8f4ff" : c > 30 ? "#ffd166" : "#ff5a4f";
                linha += $"   <color={cor}>" + (pt ? "CASCO " : "HULL ") + c + "%</color>";
            }
            float w = Screen.width * (Casco < 99.5f || Time.time < _pancadaAte ? 0.6f : 0.5f), h = Screen.height / 22f;
            GUI.Box(new Rect((Screen.width - w) / 2f, Screen.height - h * 1.6f, w, h), linha, _estilo);
            if (Aviso)
                GUI.Label(new Rect(0, Screen.height * 0.18f, Screen.width, h * 1.5f), pt ? "ESTOL! nariz pra baixo e motor" : "STALL! nose down, full power", _estiloAviso);
            if (Time.time < AviaoPiloto.DicasAte)
            {
                string d = EuPiloto
                    ? (pt ? "W/S nariz (W desce, S sobe) · A/D inclina · Q/E leme · Shift/Ctrl motor · X flaps · Espaço freio · R radar · C câmera · F sair"
                          : "W/S pitch (W down, S up) · A/D roll · Q/E rudder · Shift/Ctrl throttle · X flaps · Space brake · R radar · C camera · F exit")
                    : (pt ? $"Passageiro ({Ocupantes}/{AviaoRede.Lugares} a bordo): segura firme! · R radar · C câmera · F sair (com o avião parado)"
                          : $"Passenger ({Ocupantes}/{AviaoRede.Lugares} aboard): hold on! · R radar · C camera · F exit (when stopped)");
                GUI.Box(new Rect((Screen.width - w * 1.4f) / 2f, Screen.height - h * 2.9f, w * 1.4f, h), d, _estilo);
            }
        }
    }
}
