using System;
using System.Collections.Generic;
using System.IO;
using ArquipelagoPerdido.Util;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Audio;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Sons do mod: carrega os WAVs de BepInEx/plugins/ArquipelagoPerdido/sounds e registra cada um no
    /// dicionario do AudioManager do jogo como "Arq_&lt;arquivo&gt;". Assim AudioManager.PlayClipAt("Arq_...")
    /// funciona igual aos sons do jogo: cada cliente toca localmente a partir dos eventos sincronizados.
    /// </summary>
    [HarmonyPatch]
    internal static class ModSounds
    {
        public const string Prefix = "Arq_";

        // Nomes prontos (com prefixo) para quem chama de fora
        public const string JamantaRaio = "Arq_jamanta_raio";
        public const string CorujaGrito = "Arq_coruja_grito";
        public const string MegalodonRugido = "Arq_megalodon_rugido";
        public const string ArpaoTiro = "Arq_arpao_tiro";
        public const string CanhaoTiro = "Arq_canhao_tiro";
        public const string GarruchaTiro = "Arq_garrucha_tiro";
        public const string EscopetaGeloTiro = "Arq_escopeta_gelo_tiro";
        public const string TridenteGolpe = "Arq_tridente_golpe";

        private static readonly Dictionary<string, AudioClip> Clips = new Dictionary<string, AudioClip>();
        private static bool _loaded;
        private static bool _registered;

        public static string SoundsDir => Path.Combine(Plugin.Dir, "sounds");

        /// <summary>Clipes carregados e registrados no AudioManager atual (PlayClipAt ja acha os "Arq_").</summary>
        public static bool Ready => _registered && EnsureRegistered();

        // ------------------------------------------------------------------ carga

        private static void LoadAll()
        {
            if (_loaded) return;
            _loaded = true;
            var dir = SoundsDir;
            if (!Directory.Exists(dir)) { Plugin.L.LogWarning($"[sons] pasta nao existe: {dir}"); return; }
            int n = 0;
            foreach (var file in Directory.GetFiles(dir, "*.wav"))
            {
                var name = Prefix + Path.GetFileNameWithoutExtension(file);
                try
                {
                    var clip = Wav.Load(file, name);
                    if (!clip) continue;
                    clip.hideFlags = HideFlags.DontUnloadUnusedAsset;
                    Clips[name] = clip;
                    n++;
                }
                catch (Exception e) { Plugin.L.LogError($"[sons] falha ao ler {Path.GetFileName(file)}: {e.Message}"); }
            }
            Plugin.L.LogInfo($"[sons] {n} clipes carregados de {dir}");
        }

        private static Dictionary<string, AudioClip> GameDict()
        {
            try { return R.GetStatic<Dictionary<string, AudioClip>>(typeof(AudioManager), "_realClips"); }
            catch (Exception e) { Plugin.L.LogError("[sons] AudioManager._realClips nao encontrado: " + e.Message); return null; }
        }

        private static AudioManager GameInstance()
        {
            try { return R.GetStatic<AudioManager>(typeof(AudioManager), "_instance"); }
            catch { return null; }
        }

        /// <summary>Poe os clipes no dicionario do jogo (o AudioManager.Start limpa e recarrega o dicionario).</summary>
        private static void Register()
        {
            LoadAll();
            var dict = GameDict();
            if (dict == null) return;
            foreach (var kv in Clips) dict[kv.Key] = kv.Value;
            _registered = true;
        }

        /// <summary>Re-registra se o dicionario do jogo perdeu os clipes (novo AudioManager).</summary>
        private static bool EnsureRegistered()
        {
            LoadAll();
            if (Clips.Count == 0) return false;
            var dict = GameDict();
            if (dict == null) return false;
            foreach (var key in Clips.Keys)
            {
                if (dict.ContainsKey(key)) return true;
                break; // basta olhar um: Register poe todos de uma vez
            }
            if (!GameInstance()) return false;
            Register();
            return true;
        }

        // AudioManager.Start: _realClips.Clear() + clipes do jogo. Registramos logo depois.
        [HarmonyPatch(typeof(AudioManager), "Start"), HarmonyPostfix]
        private static void AfterAudioManagerStart()
        {
            try { Register(); }
            catch (Exception e) { Plugin.L.LogError("[sons] registro: " + e); }
        }

        // ------------------------------------------------------------------ API

        private static string Full(string name) =>
            string.IsNullOrEmpty(name) ? name : (name.StartsWith(Prefix, StringComparison.Ordinal) ? name : Prefix + name);

        /// <summary>Clipe do mod ("arpao_tiro" ou "Arq_arpao_tiro"); carrega do disco na primeira chamada.</summary>
        public static AudioClip Get(string name)
        {
            LoadAll();
            return Clips.TryGetValue(Full(name), out var c) ? c : null;
        }

        /// <summary>
        /// Toca o som no mundo pelo AudioManager do jogo (pool de fontes, mixer FX, volume do jogo).
        /// So o cliente local toca: chame em cada cliente a partir de um evento sincronizado.
        /// Sem distancia: Long para chefes/canhao, Medium para o resto.
        /// </summary>
        public static void PlayAt(string name, Vector3 pos, float vol = 1f, AudioDistance? dist = null, bool variation = false)
        {
            var full = Full(name);
            if (string.IsNullOrEmpty(full)) return;
            try
            {
                if (!EnsureRegistered()) return;
                AudioManager.PlayClipAt(full, pos, variation, dist ?? DefaultDistance(full), vol, minDelay: 0.05f);
                Note(full, pos, Mathf.Clamp01(vol), 15f, 500f, 1f, 1f); // queda aproximada (a do jogo e por AudioDistance)
            }
            catch (Exception e) { Plugin.L.LogWarning($"[sons] PlayAt {full}: {e.Message}"); }
        }

        /// <summary>
        /// Toca o som como o tiro das armas do jogo (AudioManager.PlayPlayerClip): sem posicao no jogador local, no corpo
        /// dele nos outros clientes. So o cliente local toca: chame em cada cliente a partir de um evento sincronizado.
        /// </summary>
        public static void PlayPlayer(string name, Player player, float vol = 1f, AudioDistance dist = AudioDistance.Medium,
            bool variation = false, float minDelay = 0.05f)
        {
            var full = Full(name);
            if (string.IsNullOrEmpty(full) || !player) return;
            try
            {
                if (!EnsureRegistered()) return;
                AudioManager.PlayPlayerClip(full, player, variation, dist, vol, minDelay);
            }
            catch (Exception e) { Plugin.L.LogWarning($"[sons] PlayPlayer {full}: {e.Message}"); }
        }

        private static AudioDistance DefaultDistance(string full)
        {
            switch (full)
            {
                case JamantaRaio:
                case CorujaGrito:
                case MegalodonRugido:
                case CanhaoTiro:
                    return AudioDistance.Long;
                default:
                    return AudioDistance.Medium;
            }
        }

        /// <summary>Grito/rugido do chefe (chave da CreatureDef: jamanta, coruja, megalodon).</summary>
        public static void BossCue(string creatureKey, Vector3 pos)
        {
            string clip;
            switch (creatureKey)
            {
                case "jamanta": clip = JamantaRaio; break;
                case "coruja": clip = CorujaGrito; break;
                case "megalodon": clip = MegalodonRugido; break;
                default: return;
            }
            PlayAt(clip, pos, 1.25f, AudioDistance.Long);
        }

        /// <summary>
        /// Coruja-mae: som do mod com outro tom (grave = bicho enorme) e alcance proprio, numa fonte avulsa no mixer FX
        /// (o AudioManager do jogo nao muda o tom). 'spatial' 0 = ouvido igual em todo lugar, 1 = 3D. So o cliente local
        /// toca, como o PlayAt.
        /// </summary>
        public static void PlayPitched(string name, Vector3 pos, float vol, float pitch, float minDist = 25f, float maxDist = 320f, float spatial = 1f)
        {
            var clip = Get(name);
            if (!clip) { PlayAt(name, pos, vol, AudioDistance.Long); return; }
            try
            {
                var go = new GameObject("ArqSom_" + name);
                go.transform.position = pos;
                var src = go.AddComponent<AudioSource>();
                src.clip = clip;
                src.pitch = Mathf.Clamp(pitch, 0.2f, 3f);
                float master = 1f;
                var am = GameInstance();
                try { if (am) master = R.Get<float>(typeof(AudioManager), am, "_volume"); } catch { }
                src.volume = Mathf.Clamp01(vol * master);
                src.spatialBlend = Mathf.Clamp01(spatial);
                src.rolloffMode = AudioRolloffMode.Logarithmic;
                src.minDistance = minDist;
                src.maxDistance = maxDist;
                src.dopplerLevel = 0f;
                src.priority = 20;
                src.outputAudioMixerGroup = FxGroup();
                src.Play();
                UnityEngine.Object.Destroy(go, clip.length / src.pitch + 0.2f);
                Note(name, pos, Mathf.Clamp01(vol), minDist, maxDist, src.spatialBlend, src.pitch); // sem o volume geral do jogo
            }
            catch (Exception e) { Plugin.L.LogWarning($"[sons] PlayPitched {name}: {e.Message}"); }
        }

        /// <summary>Teste: ultimo toque de cada som do mod tocado por PlayPitched (hora e volume estimado no ouvinte).</summary>
        public static readonly Dictionary<string, (float at, float heard, float dist)> Played = new Dictionary<string, (float, float, float)>();

        /// <summary>
        /// Volume que chega na camera (queda logaritmica do Unity: 1 ate min, depois min/d, parada no max; misturada pelo
        /// espaco 3D), guardado para o teste e escrito no log com o "sndlog on" do DevBridge.
        /// </summary>
        private static void Note(string name, Vector3 pos, float vol, float minDist, float maxDist, float spatial, float pitch)
        {
            try
            {
                var cam = GameInfo.CurCamera ? GameInfo.CurCamera.transform.position : pos;
                float d = (cam - pos).magnitude;
                float att = d <= minDist ? 1f : minDist / Mathf.Min(d, maxDist);
                float heard = vol * ((1f - spatial) + spatial * att);
                string key = name.StartsWith(Prefix, StringComparison.Ordinal) ? name.Substring(Prefix.Length) : name;
                // camadas do mesmo som no mesmo instante (o grito tem duas): fica a mais alta
                if (Played.TryGetValue(key, out var last) && Time.time - last.at < 0.5f && last.heard > heard) heard = last.heard;
                Played[key] = (Time.time, heard, d);
                if (Dev.SoundTrace.On)
                    Dev.DevBridge.Trace($"  [som] {Time.time:0.00} {name} vol={vol:0.00} tom={pitch:0.00} a {d:0} m (min {minDist:0}, max {maxDist:0}, 3D {spatial:0.00}) -> chega {heard:0.00} (mod)");
            }
            catch { }
        }

        // ------------------------------------------------------------------ ambiente das ilhas

        private static readonly Dictionary<string, float> AmbVolume = new Dictionary<string, float>
        {
            { "recife", 0.30f }, { "geleira", 0.35f }, { "cemiterio", 0.40f },
        };

        /// <summary>
        /// Fonte de ambiente em loop no centro da ilha (amb_&lt;key&gt;), 3D com queda linear: cheia ate ~55 m,
        /// some aos ~200 m (ilha tem Size 60). Funciona com a raiz ainda desativada (toca ao ativar).
        /// </summary>
        public static AudioSource AttachAmbience(Transform root, string key)
        {
            try
            {
                if (!root || string.IsNullOrEmpty(key)) return null;
                var clip = Get("amb_" + key);
                if (!clip) { Plugin.L.LogWarning($"[sons] sem ambiente para a ilha {key}"); return null; }

                var go = new GameObject("ArqAmbience_" + key);
                go.transform.SetParent(root, false);
                go.transform.localPosition = new Vector3(0f, 6f, 0f);
                var src = go.AddComponent<AudioSource>();
                src.clip = clip;
                src.loop = true;
                src.playOnAwake = false;
                src.volume = 0f;
                src.spatialBlend = 1f;
                src.rolloffMode = AudioRolloffMode.Linear;
                src.minDistance = 55f;
                src.maxDistance = 200f;
                src.dopplerLevel = 0f;
                src.spread = 90f;
                src.priority = 64;
                src.outputAudioMixerGroup = AmbienceGroup();

                var amb = go.AddComponent<ArqAmbience>();
                amb.Source = src;
                amb.BaseVolume = AmbVolume.TryGetValue(key, out var v) ? v : 0.35f;
                return src;
            }
            catch (Exception e)
            {
                Plugin.L.LogError($"[sons] ambiente {key}: {e}");
                return null;
            }
        }

        /// <summary>Mesmo grupo do ambiente de ilha do jogo; senao o grupo FX.</summary>
        internal static AudioMixerGroup FxGroup()
        {
            var am = GameInstance();
            if (!am) return null;
            try { return R.Get<AudioMixerGroup>(typeof(AudioManager), am, "_fxGroup"); }
            catch { return null; }
        }

        private static AudioMixerGroup AmbienceGroup()
        {
            var am = GameInstance();
            if (!am) return null;
            try
            {
                var gameAmb = R.Get<AudioSource>(typeof(AudioManager), am, "_islandAmbientSource");
                if (gameAmb && gameAmb.outputAudioMixerGroup) return gameAmb.outputAudioMixerGroup;
            }
            catch { }
            try { return R.Get<AudioMixerGroup>(typeof(AudioManager), am, "_fxGroup"); }
            catch { return null; }
        }

        // ------------------------------------------------------------------ WAV PCM

        private static class Wav
        {
            public static AudioClip Load(string path, string name)
            {
                var b = File.ReadAllBytes(path);
                if (b.Length < 44 || Tag(b, 0) != "RIFF" || Tag(b, 8) != "WAVE")
                    throw new InvalidDataException("nao e RIFF/WAVE");

                int fmt = 0, channels = 0, rate = 0, bits = 0, dataOff = -1, dataLen = 0;
                int p = 12;
                while (p + 8 <= b.Length)
                {
                    var id = Tag(b, p);
                    int len = BitConverter.ToInt32(b, p + 4);
                    int body = p + 8;
                    if (len < 0 || body + len > b.Length) len = b.Length - body; // arquivo truncado/tamanho errado
                    if (id == "fmt ")
                    {
                        fmt = BitConverter.ToUInt16(b, body);
                        channels = BitConverter.ToUInt16(b, body + 2);
                        rate = BitConverter.ToInt32(b, body + 4);
                        bits = BitConverter.ToUInt16(b, body + 14);
                        if (fmt == 0xFFFE && len >= 26) fmt = BitConverter.ToUInt16(b, body + 24); // WAVE_FORMAT_EXTENSIBLE
                    }
                    else if (id == "data")
                    {
                        dataOff = body;
                        dataLen = len;
                        break;
                    }
                    p = body + len + (len & 1);
                }
                if (dataOff < 0 || channels <= 0 || rate <= 0) throw new InvalidDataException("sem fmt/data");
                if (fmt != 1 && fmt != 3) throw new InvalidDataException("formato nao suportado: " + fmt);

                int bps = bits / 8;
                if (bps <= 0) throw new InvalidDataException("bits invalidos: " + bits);
                int total = dataLen / bps;
                int frames = total / channels;
                total = frames * channels;
                if (frames <= 0) throw new InvalidDataException("sem amostras");

                var s = new float[total];
                int o = dataOff;
                if (fmt == 3 && bits == 32)
                    for (int i = 0; i < total; i++, o += 4) s[i] = BitConverter.ToSingle(b, o);
                else if (fmt == 1 && bits == 16)
                    for (int i = 0; i < total; i++, o += 2) s[i] = (short)(b[o] | (b[o + 1] << 8)) / 32768f;
                else if (fmt == 1 && bits == 8)
                    for (int i = 0; i < total; i++, o++) s[i] = (b[o] - 128) / 128f;
                else if (fmt == 1 && bits == 24)
                    for (int i = 0; i < total; i++, o += 3) s[i] = ((b[o] << 8 | b[o + 1] << 16 | b[o + 2] << 24) >> 8) / 8388608f;
                else if (fmt == 1 && bits == 32)
                    for (int i = 0; i < total; i++, o += 4) s[i] = BitConverter.ToInt32(b, o) / 2147483648f;
                else throw new InvalidDataException($"PCM {bits} bits nao suportado");

                var clip = AudioClip.Create(name, frames, channels, rate, false);
                // SetData(float[], int) por reflexao: a sobrecarga com ReadOnlySpan nao compila contra a BCL do jogo
                SetDataM.Invoke(clip, new object[] { s, 0 });
                return clip;
            }

            private static readonly System.Reflection.MethodInfo SetDataM =
                typeof(AudioClip).GetMethod("SetData", new[] { typeof(float[]), typeof(int) });

            private static string Tag(byte[] b, int at) =>
                at + 4 <= b.Length ? System.Text.Encoding.ASCII.GetString(b, at, 4) : "";
        }
    }

    /// <summary>Loop de ambiente da ilha: comeca em ponto aleatorio e abaixa quando o jogador esta em ambiente fechado (como o jogo faz).</summary>
    internal sealed class ArqAmbience : MonoBehaviour
    {
        public AudioSource Source;
        public float BaseVolume = 0.35f;

        private void OnEnable()
        {
            if (!Source || !Source.clip) return;
            Source.volume = 0f;
            Source.timeSamples = UnityEngine.Random.Range(0, Mathf.Max(1, Source.clip.samples - 1));
            Source.Play();
        }

        private void Update()
        {
            if (!Source) return;
            bool on = Player.LocalPlayer && !Player.IsInside;
            float target = on ? BaseVolume : 0f;
            Source.volume = Mathf.MoveTowards(Source.volume, target, Time.deltaTime * BaseVolume); // ~1 s de fade
        }
    }
}
