using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ArquipelagoPerdido.Content;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Dev
{
    /// <summary>
    /// Gravador de tomadas para o trailer das lutas (so com DevMode):
    ///   qa_trailer jamanta|coruja|megalodon   chama o chefe, forca os ataques e grava uma tomada de cada um.
    /// Cada tomada vira dev/out/rec/&lt;nome&gt;/f_00001.jpg... (1280x720, 30 quadros por segundo de jogo) mais audio.wav
    /// (o som do jogo, pego do AudioListener) e uma linha em dev/out/rec/tomadas.txt (nome;quadros;legenda).
    /// A camera e livre, com pos-processamento (bloom) ligado, e segue o chefe com movimento suave.
    /// O jogo roda travado em 30 quadros/s durante a tomada, para imagem e som andarem juntos.
    /// A montagem do video e feita fora do jogo (tools/trailer.py, no Blender).
    /// </summary>
    internal sealed partial class DevBridge
    {
        private sealed class AudioTap : MonoBehaviour
        {
            public static readonly List<float> Buf = new List<float>();
            public static volatile bool On;
            public static int Channels = 2;

            private void OnAudioFilterRead(float[] data, int channels)
            {
                if (!On) return;
                Channels = channels;
                lock (Buf) Buf.AddRange(data);
            }
        }

        private static string RecDir => Path.Combine(Out, "rec");

        private static void EnsureTap()
        {
            foreach (var l in Object.FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (l.enabled && !l.GetComponent<AudioTap>()) l.gameObject.AddComponent<AudioTap>();
        }

        private static void WriteWav(string path, float[] samples, int channels, int rate)
        {
            using (var fs = new FileStream(path, FileMode.Create))
            using (var w = new BinaryWriter(fs))
            {
                int bytes = samples.Length * 2;
                w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + bytes); w.Write(Encoding.ASCII.GetBytes("WAVE"));
                w.Write(Encoding.ASCII.GetBytes("fmt ")); w.Write(16); w.Write((short)1); w.Write((short)channels);
                w.Write(rate); w.Write(rate * channels * 2); w.Write((short)(channels * 2)); w.Write((short)16);
                w.Write(Encoding.ASCII.GetBytes("data")); w.Write(bytes);
                foreach (var s in samples) w.Write((short)(Mathf.Clamp(s, -1f, 1f) * 32767f));
            }
        }

        /// <summary>
        /// Grava 'secs' segundos. 'view' recebe o tempo da tomada e devolve onde a camera quer estar e para onde olha;
        /// o gravador suaviza os dois. 'label' e a legenda da tomada na montagem.
        /// </summary>
        private IEnumerator Rec(string name, string label, float secs, Func<float, (Vector3 pos, Vector3 look)> view, float fov = 55f)
        {
            const int W = 1280, H = 720, Fps = 30;
            var dir = Path.Combine(RecDir, name);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);
            EnsureTap();

            int vs = QualitySettings.vSyncCount, tf = Application.targetFrameRate, cf = Time.captureFramerate;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = Fps;
            Time.captureFramerate = Fps;

            var cam = MakeCam(fov);
            try { cam.GetUniversalAdditionalCameraData().renderPostProcessing = true; } catch { }
            var rt = new RenderTexture(W, H, 24);
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            cam.targetTexture = rt;
            cam.enabled = true;
            GraveyardFog.PreviewCamera = cam.transform;

            Vector3 pos = Vector3.zero, look = Vector3.zero;
            int frames = Mathf.RoundToInt(secs * Fps), done = 0;
            lock (AudioTap.Buf) AudioTap.Buf.Clear();
            AudioTap.On = true;
            for (int i = 0; i < frames; i++)
            {
                // A morte troca o AudioListener do jogador pelo da camera de morte.
                EnsureTap();
                (Vector3 p, Vector3 l) want;
                try { want = view(i / (float)Fps); }
                catch { want = (pos, look); }
                if (i == 0) { pos = want.p; look = want.l; }
                else
                {
                    float dt = 1f / Fps;
                    pos = Vector3.Lerp(pos, want.p, 1f - Mathf.Exp(-3.5f * dt));
                    look = Vector3.Lerp(look, want.l, 1f - Mathf.Exp(-7f * dt));
                }
                // a camera nunca entra na agua (o filtro de agua do jogo deixaria tudo azul)
                float wy = WaterManager.WaterHeight + 1.2f;
                var cp = pos; if (cp.y < wy) cp.y = wy;
                cam.transform.position = cp;
                if ((look - cp).sqrMagnitude > 0.01f) cam.transform.rotation = Quaternion.LookRotation(look - cp);
                yield return new WaitForEndOfFrame();
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                RenderTexture.active = prev;
                File.WriteAllBytes(Path.Combine(dir, $"f_{i + 1:00000}.jpg"), tex.EncodeToJPG(90));
                done++;
            }
            AudioTap.On = false;
            float[] audio;
            lock (AudioTap.Buf) { audio = AudioTap.Buf.ToArray(); AudioTap.Buf.Clear(); }
            try { WriteWav(Path.Combine(dir, "audio.wav"), audio, AudioTap.Channels, AudioSettings.outputSampleRate); }
            catch (Exception e) { Log("  audio da tomada: " + e.Message); }

            GraveyardFog.PreviewCamera = null;
            cam.enabled = false;
            cam.targetTexture = null;
            Object.Destroy(cam.gameObject);
            rt.Release(); Object.Destroy(rt); Object.Destroy(tex);
            QualitySettings.vSyncCount = vs;
            Application.targetFrameRate = tf;
            Time.captureFramerate = cf;

            float audioSecs = audio.Length / (float)Mathf.Max(1, AudioTap.Channels) / Mathf.Max(1, AudioSettings.outputSampleRate);
            File.AppendAllText(Path.Combine(RecDir, "tomadas.txt"), $"{name};{done};{label}\n", Encoding.UTF8);
            Log($"  tomada {name}: {done} quadros ({done / (float)Fps:0.0} s), audio {audioSecs:0.0} s");
        }

        // ------------------------------------------------------------------ cameras

        private static Vector3 PlayerPos => Player.LocalPlayer ? Player.LocalPlayer.Transform.position + Vector3.up : Vector3.zero;

        /// <summary>Gira em volta de um foco.</summary>
        private static Func<float, (Vector3, Vector3)> Orbit(Func<Vector3> focus, float radius, float height, float startDeg, float degPerSec, float lookUp = 0f)
        {
            return t =>
            {
                var f = focus();
                float a = (startDeg + degPerSec * t) * Mathf.Deg2Rad;
                return (f + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius + Vector3.up * height, f + Vector3.up * lookUp);
            };
        }

        /// <summary>Enquadra dois pontos de lado (chefe e jogador): a distancia cresce com a separacao deles.</summary>
        private static Func<float, (Vector3, Vector3)> Two(Func<Vector3> a, Func<Vector3> b, float minDist, float height, float side = 1f, float bias = 0.5f)
        {
            return t =>
            {
                var pa = a(); var pb = b();
                var mid = Vector3.Lerp(pa, pb, bias);
                var ab = pb - pa; ab.y = 0f;
                float sep = ab.magnitude;
                var perp = sep > 0.5f ? Vector3.Cross(Vector3.up, ab / sep) * side : Vector3.right;
                return (mid + perp * Mathf.Max(minDist, sep * 0.85f) + Vector3.up * (height + sep * 0.12f), mid + Vector3.up * 1.5f);
            };
        }

        /// <summary>Visao do jogador: camera na cabeca dele, virando devagar para onde o chefe esta (na nevasca nao se ve nada).</summary>
        private static Func<float, (Vector3, Vector3)> Pov(Func<Vector3> player, Func<Vector3> focus)
        {
            Vector3 look = Vector3.zero;
            bool first = true;
            return t =>
            {
                var eye = player() + Vector3.up * 1.65f;
                var f = focus();
                look = first ? f : Vector3.Lerp(look, f, 0.06f);
                first = false;
                return (eye, look);
            };
        }

        /// <summary>Camera parada num ponto, acompanhando o foco com o olhar.</summary>
        private static Func<float, (Vector3, Vector3)> Fixed(Vector3 pos, Func<Vector3> focus) => t => (pos, focus());

        // ------------------------------------------------------------------ roteiros

        /// <summary>
        /// qa_rec_arma item: grava em primeira pessoa (camera do jogador) um tiro e a recarga automatica que vem depois,
        /// com o som, para conferir se os sons batem com a animacao. Tomada arma_ciclo em dev/out/rec, com anim.txt
        /// (clipe e tempo da animacao em cada quadro) e sons.txt (quadro, clipe e tempo da animacao de cada som tocado).
        /// </summary>
        private IEnumerator QaRecArma(string item)
        {
            Log($"[qa] gravar arma {item}");
            Directory.CreateDirectory(RecDir);
            var p = Player.LocalPlayer;
            for (int k = 0; k < 3 && !(p.Holding.HeldItem is Weapon); k++)
            {
                yield return Exec("hold " + item);
                yield return new WaitForSecondsRealtime(1f);
            }
            yield return new WaitForSecondsRealtime(1f);
            var cam = p.Camera.CamTransform;
            Func<float, (Vector3, Vector3)> eye = t => (cam.position, cam.position + cam.forward * 5f);
            var h = p.Holding.HeldItem as Weapon;
            Ok(h, $"segurando arma de fogo ({(p.Holding.HeldItem ? p.Holding.HeldItem.name : "nada")})");
            if (!h) yield break;
            // mira para o ceu (o arpao nao acerta nada nem puxa o jogador) e espera a arma ficar parada
            var rot = ArquipelagoPerdido.Util.R.Get<Vector3>(typeof(PlayerCamera), p.Camera, "_rot");
            ArquipelagoPerdido.Util.R.Set(typeof(PlayerCamera), p.Camera, "_rot", new Vector3(-28f, rot.y, rot.z));
            var an = h.GetComponentInChildren<Animation>(true);
            for (float w = 0f; w < 6f && (ArquipelagoPerdido.Util.R.Get<bool>(typeof(Weapon), h, "_isReloading") || an.IsPlaying("Fire") || an.IsPlaying("FireLast")); w += 0.1f)
                yield return new WaitForSecondsRealtime(0.1f);
            yield return new WaitForSecondsRealtime(0.5f);
            float fov = p.Camera.Cam ? p.Camera.Cam.fieldOfView : 60f;

            // Um tiro so; a recarga e a automatica do jogo (municao 0 -> fila de recarga quando o FireLast acaba),
            // como no jogo de verdade (a versao antiga mandava recarregar de novo por cima: o som recomecava do zero
            // com a animacao ja no meio). Registro por quadro: clipe/tempo da animacao e cada som que a sequencia toca.
            PatchSndLog();
            lock (_sndLog) _sndLog.Clear();
            _sndAnim = an; _sndF0 = Time.frameCount; _sndOn = true;
            var trace = new List<string>();
            StartCoroutine(AnimTrace(an, trace));
            StartCoroutine(DoLater(0.3f, () => AccessTools.Method(typeof(Weapon), "Shoot").Invoke(h, null)));
            yield return Rec("arma_ciclo", "Tiro e recarga", 4.6f, eye, fov);
            _sndOn = false;
            var dir = Path.Combine(RecDir, "arma_ciclo");
            File.WriteAllLines(Path.Combine(dir, "anim.txt"), trace);
            lock (_sndLog) File.WriteAllLines(Path.Combine(dir, "sons.txt"), _sndLog);
            lock (_sndLog) foreach (var s in _sndLog) Log("  som " + s);
            Log($"  fov {fov:0}");
            Log("[qa] gravar arma: fim");
        }

        // ---- registro de sincronia arma/som (so na tomada da arma)
        private static readonly List<string> _sndLog = new List<string>();
        private static volatile bool _sndOn;
        private static int _sndF0;
        private static Animation _sndAnim;
        private static bool _sndPatched;

        private static void PatchSndLog()
        {
            if (_sndPatched) return;
            _sndPatched = true;
            new Harmony("arq.dev.sndlog").Patch(AccessTools.Method(typeof(AudioManager), nameof(AudioManager.PlayPlayerClip)),
                prefix: new HarmonyMethod(typeof(DevBridge), nameof(SndPrefix)));
        }

        private static void SndPrefix(string clip)
        {
            if (!_sndOn) return;
            lock (_sndLog) _sndLog.Add($"q{Time.frameCount - _sndF0};t{Time.time:0.000};{clip};{AnimNow(_sndAnim)}");
        }

        private static string AnimNow(Animation an)
        {
            if (!an) return "-";
            var parts = new List<string>();
            foreach (AnimationState s in an)
                if (s.enabled && s.weight > 0f) parts.Add($"{s.name}@{s.time:0.000}/{s.length:0.000}");
            return parts.Count > 0 ? string.Join(",", parts) : "parado";
        }

        private static IEnumerator AnimTrace(Animation an, List<string> trace)
        {
            while (_sndOn)
            {
                trace.Add($"q{Time.frameCount - _sndF0};t{Time.time:0.000};{AnimNow(an)}");
                yield return null;
            }
        }

        private static IEnumerator DoLater(float secs, Action a)
        {
            yield return new WaitForSecondsRealtime(secs);
            try { a(); } catch (Exception e) { Plugin.L.LogWarning("[qa] " + e.Message); }
        }

        private IEnumerator QaTrailer(string key)
        {
            Log($"[qa] trailer {key}");
            Directory.CreateDirectory(RecDir);
            var p = Player.LocalPlayer;
            bool godWas = PlayerManager.InGodMode;
            if (!godWas) DazedCommands.IsServerCommand("/godmode");
            yield return new WaitForSecondsRealtime(0.3f);
            if (key == "veu")
            {
                var center = BossFx.IslandCenter(p.Transform.position);
                var dock = center + new Vector3(4f,3.8f,-26f);
                yield return Rec("megalodon_giro", "Cais", 6f, t =>
                    (dock, dock + Quaternion.Euler(3f,Mathf.Lerp(-85f,85f,t/6f),0f)*Vector3.forward*20f), 68f);
                yield return Rec("megalodon_nevoa", "Cemitério de Navios", 3.6f, t =>
                    (center + new Vector3(21f-4f*t, 10f-t, -61f+6f*t), center + Vector3.up*3f), 57f);
            }
            yield return QaSummon(key == "veu" ? "megalodon" : key);
            var boss = _qaBoss;
            Ok(boss, $"trailer: {key} apareceu");
            if (!boss) yield break;
            Func<Vector3> B = () => boss ? BossFx.Center(boss) : PlayerPos;
            Func<Vector3> P = () => PlayerPos;
            switch (key)
            {
                case "coruja": yield return TrailerCoruja(boss, B, P); break;
                case "veu": yield return StillTarget(TrailerVeil(boss, B)); break;
                case "megalodon": yield return TrailerMegalodon(boss, B, P); break;
                default: yield return TrailerJamanta(boss, B, P); break;
            }
            if (boss && !boss.IsDead) yield return Kill(boss, 40f);
            if (!godWas && PlayerManager.InGodMode) DazedCommands.IsServerCommand("/godmode");
            Log($"[qa] trailer {key}: fim");
        }

        private IEnumerator TrailerCoruja(Creature boss, Func<Vector3> B, Func<Vector3> P)
        {
            var brain = boss.GetComponent<CorujaBrain>();
            Func<bool> free = () => !brain || !brain.Busy;
            ToOpenField();
            yield return Until(() => !brain || brain.Controls, 25f);
            yield return new WaitForSecondsRealtime(2f);
            yield return Rec("coruja_1_voo", "", 5f, Orbit(B, 9f, 1.2f, 20f, 26f));

            ToOpenField();
            CorujaBrain.Force = "rasante";
            int n = CorujaBrain.Swoops;
            yield return Until(() => CorujaBrain.Swoops > n, 30f);
            yield return Rec("coruja_2_rasante", "Rasante", 5.5f, Two(B, P, 13f, 3.5f, 1f, 0.65f), 62f);
            yield return Until(free, 8f);

            ToOpenField();
            CorujaBrain.Force = "chuva";
            n = CorujaBrain.Rains;
            yield return Until(() => CorujaBrain.Rains > n, 30f);
            yield return Rec("coruja_3_chuva", "Chuva de Estalactites", 4.5f, Orbit(P, 11f, 1.8f, 200f, 12f, 8f), 66f);
            yield return Until(free, 8f);

            ToOpenField();
            CorujaBrain.Force = "grito";
            n = CorujaBrain.Screams;
            yield return Until(() => CorujaBrain.Screams > n, 30f);
            yield return Rec("coruja_4_grito", "Grito Gélido", 4f, Two(B, P, 13f, 3f, -1f, 0.45f), 62f);
            yield return Until(free, 8f);

            // o filhote some e vem a Coruja-mae
            int target = Mathf.Max(1, (int)(BossManager.BossMaxHp * 0.48f));
            if (boss.Hp > target) Server.Instance.HitCreature(boss, Player.LocalPlayer, boss.Hp - target, boss.transform.position, Vector3.up);
            yield return Until(() => CorujaBrain.Phase2 > 0, 5f);
            yield return Rec("coruja_5_mae", "A Coruja-mãe chega", 9f, Orbit(B, 75f, 6f, 60f, 12f, 0f), 60f);
            yield return Rec("coruja_5b_nevoa", "Coruja-mãe na névoa (visao do jogador)", 7f, Pov(P, B), 70f);
            yield return Until(free, 8f);

            ToOpenField();
            CorujaBrain.Force = "garras";
            n = CorujaBrain.Slams;
            yield return Until(() => CorujaBrain.Slams > n, 30f);
            yield return Rec("coruja_6_garras", "Mergulho das Garras", 5f, Two(B, P, 45f, 6f, 1f, 0.7f), 62f);
            yield return Until(free, 8f);

            // garras de novo, vistas pelo jogador: o grito e ela saindo da nevoa
            ToOpenField();
            CorujaBrain.Force = "garras";
            n = CorujaBrain.Slams;
            yield return Until(() => CorujaBrain.Slams > n, 30f);
            yield return Rec("coruja_7_garras_jogador", "Mergulho das Garras (visao do jogador)", 4f, Pov(P, B), 70f);
        }

        // qa_trailer veu: acompanha o nado entre os dois ataques em vez de
        // saltar direto da água à boca já na superfície.
        private IEnumerator TrailerVeil(Creature boss, Func<Vector3> center)
        {
            var p = Player.LocalPlayer;
            var brain = boss.GetComponent<MegalodonBrain>();
            if (!brain) yield break;
            var plaza = BossFx.IslandCenter(center()) + new Vector3(2f,0f,-7f);
            plaza.y = MegalodonBody.Floor(plaza);
            Func<Vector3> surface = () => {
                var c = center();
                c.y = Mathf.Max(c.y, MegalodonBody.Floor(c));
                return c;
            };
            yield return new WaitForSecondsRealtime(2.1f);
            p.Movement.Teleport(plaza + Vector3.up*.4f,true);
            Physics.SyncTransforms();
            MegalodonBrain.Force = "cerco";
            yield return Until(() => brain.State == MegalodonBrain.Swim.Land,8f);
            float peakPitch = 0f, finAbove = 0f;
            int calm = 0, exposed = 0;
            var finFx = MegFin.Of(boss);
            var vfx = finFx?.Veil;
            int ghost0 = vfx?.Traces ?? 0;
            yield return Rec("megalodon_terra", "Espreita", 7.6f, t => {
                var fin = boss.Rig.transform.TransformPoint(MegalodonBody.Local(.254f,.71f+.186f*finFx.Stalk));
                var floor = MegalodonBody.Floor(fin);
                if (t > .6f && brain.State == MegalodonBrain.Swim.Land)
                {
                    calm++;
                    peakPitch = Mathf.Max(peakPitch,Mathf.Abs(Mathf.Asin(boss.Rig.transform.forward.y)*Mathf.Rad2Deg));
                    finAbove = Mathf.Max(finAbove,fin.y-floor);
                    if (BossFx.Mouth(boss).y + 3.4f > MegalodonBody.Floor(BossFx.Mouth(boss))) exposed++;
                }
                var target = new Vector3(fin.x,Mathf.Min(floor,WaterManager.WaterHeight+1.7f)+.8f,fin.z);
                var toward = plaza - target;
                toward.y = 0f;
                var eye = target + toward.normalized*11f + Vector3.up*3.4f;
                return (eye,target + boss.Rig.transform.forward*1.4f);
            },50f);
            Ok(calm > 10 && peakPitch < 4f && exposed == 0,
                $"cerco em terra: {calm} quadros, inclinação máx {peakPitch:0.00} graus, cabeça exposta em {exposed}");
            Ok(finAbove > 1.5f && vfx != null && vfx.Traces == ghost0,
                $"dorsal {finAbove:0.00} m, ecos na espreita {vfx?.Traces - ghost0}");
            for (int i=0; i<2; i++)
            {
                p.Movement.Teleport(plaza + Vector3.up*.35f,true);
                Physics.SyncTransforms();
                MegalodonBrain.Force = "emboscada";
                yield return Until(() => brain.State == MegalodonBrain.Swim.Dive,10f);
                MegalodonBrain.Force = "cerco";
                var dir = plaza - center(); dir.y=0f; dir.Normalize();
                var side = Vector3.Cross(Vector3.up,dir);
                if (side.z > 0f) side = -side;
                var eye = plaza + side*(i==0 ? 18f : 23f) + dir*(i==0 ? 5f : -5f) + Vector3.up*(i==0 ? 7.5f : 16.5f);
                yield return Rec(i==0 ? "megalodon_romper" : "megalodon_afundar", "Travessia", 5.3f,
                    t => (eye + dir * (Mathf.Clamp01((t-1.7f)*.45f)*6f), Vector3.Lerp(plaza,surface(),Mathf.SmoothStep(.33f,.96f,(t-1.4f)*.7f)) + Vector3.up*1.8f), 60f);
            }
            var veil = MegFin.Of(boss)?.Veil;
            Ok(veil != null && veil.Traces > 10 && veil.Rising > 0 && veil.Sinking > 0,
                $"ecos {veil?.Traces}, emersões {veil?.Rising}, imersões {veil?.Sinking}");
            Ok(veil != null && veil.MaxJawError < .15f, $"desvio máximo da âncora da boca {veil?.MaxJawError:0.000} m");
            yield return QaToPhase2(boss, () => MegalodonBrain.Phase2, "Fúria");
            p.Movement.Teleport(plaza + Vector3.up*.35f,true);
            Physics.SyncTransforms();
            MegalodonBrain.Force = "emboscada";
            yield return Until(() => brain.State == MegalodonBrain.Swim.Breach,12f);
            var heading = (plaza-center()); heading.y=0f; heading.Normalize();
            var flank = Vector3.Cross(Vector3.up,heading);
            if (flank.z>0) flank = -flank;
            var camera = plaza + flank*20f + Vector3.up*9f;
            var focus = plaza;
            StartCoroutine(DoLater(.64f, () => {
                if (boss) Server.Instance.HitCreature(boss,p,boss.MaxHp,boss.transform.position,Vector3.up);
            }));
            yield return Rec("megalodon_despedida","Fim da luta",2.5f, t => {
                if (boss) focus = surface() + Vector3.up;
                return (camera + heading * Mathf.Min(16f,t*12f),focus);
            },64f);
            Ok(!boss || boss.IsDead, "fim da luta gravado");
            MegalodonBrain.Force = null;
        }

        private IEnumerator TrailerMegalodon(Creature boss, Func<Vector3> B, Func<Vector3> P)
        {
            var p = Player.LocalPlayer;
            Func<bool> free = () => !BusyMeg(boss);
            Func<Vector3> Surface = () => { var c = B(); c.y = Mathf.Max(c.y, WaterManager.WaterHeight); return c; };
            var brain = boss.GetComponent<MegalodonBrain>();
            if (!brain) yield break;
            var plaza = BossFx.IslandCenter(B()) + new Vector3(0f, 0f, -5f);
            plaza.y = MegalodonBody.Floor(plaza);
            var coast = plaza + new Vector3(12f, 7f, -40f);
            yield return Rec("megalodon_costa", "Cerco", 4f, Fixed(coast, () => Surface() + Vector3.up * 2f), 54f);
            p.Movement.Teleport(plaza + Vector3.up * .35f, true);
            Physics.SyncTransforms();
            MegalodonBrain.Force = "emboscada";
            yield return Until(() => brain.State == MegalodonBrain.Swim.Dive, 15f);
            var approach = plaza - B();
            approach.y = 0f;
            var side = Vector3.Cross(Vector3.up, approach.normalized);
            var eye = plaza + side * 15f + approach.normalized * 4f + Vector3.up * 8.5f;
            yield return Rec("megalodon_emboscada", "Emboscada", 3.7f,
                Fixed(eye, () => Vector3.Lerp(plaza, Surface(), .37f) + Vector3.up * 2f), 62f);
            yield return Until(() => Flat(B(), p.Transform.position) < 40f, 25f);
            yield return Rec("megalodon_1_cerco", "Cerco", 6f, Two(Surface, P, 22f, 9f, 1f, 0.35f), 55f);

            MegalodonBrain.Force = "bote";
            int n = MegalodonBrain.Lunges;
            yield return Until(() => MegalodonBrain.Lunges > n, 30f);
            yield return Rec("megalodon_2_bote", "Bote", 6.5f, Two(Surface, P, 26f, 6f, -1f, 0.4f), 60f);
            yield return Until(free, 12f);

            // mordida: jogador nadando em mar aberto
            var home = p.Transform.position;
            var mc = B();
            var isle = BossFx.IslandCenter(mc);
            var away = mc - isle; away.y = 0f;
            if (away.sqrMagnitude < 1f) away = Vector3.forward;
            var sea = isle + away.normalized * 95f; // mar aberto, fora da plataforma rasa da ilha
            sea.y = WaterManager.WaterHeight - 0.3f;
            p.Movement.Teleport(sea, true);
            Physics.SyncTransforms();
            MegalodonBrain.Force = "mordida";
            n = MegalodonBrain.Bites;
            yield return Until(() => MegalodonBrain.Bites > n, 30f);
            yield return Rec("megalodon_3_mordida", "Mordida que arrasta", 6f, Two(Surface, P, 20f, 8f, 1f, 0.5f), 60f);
            yield return Until(free, 12f);
            p.Movement.Teleport(home + Vector3.up * 0.5f, true);
            Physics.SyncTransforms();
            yield return Until(() => Flat(B(), p.Transform.position) < 45f, 20f);

            MegalodonBrain.Force = "rugido";
            n = MegalodonBrain.Roars;
            yield return Until(() => MegalodonBrain.Roars > n, 30f);
            yield return Rec("megalodon_4_rugido", "Rugido", 4.5f, Orbit(Surface, 17f, 5f, 40f, 24f, 1.5f), 55f);
            yield return Until(free, 12f);

            int target = Mathf.Max(1, (int)(BossManager.BossMaxHp * 0.48f));
            if (boss.Hp > target) Server.Instance.HitCreature(boss, p, boss.Hp - target, boss.transform.position, Vector3.up);
            yield return Until(() => MegalodonBrain.Phase2 > 0, 5f);
            yield return Rec("megalodon_5_furia", "Fúria", 4.5f, Orbit(Surface, 22f, 7f, 120f, 26f, 1f), 60f);
            yield return Until(free, 12f);

            MegalodonBrain.Force = "bote";
            n = MegalodonBrain.Lunges;
            yield return Until(() => MegalodonBrain.Lunges > n, 30f);
            yield return Rec("megalodon_6_bote_duplo", "Bote duplo", 8f, Two(Surface, P, 28f, 7f, 1f, 0.4f), 60f);
        }

        private IEnumerator TrailerJamanta(Creature boss, Func<Vector3> B, Func<Vector3> P)
        {
            var p = Player.LocalPlayer;
            // 1.1.5: jamanta de 7 m, rapida; camera mais perto e seguindo o corpo
            yield return Rec("jamanta_1_chegada", "", 4f, Orbit(B, 15f, 5f, 30f, 20f, 1f));
            yield return Rec("jamanta_2_rasante", "Rasante", 6f, Orbit(B, 12f, 4f, 200f, 12f, 0.5f));

            int n = JamantaBrain.Leaps;
            JamantaBrain.Force = "salto";
            yield return Until(() => JamantaBrain.Leaps > n, 10f);
            yield return Rec("jamanta_3_salto", "Salto", 3f, Orbit(B, 13f, 3f, 90f, 15f, 1f));

            n = JamantaBrain.Storms;
            JamantaBrain.Force = "tempestade";
            yield return Until(() => JamantaBrain.Storms > n, 10f);
            yield return Rec("jamanta_4_tempestade", "Tempestade", 5f, Orbit(P, 17f, 8f, 150f, 16f, 3f), 62f);

            yield return new WaitForSecondsRealtime(2f);
            n = JamantaBrain.Dives;
            JamantaBrain.Force = "mergulho";
            yield return Until(() => JamantaBrain.Dives > n, 10f);
            yield return Rec("jamanta_5_mergulho", "Mergulho-Trovão", 5f, Two(B, P, 24f, 8f, 1f, 0.4f), 60f);

            yield return new WaitForSecondsRealtime(2f);
            n = JamantaBrain.Discharges;
            JamantaBrain.Force = "descarga";
            yield return Until(() => JamantaBrain.Discharges > n, 10f);
            yield return Rec("jamanta_6_descarga", "Descarga", 3f, Orbit(B, 17f, 9f, 250f, 20f, 1f), 60f);

            yield return new WaitForSecondsRealtime(2f);
            n = JamantaBrain.Whips;
            JamantaBrain.Force = "chicote";
            yield return Until(() => JamantaBrain.Whips > n, 10f);
            yield return Rec("jamanta_7_chicote", "Cauda-Chicote", 3f, Orbit(B, 17f, 8f, 0f, 15f, 1f), 60f);

            int target = Mathf.Max(1, (int)(BossManager.BossMaxHp * 0.48f));
            if (boss.Hp > target) Server.Instance.HitCreature(boss, p, boss.Hp - target, boss.transform.position, Vector3.up);
            yield return Until(() => JamantaBrain.Phase2 > 0, 5f);
            yield return Rec("jamanta_8_fase2", "Fase 2", 6f, Orbit(B, 20f, 8f, 0f, 24f, 2f), 62f);
        }
    }
}
