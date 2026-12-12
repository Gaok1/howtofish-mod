using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Raiz inativa que nao e destruida (DontDestroyOnLoad): prefabs clonados do mod moram aqui.
    /// Filhos de um objeto inativo nao rodam Awake/Start ate serem instanciados em outro lugar.
    /// </summary>
    internal static class Holder
    {
        private static Transform _root;

        public static Transform Root
        {
            get
            {
                if (_root) return _root;
                var go = new GameObject("ArquipelagoPerdido.Holder");
                go.SetActive(false);
                Object.DontDestroyOnLoad(go);
                go.hideFlags = HideFlags.HideAndDontSave;
                _root = go.transform;
                return _root;
            }
        }

        public static T Clone<T>(T original, string name) where T : Object
        {
            var c = Object.Instantiate(original, Root);
            c.name = name;
            return c;
        }
    }

    /// <summary>
    /// Copia NPCs, lojas, caca-niquel, roleta e o ninho do albatroz das ilhas do jogo.
    /// No menu, carrega a cena da ilha 4 (e da 2) por um instante, clona o "IslandHolder" para o Holder e descarrega.
    /// Na cena so ha MonoBehaviours (nada de rede); os roots sao desligados antes do Start.
    /// </summary>
    internal static class Templates
    {
        public static bool Ready { get; private set; }
        public static bool Loading { get; private set; }
        private static readonly Dictionary<int, Transform> Islands = new Dictionary<int, Transform>();

        /// <summary>Ilhas do jogo usadas como molde (indice de build).</summary>
        private static readonly int[] Sources = { 4, 2, 5, 3 };

        public static Transform Island(int buildIndex) => Islands.TryGetValue(buildIndex, out var t) ? t : null;

        public static IEnumerator Capture()
        {
            if (Ready || Loading) yield break;
            Loading = true;
            foreach (var bi in Sources)
            {
                Scene loaded = default;
                void OnLoaded(Scene s, LoadSceneMode m)
                {
                    if (s.buildIndex != bi) return;
                    loaded = s;
                    try { Grab(s, bi); }
                    catch (Exception e) { Plugin.L.LogError($"[templates] falha ao copiar a ilha {bi}: {e}"); }
                }
                SceneManager.sceneLoaded += OnLoaded;
                var op = SceneManager.LoadSceneAsync(bi, LoadSceneMode.Additive);
                yield return op;
                SceneManager.sceneLoaded -= OnLoaded;
                if (loaded.IsValid() && loaded.isLoaded)
                    yield return SceneManager.UnloadSceneAsync(loaded);
            }
            Loading = false;
            Ready = Islands.Count > 0;
            Plugin.L.LogInfo($"[templates] prontos: {Islands.Count} ilha(s) copiada(s)");
        }

        private static void Grab(Scene s, int bi)
        {
            Transform holder = null;
            foreach (var r in s.GetRootGameObjects())
            {
                if (r.name == "IslandHolder") holder = r.transform;
                r.SetActive(false);
            }
            if (!holder) { Plugin.L.LogWarning($"[templates] ilha {bi} sem IslandHolder"); return; }
            var copy = Object.Instantiate(holder.gameObject, Holder.Root);
            copy.name = "Template_Island" + bi;
            copy.SetActive(true); // ativo dentro do Holder inativo: clones feitos depois nascem ativos
            Islands[bi] = copy.transform;
        }

        /// <summary>Procura um filho pelo caminho ("ShopItems/Hot Dog (Purchasable)") ou, se nao achar, pelo nome em qualquer nivel.</summary>
        public static Transform Find(string path)
        {
            foreach (var kv in Islands)
            {
                var t = kv.Value.Find(path);
                if (t) return t;
            }
            var name = path.Contains("/") ? path.Substring(path.LastIndexOf('/') + 1) : path;
            foreach (var kv in Islands)
            {
                var t = FindDeep(kv.Value, name);
                if (t) return t;
            }
            return null;
        }

        public static T FindComponent<T>(Func<T, bool> pred = null) where T : Component
        {
            foreach (var kv in Islands)
            {
                foreach (var c in kv.Value.GetComponentsInChildren<T>(true))
                    if (pred == null || pred(c)) return c;
            }
            return null;
        }

        public static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            for (int i = 0; i < t.childCount; i++)
            {
                var r = FindDeep(t.GetChild(i), name);
                if (r) return r;
            }
            return null;
        }
    }
}
