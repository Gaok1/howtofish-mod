using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// 1.2.4: onde ficam os nos de coleta fixos, no espaco local da ilha (a raiz da ilha fica na linha d'agua, sem
    /// rotacao; x e z iguais aos do .htfm). Sem o jogo aberto para medir com o 'where' na ponte, as posicoes saem da
    /// geometria: os scripts blender/islands/{recife,cemiterio}.py e a malha exportada (assets/models/island_*.htfm,
    /// eixo Unity = Blender (x, z, y)). O QA em jogo (qa_tempero_coral / qa_tempero_pimenta) loga a posicao real de cada
    /// no e confere se ele assenta no chao (coral) ou no topo do mastro (pimenteira).
    /// </summary>
    internal static class SpiceSpots
    {
        // ------------------------------------------------------------------ Recife: cabecas de coral

        /// <summary>
        /// As 3 cabecas de coral, no talude externo do atol, 1 m para dentro da borda da malha.
        ///
        /// Como foi achado: o recife.py monta o fundo em aneis em volta do centro da lagoa (LC = (4, 8)); o ultimo anel
        /// (reach(a, 11,6)) fica a -4,06 m e ali a malha acaba (mar aberto, sem chao). Fora o circulo da Jamanta (-5,07 m,
        /// arena do chefe, fora de cogitacao), nao existe fundo de 6-8 m na ilha: o mais fundo e este talude, com ~26 graus.
        /// Um raio vertical contra os triangulos com colisor do island_recife.htfm, em cada direcao, achou a borda; o
        /// ponto fica 1 m para dentro dela, o chao no centro foi medido no mesmo raio e o modelo assenta 5 cm abaixo dele
        /// (pedido do modelador). Nenhum outro colisor (loja, trapiche, cabeco) a menos de 3 m.
        ///  [0] leste, direcao -20 graus a partir da lagoa: chao -3,572 m
        ///  [1] noroeste, 130 graus (entre o morro de coral fossil e o circulo da Jamanta): chao -3,629 m
        ///  [2] sudoeste, -150 graus (longe do cais e da praca): chao -3,590 m
        /// QA em jogo: profundidade de ~3,6 m (o spec pede 6-8 m, que a malha nao tem), o coral sem flutuar nem afundar
        /// no talude, e o brilho visivel da superficie.
        /// </summary>
        internal static readonly Vector3[] Coral =
        {
            new Vector3(38.769f, -3.622f, -4.655f),
            new Vector3(-17.398f, -3.679f, 33.502f),
            new Vector3(-36.946f, -3.640f, -15.640f),
        };

        /// <summary>Normal do talude em cada coral (plano ajustado a 32 pontos do chao num raio de 0,8 m): o coral deita com ele.</summary>
        internal static readonly Vector3[] CoralUp =
        {
            new Vector3(0.449f, 0.892f, -0.044f),
            new Vector3(-0.067f, 0.892f, 0.447f),
            new Vector3(-0.438f, 0.895f, -0.090f),
        };

        /// <summary>
        /// Giro de cada coral (graus em Y, antes de deitar no talude): a toca_1 (rotY 136,7 no modelo) fica virada para
        /// fora do atol, talude abaixo, e a moreia dela sai para a agua aberta.
        /// </summary>
        internal static readonly float[] CoralYaw = { -26.7f, -176.7f, 103.3f };

        // ------------------------------------------------------------------ Cemiterio: topo do mastro

        /// <summary>
        /// Centro da tampa do topo do mastro do Santa Bruma (o naufragio grande, "porao aberto"), onde fica a origem da
        /// pimenteira.
        ///
        /// Como foi achado: no cemiterio.py, wreck("Santa Bruma...", Frame((-36,-5,.54), (7,-6,50))) monta o mastro com
        /// rod(hull, mast=(-2,25; ,88; ,4), peak=(-3,43; 1,12; 10,35), .35, end=.18). O peak passado pelo Frame (Euler XYZ
        /// em graus) e trocado para o eixo do Unity da (-38,777; 10,534; -8,543); conferi na malha do island_cemiterio.htfm:
        /// 8 vertices a 0,180 m desse ponto (o anel do raio final do mastro). E o mesmo mastro que o qa_tempero_riscos (b)
        /// acha pelo vertice mais alto (a ponta do tarugo, (-38,9; 11,06; -8,69)).
        /// QA em jogo: a moita sobre o topo, as raizes descendo pela madeira e as pimentas ao alcance do E de quem chega
        /// pela corda do arpao.
        /// </summary>
        internal static readonly Vector3 Mast = new Vector3(-38.777f, 10.534f, -8.543f);

        /// <summary>Eixo do mastro (do pe ao topo), ~14 graus fora da vertical: a moita deita com ele e as raizes abracam a madeira.</summary>
        internal static readonly Vector3 MastAxis = new Vector3(-0.067f, 0.971f, -0.231f);

        /// <summary>
        /// Giro da moita (graus em Y). O tarugo de carvalho que sai do topo (timber 10,22 -> 10,85 no cemiterio.py) vai
        /// atravessar a moita de qualquer jeito; com 90 graus ele passa no vao entre duas pimentas. Busca de 5 em 5 graus
        /// pela maior folga entre o eixo do tarugo e cada pimenta pendurada: 0,31 m de centro a centro (0,14 m de folga
        /// real), contra 0,23 m sem giro.
        /// </summary>
        internal const float MastYaw = 90f;
    }
}
