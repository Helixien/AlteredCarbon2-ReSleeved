using System.Collections.Generic;
using VEF.Abilities;
using Verse;

namespace PawnSnapshot;

// Cooldown and autocast setting of a VEF ability. The cooldown is stored as the tick it ends at, the same as in VEF.
public class VEAbilityState : IExposable
{
    public int cooldown;
    public bool autoCast;

    public static Dictionary<AbilityDef, VEAbilityState> CaptureAll(List<Ability> abilities)
    {
        if (abilities.NullOrEmpty())
        {
            return null;
        }
        var states = new Dictionary<AbilityDef, VEAbilityState>();
        foreach (var ability in abilities)
        {
            // Its def came from a mod that was removed.
            if (ability?.def is null)
            {
                continue;
            }
            states[ability.def] = new VEAbilityState { cooldown = ability.cooldown, autoCast = ability.autoCast };
        }
        return states;
    }

    // Only applies the states of abilities with one of the given defs.
    public static void ApplyAll(Dictionary<AbilityDef, VEAbilityState> states, List<Ability> abilities, List<AbilityDef> defs)
    {
        if (states is null || abilities is null || defs is null)
        {
            return;
        }
        foreach (var ability in abilities)
        {
            if (ability?.def != null && states.TryGetValue(ability.def, out var state) && defs.Contains(ability.def))
            {
                ability.cooldown = state.cooldown;
                ability.autoCast = state.autoCast;
            }
        }
    }

    public void ExposeData()
    {
        Scribe_Values.Look(ref cooldown, "cooldown");
        Scribe_Values.Look(ref autoCast, "autoCast");
    }
}