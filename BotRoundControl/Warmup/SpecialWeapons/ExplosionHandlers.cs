using Footprinting;
using PlayerStatsSystem;
using UnityEngine;

namespace SCPSLBot.Warmup.SpecialWeapons;

internal static class ExplosionHandlers
{
    /// <summary>
    /// 15.0's handler takes the victim's footprint and applies the victim's vest; 14.2.9's has no victim
    /// parameter and applies the attacker's vest.
    /// </summary>
    internal static ExplosionDamageHandler Create(Footprint attacker, Footprint victim, Vector3 force, float damage,
        int armorPenetration, ExplosionType explosionType) =>
#if SCPSL_COMPAT14
        new(attacker, force, damage, armorPenetration, explosionType);
#else
        new(attacker, victim, force, damage, armorPenetration, explosionType);
#endif
}
