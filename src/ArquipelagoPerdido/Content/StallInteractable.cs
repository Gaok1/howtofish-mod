using System;
using ArquipelagoPerdido.Util;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Balcão de banca no fluxo de interação do jogo: olhar mostra o texto "Nome [E]" do próprio jogo e contorna as
    /// peças expostas; a tecla de interagir (E) abre o menu da banca.
    /// </summary>
    internal sealed class StallInteractable : Interactable
    {
        private string title, hover;
        private Action open;

        internal static StallInteractable Create(Transform counter, string title, GameObject[] outline, Action open)
        {
            var go = new GameObject("ArqBanca_" + title);
            go.SetActive(false); // o Awake do jogo registra o colisor: tudo pronto antes de ativar
            go.transform.SetParent(counter, false);
            go.transform.localPosition = new Vector3(0, .35f, 0);
            go.layer = LayerMask.NameToLayer("Interactable");
            go.tag = "Interactable";
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(2.4f, 1.1f, 1.3f);
            var stall = go.AddComponent<StallInteractable>();
            stall.title = title;
            stall.open = open;
            R.Set(typeof(Interactable), stall, "_interactCol", box);
            R.Set(typeof(Interactable), stall, "_modelsToOutline", outline ?? new GameObject[0]);
            R.Set(typeof(Interactable), stall, "_textTarget", go.transform);
            go.SetActive(true);
            return stall;
        }

        public override void Hover()
        {
            if (!_isHovering)
            {
                hover = title + "\n" + SpriteManager.GetPickUpInput();
                PlayerUI.SetLookAtText(hover, TextTarget);
            }
            base.Hover();
        }

        public override void UnHover()
        {
            PlayerUI.HideLookAtText(hover);
            base.UnHover();
        }

        public override void Interact(Player player)
        {
            base.Interact(player);
            PlayerUI.HideLookAtText(hover);
            open?.Invoke();
        }
    }
}
