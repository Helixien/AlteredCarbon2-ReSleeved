using System.Collections.Generic;
using System.Linq;
using PawnSnapshot;
using RimWorld;
using UnityEngine;
using Verse;

namespace AlteredCarbon;

// The changes made in the stack editor. Values that weren't changed are left at null (or their default), so that
// applying the edits doesn't affect them.
public class StackEdits : IExposable
{
    private const float CertaintyNotChanged = -1f;

    private Name name;
    private Gender originalGender;
    private BackstoryDef childhood;
    private BackstoryDef adulthood;
    private Faction faction;
    private bool? recruitable;
    private Ideo ideo;
    private float certainty = CertaintyNotChanged;
    private List<Trait> addedTraits = new();
    private List<Trait> removedTraits = new();
    private Dictionary<SkillDef, int> skillLevels = new();
    private Dictionary<SkillDef, Passion> skillPassions = new();

    public StackEdits()
    {
    }

    public StackEdits(NeuralData original, NeuralData edited)
    {
        if (edited.name.ToStringFull != original.name.ToStringFull)
        {
            name = edited.name;
        }
        if (edited.OriginalGender != original.OriginalGender)
        {
            originalGender = edited.OriginalGender;
        }
        if (edited.childhood != original.childhood)
        {
            childhood = edited.childhood;
        }
        if (edited.adulthood != original.adulthood)
        {
            adulthood = edited.adulthood;
        }
        if (edited.Faction != original.Faction)
        {
            faction = edited.Faction;
        }
        if (edited.recruitable != original.recruitable)
        {
            recruitable = edited.recruitable;
        }
        if (edited.ideo != original.ideo)
        {
            ideo = edited.ideo;
        }
        if (Mathf.Approximately(edited.certainty, original.certainty) is false)
        {
            certainty = edited.certainty;
        }
        addedTraits.AddRange(edited.traits.Where(x => ContainsTrait(original.traits, x) is false).Select(static x => x.CopyTrait()));
        removedTraits.AddRange(original.traits.Where(x => ContainsTrait(edited.traits, x) is false).Select(static x => x.CopyTrait()));
        foreach (var skill in edited.skills)
        {
            var originalSkill = original.skills.FirstOrDefault(x => x.def == skill.def);
            if (originalSkill == null)
            {
                continue;
            }
            if (skill.levelInt != originalSkill.levelInt)
            {
                skillLevels[skill.def] = skill.levelInt;
            }
            if (skill.passion != originalSkill.passion)
            {
                skillPassions[skill.def] = skill.passion;
            }
        }
    }

    public void ApplyTo(NeuralData data)
    {
        if (name != null)
        {
            data.name = name;
        }
        if (originalGender != Gender.None)
        {
            data.OriginalGender = originalGender;
        }
        if (childhood != null)
        {
            data.childhood = childhood;
        }
        if (adulthood != null)
        {
            data.adulthood = adulthood;
        }
        // The faction and ideoligion could've been removed since the edit was ordered.
        if (faction != null && faction != data.Faction && Find.FactionManager.AllFactionsListForReading.Contains(faction))
        {
            data.isFactionLeader = false;
            data.Faction = faction;
        }
        if (recruitable != null)
        {
            data.recruitable = recruitable.Value;
        }
        if (ideo != null && ideo != data.ideo && Find.IdeoManager.IdeosListForReading.Contains(ideo))
        {
            data.ChangeIdeo(ideo, data.certainty);
        }
        if (certainty >= 0f)
        {
            data.certainty = certainty;
        }
        data.traits.RemoveAll(x => ContainsTrait(removedTraits, x));
        foreach (var trait in addedTraits)
        {
            // The pawn could've gained the same trait since then, possibly with a different degree.
            data.traits.RemoveAll(x => x.def == trait.def);
            data.traits.Add(trait.CopyTrait());
        }
        foreach (var skill in data.skills)
        {
            if (skillLevels.TryGetValue(skill.def, out var level))
            {
                skill.levelInt = level;
            }
            if (skillPassions.TryGetValue(skill.def, out var passion))
            {
                skill.passion = passion;
            }
        }
    }

    private static bool ContainsTrait(List<Trait> traits, Trait trait)
    {
        return traits.Any(x => x.def == trait.def && x.degree == trait.degree);
    }

    public void ExposeData()
    {
        Scribe_Deep.Look(ref name, "name");
        Scribe_Values.Look(ref originalGender, "originalGender");
        Scribe_Defs.Look(ref childhood, "childhood");
        Scribe_Defs.Look(ref adulthood, "adulthood");
        Scribe_References.Look(ref faction, "faction");
        Scribe_Values.Look(ref recruitable, "recruitable");
        Scribe_References.Look(ref ideo, "ideo");
        Scribe_Values.Look(ref certainty, "certainty", CertaintyNotChanged);
        Scribe_Collections.Look(ref addedTraits, "addedTraits", LookMode.Deep);
        Scribe_Collections.Look(ref removedTraits, "removedTraits", LookMode.Deep);
        Scribe_Collections.Look(ref skillLevels, "skillLevels", LookMode.Def, LookMode.Value);
        Scribe_Collections.Look(ref skillPassions, "skillPassions", LookMode.Def, LookMode.Value);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            addedTraits ??= new();
            removedTraits ??= new();
            addedTraits.RemoveAll(static x => x?.def == null);
            removedTraits.RemoveAll(static x => x?.def == null);
            skillLevels ??= new();
            skillPassions ??= new();
        }
    }
}