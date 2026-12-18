using UnityEngine;

namespace ArquipelagoPerdido.Islands
{
    /// <summary>
    /// O destino marcado na carta do Radar Nautico (botao direito; Backspace apaga), para quem quiser apontar para ele
    /// (a seta do radar pequeno no aviao, a telinha do cockpit). Le o campo 'target' do RadarNautico.Chart; sem o radar
    /// instalado (ou de outra versao) nunca ha destino. O destino e so do jogador local e nao vai para o save.
    /// </summary>
    internal static class RadarDestino
    {
        /// <summary>Ha destino marcado? 'mundo' = ponto no mundo (x, z da marca; y = nivel do mar).</summary>
        internal static bool Tem(out Vector3 mundo)
        {
            var alvo = RadarCarta.Alvo;
            mundo = alvo.HasValue ? new Vector3(alvo.Value.x, ModIslands.WaterY, alvo.Value.y) : Vector3.zero;
            return alvo.HasValue;
        }

        /// <summary>
        /// Rumo (graus a partir do norte, sentido horario, 0-360, como o "ALVO ... 045°" da carta) e distancia em linha
        /// reta (m, no plano) de 'de' ate o destino. Falso sem destino.
        /// </summary>
        internal static bool Rumo(Vector3 de, out float graus, out float metros)
        {
            graus = metros = 0f;
            if (!Tem(out var alvo)) return false;
            var d = new Vector2(alvo.x - de.x, alvo.z - de.z);
            metros = d.magnitude;
            graus = (Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg + 360f) % 360f;
            return true;
        }

        /// <summary>A carta esta aberta agora (com ela aberta o radar do barco esconde a seta).</summary>
        internal static bool CartaAberta => RadarCarta.Aberta;
    }
}
