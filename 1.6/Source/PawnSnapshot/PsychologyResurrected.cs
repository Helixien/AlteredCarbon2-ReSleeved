using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace PawnSnapshot;

// The data that only Psychology Resurrected has. It's accessed by name, so the project can be built with either version
// of Psychology. Only use this class when Psychology Resurrected is active.
internal static class PsychologyResurrected
{
    private static readonly AccessTools.FieldRef<object, float> FamilyDrive;
    private static readonly AccessTools.FieldRef<object, Dictionary<Pawn, PregnancyApproach>> PregnancyApproachChoices;
    private static readonly AccessTools.FieldRef<object, Dictionary<int, int>> LastDateTickWith;
    private static readonly AccessTools.FieldRef<object, Dictionary<Pawn, float>> RelevanceValues;
    private static readonly Action<object, int> GenerateFamilyDrive;
    // The property creates the tracker if the pawn doesn't have one yet.
    private static readonly Func<object, object> GetRelevance;

    private static readonly bool Supported;

    static PsychologyResurrected()
    {
        try
        {
            // The delegates aren't virtual, since Harmony can't create virtual ones that take the instance as an object.
            var sexuality = typeof(Psychology.Pawn_SexualityTracker);
            FamilyDrive = sexuality.FieldRefAccess<float>("familyDrive");
            PregnancyApproachChoices = sexuality.FieldRefAccess<Dictionary<Pawn, PregnancyApproach>>("pregnancyApproachChoices");
            GenerateFamilyDrive = AccessTools.MethodDelegate<Action<object, int>>(sexuality.Method("GenerateFamilyDrive"), virtualCall: false);
            LastDateTickWith = typeof(Psychology.Pawn_PsycheTracker).FieldRefAccess<Dictionary<int, int>>("lastDateTickWith");
            // The arguments are passed because Harmony would otherwise count the Func's return type as one of them.
            GetRelevance = AccessTools.MethodDelegate<Func<object, object>>(typeof(Psychology.CompPsychology).PropertyGetter("Relevance"),
                virtualCall: false, delegateArgs: [typeof(object)]);
            RelevanceValues = AccessTools.TypeByName("Psychology.Pawn_RelevanceTracker").FieldRefAccess<Dictionary<Pawn, float>>("values");
            Supported = true;
        }
        catch (Exception ex)
        {
            Log.Error("[PawnSnapshot] Psychology Resurrected has changed, so its family drive, pregnancy approach choices, dates and relevance won't be stored: " + ex);
        }
    }

    public static void Fetch(Pawn pawn, PsychologyData data)
    {
        if (!Supported) return;

        var comp = pawn.TryGetComp<Psychology.CompPsychology>();
        data.familyDrive = FamilyDrive(comp.Sexuality);
        data.pregnancyApproachChoices = PregnancyApproachChoices(comp.Sexuality);
        data.lastDateTickWith = LastDateTickWith(comp.Psyche);
        data.relevance = RelevanceValues(GetRelevance(comp));
    }

    // Called after the pawn's trackers were replaced. The pawn gets the data's dictionaries, so it has to be a copy.
    public static void Set(Pawn pawn, PsychologyData data, PawnRestoreOptions options)
    {
        if (!Supported) return;

        var comp = pawn.TryGetComp<Psychology.CompPsychology>();
        if (data.familyDrive >= 0f)
        {
            FamilyDrive(comp.Sexuality) = data.familyDrive;
        }
        else
        {
            // Not stored in older snapshots or ones from the original mod, and new trackers start without a valid one.
            GenerateFamilyDrive(comp.Sexuality, 0);
        }
        if (options.RestorePregnancyApproaches && data.pregnancyApproachChoices != null)
        {
            PregnancyApproachChoices(comp.Sexuality) = data.pregnancyApproachChoices;
            if (options.ChangeGlobalState)
            {
                SetPartnersChoices(pawn, data.pregnancyApproachChoices);
            }
        }
        if (data.lastDateTickWith != null)
        {
            LastDateTickWith(comp.Psyche) = data.lastDateTickWith;
        }
        // Replaced even if it wasn't stored, since the current values belong to the previous mind.
        RelevanceValues(GetRelevance(comp)) = data.relevance ?? new Dictionary<Pawn, float>();
    }

    // Both partners store the choice, and either one missing it makes the mod choose again.
    private static void SetPartnersChoices(Pawn pawn, Dictionary<Pawn, PregnancyApproach> choices)
    {
        foreach (var choice in choices)
        {
            var partnerChoices = GetChoices(choice.Key);
            if (partnerChoices != null && choice.Key != pawn)
            {
                partnerChoices[pawn] = choice.Value;
            }
        }
    }

    // For when the pawn's mind is replaced. Its partners would otherwise keep their choice for the next mind in this body.
    public static void RemovePartnersChoices(Pawn pawn)
    {
        if (!Supported) return;

        var choices = GetChoices(pawn);
        if (choices is null) return;

        foreach (var partner in choices.Keys)
        {
            if (partner != pawn)
            {
                GetChoices(partner)?.Remove(pawn);
            }
        }
    }

    private static Dictionary<Pawn, PregnancyApproach> GetChoices(Pawn pawn)
    {
        var comp = pawn.TryGetComp<Psychology.CompPsychology>();
        return comp is null ? null : PregnancyApproachChoices(comp.Sexuality);
    }
}