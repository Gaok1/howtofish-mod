using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Sem luneta o jogo atira pelo FirePoint.forward do modelo (Weapon.Shoot). As armas do mod tem pose nova no osso
    /// Gun, entao o cano desviava da mira (garrucha 6, canhao 10, escopeta 15 graus). Para quem segura (cliente local),
    /// depois da animacao, o FirePoint passa a apontar para o que o centro da tela mostra. Weapon.Shoot roda no Update
    /// do quadro seguinte, antes da animacao mexer no osso, entao usa esta direcao.
    /// </summary>
    internal sealed class AimConverge : MonoBehaviour
    {
        private Weapon _w;

        private void Awake() => _w = GetComponent<Weapon>();

        private void LateUpdate()
        {
            if (!_w || !_w.Holder || _w.IsInInventory || !_w.Holder.Owner.IsLocalClient) return;
            var fp = _w.Attachments ? _w.Attachments.FirePoint : null;
            var cam = _w.Holder.Camera ? _w.Holder.Camera.CamTransform : null;
            if (!fp || !cam) return;
            var from = cam.position + cam.forward * 0.6f; // passa da propria arma/mao
            var aim = Physics.Raycast(from, cam.forward, out var h, 300f, GameInfo.ProjectileHitLayer, QueryTriggerInteraction.Ignore)
                ? h.point : cam.position + cam.forward * 150f;
            var d = aim - fp.position;
            if (d.sqrMagnitude > 0.25f) fp.rotation = Quaternion.LookRotation(d, cam.up);
        }
    }
}
