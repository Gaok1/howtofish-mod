using System;
using System.Collections.Generic;
using System.Linq;
using ArquipelagoPerdido.Util;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Carregador de mola do arpao (1.2.3, melhoria da Oficina). O modelo traz as pecas do carregador em renderers
    /// proprios (ModWeapons.ApplyRigged) e um osso novo, Ferrolho, filho de Gun. Por instancia, conforme a melhoria:
    ///  - troca os clipes Reload/ReloadLast/Inspect pelos do carregador (ReloadMag/ReloadLastMag/InspectMag) e os sons
    ///    deles, sem mexer na logica do jogo, que continua tocando os clipes pelo nome de sempre;
    ///  - mostra a culatra aberta no lugar do cano fechado, o ferrolho, a caixa, o trinco e o puxador;
    ///  - mostra as reservas e a variante da mola pela municao e pelos eventos do clipe que esta tocando
    ///    (feed/chamber/take/mag_add, lidos do anim.json), sem depender de evento do Animation.
    /// </summary>
    internal sealed class HarpoonMag : MonoBehaviour
    {
        internal const string Key = "arpao";

        [SerializeField] private Item _item;
        [SerializeField] private Weapon _weapon;
        [SerializeField] private Animation _anim;
        [SerializeField] private Transform _ferrolho;
        [SerializeField] private Renderer _cano, _inHand;
        [SerializeField] private List<Renderer> _magParts = new List<Renderer>();
        [SerializeField] private Renderer[] _rounds = new Renderer[3];
        [SerializeField] private Renderer[] _followers = new Renderer[4];
        [SerializeField] private AnimationClip _baseReload, _baseReloadLast, _baseInspect, _magReload, _magReloadLast, _magInspect;

        private int _applied = -1;
        private AudioSequence _seqReload, _seqReloadLast, _seqInspect;
        private string _clip;
        private int _r0;

        // ------------------------------------------------------------------ montagem (no prefab)

        /// <summary>Cria o osso Ferrolho (filho de Gun, local identidade). Antes de WeaponAnims.Apply.</summary>
        internal static void AddBone(Item it)
        {
            var baseMesh = R.Get<Mesh>(typeof(Item), it, "_mesh");
            var main = it.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(s => s.sharedMesh == baseMesh);
            var gun = main ? main.bones.FirstOrDefault(b => b && b.name == "Gun") : null;
            if (!gun) { Plugin.L.LogWarning("[carregador] osso Gun nao achado: ferrolho fica parado"); return; }
            if (gun.Find("Ferrolho")) return;
            var f = new GameObject("Ferrolho").transform;
            f.SetParent(gun, false);
            f.localPosition = Vector3.zero;
            f.localRotation = Quaternion.identity;
            f.localScale = Vector3.one;
        }

        internal static void Setup(Item it, List<SkinnedMeshRenderer> parts)
        {
            if (parts.Count == 0) { Plugin.L.LogWarning("[carregador] modelo sem as pecas do carregador"); return; }
            var c = it.gameObject.GetComponent<HarpoonMag>() ?? it.gameObject.AddComponent<HarpoonMag>();
            c._item = it;
            c._weapon = it.GetComponentInChildren<Weapon>(true);
            c._anim = it.GetComponentInChildren<Animation>(true);
            c._ferrolho = it.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Ferrolho");
            Renderer Part(string name) => parts.FirstOrDefault(p => p.name == HideBaseParts.PartPrefix + "weapon_arpao_" + name);
            c._cano = Part("cano");
            c._inHand = Part("mag_in_hand");
            c._magParts = new[] { "mag_cano", "mag_ferrolho", "mag_box", "mag_gate", "mag_pull" }.Select(Part).Where(r => r).ToList();
            c._rounds = Enumerable.Range(1, 3).Select(i => Part("mag_round_" + i)).ToArray();
            c._followers = Enumerable.Range(0, 4).Select(i => Part("mag_follower_" + i)).ToArray();
            if (c._anim)
            {
                c._baseReload = c._anim.GetClip("Reload");
                c._baseReloadLast = c._anim.GetClip("ReloadLast");
                c._baseInspect = c._anim.GetClip("Inspect");
                c._magReload = c._anim.GetClip("ReloadMag");
                c._magReloadLast = c._anim.GetClip("ReloadLastMag");
                c._magInspect = c._anim.GetClip("InspectMag");
            }
            // prefab: tudo do carregador escondido ate a instancia ver a melhoria
            foreach (var r in parts) r.forceRenderingOff = true;
            if (c._cano) c._cano.forceRenderingOff = false;
            Plugin.L.LogInfo($"[carregador] {parts.Count} pecas, ferrolho {(c._ferrolho ? "ok" : "AUSENTE")}, clipes do carregador {(c._magReload && c._magReloadLast && c._magInspect ? "ok" : "AUSENTES")}");
        }

        // ------------------------------------------------------------------ por quadro

        private void LateUpdate()
        {
            if (!_item || !_anim) return;
            bool mag = HarpoonWorkshop.HasMag(_item) && _magReload && _magReloadLast;
            if (_applied != (mag ? 1 : 0) && !_anim.IsPlaying("Reload") && !_anim.IsPlaying("ReloadLast") && !_anim.IsPlaying("Inspect"))
                Apply(mag);

            string playing = null;
            foreach (var n in new[] { "Fire", "ReloadLast", "Reload", "Inspect" })
                if (_anim.IsPlaying(n)) { playing = n; break; }

            // o Ferrolho so tem chave nos clipes novos; o Animation legado deixa o osso onde o ultimo clipe largou
            // com a gatling montada ou trocando, os clipes dela mexem no ferrolho
            if (_ferrolho && !HarpoonGatling.IsActive(_item) && (playing == null || (!mag && playing != "Fire")))
            {
                _ferrolho.localPosition = Vector3.zero;
                _ferrolho.localRotation = Quaternion.identity;
            }
            // o jogo liga e desliga os renderers do item (inventario, troca de arma): a escolha das pecas vale todo quadro
            if (_cano) _cano.forceRenderingOff = _applied == 1;
            foreach (var p in _magParts) if (p) p.forceRenderingOff = _applied != 1;
            if (_applied != 1) return;

            int ammo = _weapon ? _weapon.Ammo : 0;
            if (playing != _clip)
            {
                _clip = playing;
                _r0 = playing == "Fire" ? Mathf.Clamp(ammo, 0, 3) : Mathf.Clamp(ammo - 1, 0, 3);
            }
            int r = Mathf.Clamp(ammo - 1, 0, 3);
            bool hideTop = false, hand = false;
            if (playing != null)
            {
                float t = _anim[playing] ? _anim[playing].time : 0f;
                switch (playing)
                {
                    case "Fire": r = Walk("Fire", t, _r0, ref hideTop, ref hand); break;
                    case "ReloadLast": r = Walk("ReloadLastMag", t, 0, ref hideTop, ref hand); break;
                    case "Reload": r = Walk("ReloadMag", t, _r0, ref hideTop, ref hand); break;
                }
            }
            for (int i = 0; i < _rounds.Length; i++)
                if (_rounds[i]) _rounds[i].forceRenderingOff = i >= r || (i == 0 && hideTop);
            for (int k = 0; k < _followers.Length; k++)
                if (_followers[k]) _followers[k].forceRenderingOff = k != r;
            if (_inHand) _inHand.forceRenderingOff = !hand;
        }

        /// <summary>Reservas no instante t do clipe, partindo de r0, pelos eventos do anim.json.</summary>
        private static int Walk(string clip, float t, int r0, ref bool hideTop, ref bool hand)
        {
            int r = r0;
            if (!WeaponAnims.Events.TryGetValue((Key, clip), out var evs)) return r;
            foreach (var (et, name) in evs)
            {
                if (et > t) break;
                switch (name)
                {
                    case "take": hand = true; break;
                    case "mag_add": hand = false; r = Mathf.Min(3, r + 1); break;
                    case "feed": hideTop = true; break;
                    case "chamber": hideTop = false; r = Mathf.Max(0, r - 1); break;
                }
            }
            return r;
        }

        private void Apply(bool mag)
        {
            _applied = mag ? 1 : 0;
            if (_cano) _cano.forceRenderingOff = mag;
            foreach (var p in _magParts) if (p) p.forceRenderingOff = !mag;
            if (!mag)
            {
                foreach (var p in _rounds) if (p) p.forceRenderingOff = true;
                foreach (var p in _followers) if (p) p.forceRenderingOff = true;
                if (_inHand) _inHand.forceRenderingOff = true;
            }
            SetClip("Reload", mag ? _magReload : _baseReload);
            SetClip("ReloadLast", mag ? _magReloadLast : _baseReloadLast);
            SetClip("Inspect", mag && _magInspect ? _magInspect : _baseInspect);
            try
            {
                if (_weapon)
                {
                    if (_seqReload == null)
                    {
                        _seqReload = R.Get<AudioSequence>(typeof(Weapon), _weapon, "_reloadAudioSeq");
                        _seqReloadLast = R.Get<AudioSequence>(typeof(Weapon), _weapon, "_reloadLastAudioSeq");
                        _seqInspect = R.Get<AudioSequence>(typeof(Tool), _weapon, "_inspectAudioSeq");
                    }
                    R.Set(typeof(Weapon), _weapon, "_reloadAudioSeq", mag ? Seq("ReloadMag", _seqReload) : _seqReload);
                    R.Set(typeof(Weapon), _weapon, "_reloadLastAudioSeq", mag ? Seq("ReloadLastMag", _seqReloadLast) : _seqReloadLast);
                    R.Set(typeof(Tool), _weapon, "_inspectAudioSeq", mag ? Seq("InspectMag", _seqInspect) : _seqInspect);
                }
            }
            catch (Exception e) { Plugin.L.LogWarning("[carregador] sons: " + e.Message); }
        }

        private static AudioSequence Seq(string clip, AudioSequence fallback) =>
            WeaponAnims.ExtraSeqs.TryGetValue((Key, clip), out var s) ? s : fallback;

        private void SetClip(string state, AnimationClip clip)
        {
            if (!clip) return;
            var st = _anim[state];
            if (st && st.clip == clip) return;
            if (st) _anim.RemoveClip(state);
            _anim.AddClip(clip, state);
        }
    }
}
