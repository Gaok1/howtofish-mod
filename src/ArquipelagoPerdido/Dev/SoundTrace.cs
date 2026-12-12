using System.Globalization;
using ArquipelagoPerdido.Util;
using HarmonyLib;
using UnityEngine;

namespace ArquipelagoPerdido.Dev
{
    /// <summary>
    /// So para teste (DevBridge "sndlog on"): registra cada som tocado pelo AudioManager com o clipe que a arma da mao
    /// esta tocando naquele instante e em que segundo dele, e se o som existe no dicionario do jogo.
    /// </summary>
    [HarmonyPatch(typeof(AudioManager), "PlayClip")]
    internal static class SoundTrace
    {
        public static bool On;

        static void Prefix(string clip, float volume)
        {
            if (!On || string.IsNullOrEmpty(clip)) return;
            string anim = "-";
            var p = Player.LocalPlayer;
            var h = p ? p.Holding.HeldItem : null;
            var an = h ? h.GetComponentInChildren<Animation>(true) : null;
            if (an)
                foreach (AnimationState st in an)
                    if (an.IsPlaying(st.name) && st.name != "Idle") { anim = st.name + "@" + st.time.ToString("0.00", CultureInfo.InvariantCulture) + "s"; break; }
            bool known = false;
            try { known = R.Get<System.Collections.Generic.Dictionary<string, AudioClip>>(typeof(AudioManager), null, "_realClips")?.ContainsKey(clip) ?? false; }
            catch { }
            DevBridge.Trace($"  [som] {Time.time:0.00} {clip} vol={volume:0.00} anim={anim}{(known ? "" : " (NAO REGISTRADO)")}");
        }
    }
}
