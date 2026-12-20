using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RimWorld;
using Verse;

namespace PawnSnapshot;

// Abilities that belong to a race's body rather than to a pawn's mind, so they stay with the body.
// Built at startup, since the sleeve customization window temporarily changes the race of pawn kinds.
[StaticConstructorOnStartup]
public static class RacialAbilities
{
    private static readonly Dictionary<ThingDef, HashSet<AbilityDef>> abilitiesByRace = new();

    // Abilities that every pawn kind of a race has. One that only some of them have can belong to a role.
    private static readonly Dictionary<ThingDef, HashSet<AbilityDef>> sharedKindAbilitiesByRace = new();

    private static readonly bool alienRacesActive = ModLister.AnyModActiveNoSuffix(["erdelf.HumanoidAlienRaces"]);

    static RacialAbilities()
    {
        AddPawnKindAbilities();
        if (alienRacesActive)
            AddAlienRaceAbilities();
    }

    public static bool IsRacialAbility(ThingDef race, AbilityDef ability)
    {
        return abilitiesByRace.TryGetValue(race, out var abilities) && abilities.Contains(ability);
    }

    // Grants a new body the abilities of its race, which are otherwise only granted to pawns made by PawnGenerator.
    public static void GrantTo(Pawn pawn)
    {
        if (sharedKindAbilitiesByRace.TryGetValue(pawn.def, out var abilities))
        {
            foreach (var ability in abilities)
                pawn.abilities.GainAbility(ability);
        }
        if (alienRacesActive)
            GrantAlienRaceAbilities(pawn);
    }

    // Only called when HAR is active, since it uses HAR's types. Rolls the chances like HAR does for generated pawns.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void GrantAlienRaceAbilities(Pawn pawn)
    {
        var entries = (pawn.def as AlienRace.ThingDef_AlienRace)?.alienRace?.generalSettings?.abilities;
        if (entries is null)
            return;

        foreach (var entry in entries)
        {
            foreach (var ability in entry.Select(pawn))
                pawn.abilities.GainAbility(ability);
        }
    }

    // Some alien races grant their abilities through their pawn kinds. A human pawn kind's abilities
    // come from the pawn's role instead, and psycasts are always learned, so neither is racial.
    private static void AddPawnKindAbilities()
    {
        foreach (var kindDef in DefDatabase<PawnKindDef>.AllDefs)
        {
            if (kindDef is CreepJoinerFormKindDef || kindDef.race?.race is null || kindDef.race == ThingDefOf.Human || !kindDef.RaceProps.Humanlike)
                continue;

            var kindAbilities = new HashSet<AbilityDef>();
            if (kindDef.abilities != null)
            {
                foreach (var ability in kindDef.abilities)
                {
                    if (ability is { IsPsycast: false })
                    {
                        kindAbilities.Add(ability);
                        Add(kindDef.race, ability);
                    }
                }
            }

            if (sharedKindAbilitiesByRace.TryGetValue(kindDef.race, out var sharedAbilities))
                sharedAbilities.IntersectWith(kindAbilities);
            else
                sharedKindAbilitiesByRace[kindDef.race] = kindAbilities;
        }
    }

    // Only called when HAR is active, since it uses HAR's types.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void AddAlienRaceAbilities()
    {
        foreach (var race in DefDatabase<AlienRace.ThingDef_AlienRace>.AllDefs)
        {
            var abilities = race.alienRace?.generalSettings?.abilities;
            if (abilities is null)
            {
                continue;
            }
            // An entry can hold an ability, a list of options to pick from, or both.
            var entries = new Stack<AlienRace.AlienChanceEntry<AbilityDef>>(abilities);
            while (entries.Count > 0)
            {
                var entry = entries.Pop();
                if (entry.entry != null)
                    Add(race, entry.entry);
                if (entry.options != null)
                {
                    foreach (var option in entry.options)
                        entries.Push(option);
                }
            }
        }
    }

    private static void Add(ThingDef race, AbilityDef ability)
    {
        if (!abilitiesByRace.TryGetValue(race, out var abilities))
            abilitiesByRace[race] = abilities = [];
        abilities.Add(ability);
    }
}