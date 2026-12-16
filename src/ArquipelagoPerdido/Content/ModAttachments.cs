using System.Collections.Generic;
using System.Linq;
using ArquipelagoPerdido.Util;
using HarmonyLib;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// 1.2.3: a loja de acessorios so vende para a arma do mod o que ela mostra e usa. As armas do mod escondem as pecas da
    /// arma base (HideBaseParts), entao mira, laser e cano comprados ficavam invisiveis; e o pente estendido nao faz nada
    /// quando o pente estendido e igual ao normal (Kar 98, Garrucha) ou com o Carregador de mola do arpao.
    /// Attachments.CanAttach vale para a placa da loja (Hover), para a compra (Interact) e para o servidor (SetAttachment).
    /// </summary>
    [HarmonyPatch(typeof(Attachments), nameof(Attachments.CanAttach))]
    internal static class ModAttachments
    {
        private static void Postfix(Attachments __instance, AttachmentInfo info, ref bool __result)
        {
            if (!__result || !__instance || !info) return;
            var it = __instance.GetComponentInParent<Item>();
            var d = it ? ModWeapons.ById(it.ID) : null;
            if (d != null) __result = Allowed(__instance, it, d, info);
        }

        private static bool Allowed(Attachments a, Item it, WeaponDef d, AttachmentInfo info)
        {
            if (info == R.Get<AttachmentInfo>(typeof(Attachments), a, "_extendedMagInfo"))
                return R.Get<int>(typeof(Attachments), a, "_extendedAmmoPerMag") > R.Get<int>(typeof(Attachments), a, "_defaultAmmoPerMag")
                       && !(it.ID == WeaponPowers.Arpao && HarpoonWorkshop.HasMag(it));
            // miras e laser: so o arpao mantem as do jogo a vista (HideBaseParts.KeepSights)
            bool sights = d.Key == "arpao";
            var list = R.Get<List<Sight>>(typeof(Attachments), a, "_sights");
            if (list != null && list.Any(s => s && s.Info == info)) return sights;
            var laser = R.Get<LaserSight>(typeof(Attachments), a, "_laserSight");
            if (laser && laser.Info == info) return sights;
            // canos (compensador, silenciador) e o resto: nenhuma arma do mod mostra
            return false;
        }
    }
}
