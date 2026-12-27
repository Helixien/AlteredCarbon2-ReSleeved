using RimWorld;
using System.Collections.Generic;
using Verse;

namespace PawnSnapshot;

// Cooldown and charges of an ability. The cooldown is stored as the tick it ends at, so it keeps running down while
// the mind isn't in a body.
public class AbilityState : IExposable
{
    public bool inCooldown;
    public int cooldownEndTick;
    public int cooldownDuration;
    public int charges;
    public int lastCastTick = -99999;

    public static Dictionary<AbilityDef, AbilityState> CaptureAll(List<Ability> abilities)
    {
        if (abilities.NullOrEmpty())
        {
            return null;
        }
        var states = new Dictionary<AbilityDef, AbilityState>();
        foreach (var ability in abilities)
        {
            // Its def came from a mod that was removed.
            if (ability?.def is null)
            {
                continue;
            }
            states[ability.def] = new AbilityState
            {
                inCooldown = ability.inCooldown,
                cooldownEndTick = ability.cooldownEndTick,
                cooldownDuration = ability.cooldownDuration,
                charges = ability.charges,
                lastCastTick = ability.lastCastTick
            };
        }
        return states;
    }

    public static void ApplyAll(Dictionary<AbilityDef, AbilityState> states, List<Ability> abilities)
    {
        if (states is null || abilities is null)
        {
            return;
        }
        foreach (var ability in abilities)
        {
            if (ability?.def != null && states.TryGetValue(ability.def, out var state))
            {
                state.ApplyTo(ability);
            }
        }
    }

    // Only applies the states of abilities with one of the given defs.
    public static void ApplyAll(Dictionary<AbilityDef, AbilityState> states, List<Ability> abilities, List<AbilityDef> defs)
    {
        if (defs != null)
        {
            ApplyAll(states, abilities?.FindAll(x => x?.def != null && defs.Contains(x.def)));
        }
    }

    private void ApplyTo(Ability ability)
    {
        ability.inCooldown = inCooldown;
        ability.cooldownEndTick = cooldownEndTick;
        ability.cooldownDuration = cooldownDuration;
        ability.lastCastTick = lastCastTick;
        if (ability.UsesCharges)
        {
            ability.charges = charges;
        }
    }

    public void ExposeData()
    {
        Scribe_Values.Look(ref inCooldown, "inCooldown");
        Scribe_Values.Look(ref cooldownEndTick, "cooldownEndTick");
        Scribe_Values.Look(ref cooldownDuration, "cooldownDuration");
        Scribe_Values.Look(ref charges, "charges");
        Scribe_Values.Look(ref lastCastTick, "lastCastTick", -99999);
    }
}