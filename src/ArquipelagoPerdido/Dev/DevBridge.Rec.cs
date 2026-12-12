using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ArquipelagoPerdido.Content;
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
            var l = Object.FindFirstObjectByType<AudioListener>();
            if (l && !l.GetComponent<AudioTap>()) l.gameObject.AddComponent<AudioTap>();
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

            Vector3 pos = Vector3.zero, look = Vector3.zero;
            int frames = Mathf.RoundToInt(secs * Fps), done = 0;
            lock (AudioTap.Buf) AudioTap.Buf.Clear();
            AudioTap.On = true;
            for (int i = 0; i < frames; i++)
            {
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

        /// <summary>Camera parada num ponto, acompanhando o foco com o olhar.</summary>
        private static Func<float, (Vector3, Vector3)> Fixed(Vector3 pos, Func<Vector3> focus) => t => (pos, focus());

        // ------------------------------------------------------------------ roteiros

        private IEnumerator QaTrailer(string key)
        {
            Log($"[qa] trailer {key}");
            Directory.CreateDirectory(RecDir);
            var p = Player.LocalPlayer;
            bool godWas = PlayerManager.InGodMode;
            if (!godWas) DazedCommands.IsServerCommand("/godmode");
            yield return new WaitForSecondsRealtime(0.3f);
            yield return QaSummon(key);
            var boss = _qaBoss;
            Ok(boss, $"trailer: {key} apareceu");
            if (!boss) yield break;
            Func<Vector3> B = () => boss ? BossFx.Center(boss) : PlayerPos;
            Func<Vector3> P = () => PlayerPos;
            switch (key)
            {
                case "coruja": yield return TrailerCoruja(boss, B, P); break;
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
            yield return Rec("coruja_1_chegada", "", 4f, Orbit(B, 13f, 3f, 20f, 28f));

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
            yield return Rec("coruja_3_chuva", "Chuva de Estalactites", 4.5f, Orbit(P, 12f, 5f, 200f, 16f, 3f), 62f);
            yield return Until(free, 8f);

            ToOpenField();
            CorujaBrain.Force = "grito";
            n = CorujaBrain.Screams;
            yield return Until(() => CorujaBrain.Screams > n, 30f);
            yield return Rec("coruja_4_grito", "Grito Gélido", 4f, Two(B, P, 13f, 3f, -1f, 0.45f), 62f);
            yield return Until(free, 8f);

            // fase 2
            int target = Mathf.Max(1, (int)(BossManager.BossMaxHp * 0.48f));
            if (boss.Hp > target) Server.Instance.HitCreature(boss, Player.LocalPlayer, boss.Hp - target, boss.transform.position, Vector3.up);
            yield return Until(() => CorujaBrain.Phase2 > 0, 5f);
            yield return Rec("coruja_5_fase2", "Fase 2", 5.5f, Orbit(B, 20f, 2f, 60f, 30f, 0f), 60f);
            yield return Until(free, 8f);

            ToOpenField();
            CorujaBrain.Force = "garras";
            n = CorujaBrain.Claws;
            yield return Until(() => CorujaBrain.Claws > n, 30f);
            yield return Rec("coruja_6_garras", "Garras", 4.5f, Two(B, P, 10f, 3f, 1f, 0.7f), 62f);
        }

        private IEnumerator TrailerMegalodon(Creature boss, Func<Vector3> B, Func<Vector3> P)
        {
            var p = Player.LocalPlayer;
            Func<bool> free = () => !BusyMeg(boss);
            Func<Vector3> Surface = () => { var c = B(); c.y = Mathf.Max(c.y, WaterManager.WaterHeight); return c; };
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
            yield return Rec("jamanta_1_chegada", "", 4f, Orbit(B, 26f, 8f, 30f, 22f, 1f));

            int n = JamantaBrain.Storms;
            yield return Until(() => JamantaBrain.Storms > n, 40f);
            yield return Rec("jamanta_2_tempestade", "Tempestade", 5f, Orbit(P, 17f, 8f, 150f, 16f, 3f), 62f);

            n = JamantaBrain.Dives;
            yield return Until(() => JamantaBrain.Dives > n, 45f);
            yield return Rec("jamanta_3_mergulho", "Mergulho-Trovão", 6f, Two(B, P, 26f, 8f, 1f, 0.4f), 60f);

            // descarga: traz a jamanta para perto do jogador (como no qa_luta)
            n = JamantaBrain.Discharges;
            for (float t = 0; t < 25f && boss && !boss.IsDead && JamantaBrain.Discharges == n; t += 0.5f)
            {
                var pp = p.Transform.position;
                var fwd = p.Camera.CamTransform.forward; fwd.y = 0f; fwd.Normalize();
                var spot = pp + fwd * 9f;
                spot.y = Mathf.Max(WaterManager.WaterHeight - 0.5f, BossFx.Ground(spot).y + 1.5f);
                boss.transform.position = spot + (boss.transform.position - BossFx.Center(boss));
                if (boss.Rig) boss.Rig.linearVelocity = Vector3.zero;
                Physics.SyncTransforms();
                yield return new WaitForSecondsRealtime(0.5f);
            }
            yield return Rec("jamanta_4_descarga", "Descarga", 4f, Orbit(B, 24f, 9f, 250f, 20f, 1f), 60f);

            int target = Mathf.Max(1, (int)(BossManager.BossMaxHp * 0.48f));
            if (boss.Hp > target) Server.Instance.HitCreature(boss, p, boss.Hp - target, boss.transform.position, Vector3.up);
            yield return Until(() => JamantaBrain.Phase2 > 0, 5f);
            yield return Rec("jamanta_5_fase2", "Fase 2", 6f, Orbit(B, 30f, 10f, 0f, 24f, 2f), 62f);
        }
    }
}
