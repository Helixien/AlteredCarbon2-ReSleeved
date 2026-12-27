using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using Verse;

namespace PawnSnapshot;

// Everything except the alien meat timer belongs to the body. HAR makes every humanlike race one of its own, humans
// included, so this applies to all of them.
public class AlienRacesCompatibilityEntry : ModCompatibilityEntry
{
    // The variants are indexes into the race's graphics, so they're meaningless for any other race.
    private ThingDef race;
    // HAR picks the body, head and body add-on (ears, tails and so on) variants at random
    // the first time a pawn is drawn. Add-on colors are only set if the player changed them.
    private int bodyVariant = -1;
    private int bodyMaskVariant = -1;
    private int headVariant = -1;
    private int headMaskVariant = -1;
    private List<int> addonVariants;
    private List<AddonColors> addonColors;
    // Only used by some races. The first colors are the same as the ones in the pawn's story tracker.
    private Color? skinColorSecond;
    private Color? hairColorSecond;

    // HAR's counterpart of the last time the pawn ate human meat. 0 is HAR's own default, for never.
    private int lastAlienMeatIngestedTick;

    public AlienRacesCompatibilityEntry() { }
    public AlienRacesCompatibilityEntry(string modIdentifier) : base(modIdentifier) { }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public override void FetchData(Pawn pawn)
    {
        var comp = pawn.TryGetComp<AlienRace.AlienPartGenerator.AlienComp>();
        if (comp != null)
            lastAlienMeatIngestedTick = comp.lastAlienMeatIngestedTick;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public override void SetData(Pawn pawn, PawnRestoreOptions options)
    {
        var comp = pawn.TryGetComp<AlienRace.AlienPartGenerator.AlienComp>();
        if (comp != null)
            comp.lastAlienMeatIngestedTick = lastAlienMeatIngestedTick;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public override void FetchBodyData(Pawn pawn)
    {
        var comp = pawn.TryGetComp<AlienRace.AlienPartGenerator.AlienComp>();
        if (comp is null || pawn.story is null)
            return;

        race = pawn.def;
        bodyVariant = comp.bodyVariant;
        bodyMaskVariant = comp.bodyMaskVariant;
        headVariant = comp.headVariant;
        headMaskVariant = comp.headMaskVariant;
        addonVariants = comp.addonVariants.CopyList();
        addonColors = [];
        if (comp.addonColors != null)
        {
            foreach (var colors in comp.addonColors)
                addonColors.Add(new AddonColors { first = colors.first, second = colors.second });
        }
        skinColorSecond = comp.GetChannel("skin").second;
        hairColorSecond = comp.GetChannel("hair").second;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public override void SetBodyData(Pawn pawn)
    {
        var comp = pawn.TryGetComp<AlienRace.AlienPartGenerator.AlienComp>();
        if (comp is null || pawn.story is null)
            return;

        // HAR draws the skin with its "skin" color channel instead of the story's SkinColorBase, so setting only
        // the story's colors has no effect. This also works for snapshots taken before this entry was added.
        // The colors are read first, since HAR sets the story's colors when it creates the channels.
        var skinBase = pawn.story.SkinColorBase;
        var skin = pawn.story.skinColorOverride ?? skinBase;
        var hair = pawn.story.HairColor;
        comp.OverwriteColorChannel("skin", skin, skinColorSecond);
        comp.OverwriteColorChannel("skinBase", skinBase, skinColorSecond);
        comp.OverwriteColorChannel("hair", hair, hairColorSecond);
        pawn.story.SkinColorBase = skinBase;
        pawn.story.HairColor = hair;

        if (race != pawn.def)
            return;

        comp.bodyVariant = bodyVariant;
        comp.bodyMaskVariant = bodyMaskVariant;
        comp.headVariant = headVariant;
        comp.headMaskVariant = headMaskVariant;
        comp.addonVariants = addonVariants.CopyList();
        comp.addonColors = [];
        if (addonColors != null)
        {
            foreach (var colors in addonColors)
                comp.addonColors.Add(new AlienRace.AlienPartGenerator.ExposableValueTuple<Color?, Color?>(colors.first, colors.second));
        }
    }

    public override void CopyFrom(ModCompatibilityEntry other)
    {
        var otherData = (AlienRacesCompatibilityEntry)other;
        race = otherData.race;
        bodyVariant = otherData.bodyVariant;
        bodyMaskVariant = otherData.bodyMaskVariant;
        headVariant = otherData.headVariant;
        headMaskVariant = otherData.headMaskVariant;
        addonVariants = otherData.addonVariants.CopyList();
        // The colors are never changed after they're captured, so the copy can share them.
        addonColors = otherData.addonColors.CopyList();
        skinColorSecond = otherData.skinColorSecond;
        hairColorSecond = otherData.hairColorSecond;
        lastAlienMeatIngestedTick = otherData.lastAlienMeatIngestedTick;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Defs.Look(ref race, "race");
        Scribe_Values.Look(ref bodyVariant, "bodyVariant", -1);
        Scribe_Values.Look(ref bodyMaskVariant, "bodyMaskVariant", -1);
        Scribe_Values.Look(ref headVariant, "headVariant", -1);
        Scribe_Values.Look(ref headMaskVariant, "headMaskVariant", -1);
        Scribe_Collections.Look(ref addonVariants, "addonVariants", LookMode.Value);
        Scribe_Collections.Look(ref addonColors, "addonColors", LookMode.Deep);
        Scribe_Values.Look(ref skinColorSecond, "skinColorSecond");
        Scribe_Values.Look(ref hairColorSecond, "hairColorSecond");
        Scribe_Values.Look(ref lastAlienMeatIngestedTick, "lastAlienMeatIngestedTick");
    }

    private class AddonColors : IExposable
    {
        public Color? first;
        public Color? second;

        public void ExposeData()
        {
            Scribe_Values.Look(ref first, "first");
            Scribe_Values.Look(ref second, "second");
        }
    }
}
