using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using PawnSnapshot;
using RimWorld;
using Verse;

namespace AlteredCarbon
{
    internal sealed partial class ShameAndDesireMemory
    {
        private sealed class SacredFamily : IExposable
        {
            public int carrier, donor, tick, mother, father, newborn;
            public int pregnancy;
            public bool confirmed;
            public List<int> children;

            public void ExposeData()
            {
                Scribe_Values.Look(ref carrier, "carrier");
                Scribe_Values.Look(ref donor, "donor");
                Scribe_Values.Look(ref tick, "tick");
                Scribe_Values.Look(ref mother, "mother");
                Scribe_Values.Look(ref father, "father");
                Scribe_Values.Look(ref newborn, "newborn");
                Scribe_Values.Look(ref pregnancy, "pregnancy");
                Scribe_Values.Look(ref confirmed, "confirmed");
                Scribe_Collections.Look(ref children, "children", LookMode.Value);
            }

            public bool Matches(object entry) => newborn == 0 && Get<int>(entry, "tick") == tick
                && Get<Pawn>(entry, "mother")?.thingIDNumber == carrier && Get<Pawn>(entry, "father")?.thingIDNumber == donor;

            public bool Expired => Now - tick > GenDate.TicksPerYear || !confirmed && Now - tick > 20 * GenDate.TicksPerDay;

            public void Observe(object entry, Pawn body, Pawn other)
            {
                var active = PregnancyRules.By(body, other, false);
                bool known = Get<bool>(entry, "confirmed");
                if (active != null && pregnancy == 0)
                {
                    if (!confirmed)
                        children = null;
                    pregnancy = active.loadID;
                }
                if (active != null && !known)
                    Set(entry, "confirmed", true);
                confirmed |= known || active != null;
            }
        }

        private static readonly ConditionalWeakTable<object, List<SacredFamily>> sacredFamilies = new();

        internal static void ExposeSacred(object heads)
        {
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                if (sacredFamilies.TryGetValue(heads, out var saved) && saved.Count > 0)
                    Scribe_Collections.Look(ref saved, "ac2SacredFamilies", LookMode.Deep);
            }
            else if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                List<SacredFamily> saved = null;
                Scribe_Collections.Look(ref saved, "ac2SacredFamilies", LookMode.Deep);
                sacredFamilies.Remove(heads);
                saved?.RemoveAll(f => f == null || f.tick < 0 || f.newborn < 0);
                if (saved?.Count > 0)
                    sacredFamilies.Add(heads, saved);
            }
        }

        private static bool Since(Pawn child, int tick) => child.ageTracker != null
            && Math.Min(child.ageTracker.AgeBiologicalTicks, child.ageTracker.AgeChronologicalTicks) <= Now - tick;

        internal static int SacredSource(NeuralData data, ShameAndDesireCompatibilityEntry entry)
        {
            if (entry?.duplicate == true || entry == null && data.isCopied)
                return 0;
            if (entry?.memories is ShameAndDesireMemory saved && saved.originalOwner > 0)
                return saved.originalOwner;
            return data.PawnID;
        }

        private static bool LivingBirth(Pawn child) => child != null && !child.Dead && !child.Destroyed
            && !child.Discarded && PregnancyRules.Born(child);

        private static SacredFamily TrackSacred(object heads, object entry, Pawn body, Pawn other, bool beforeChange)
        {
            var families = sacredFamilies.GetOrCreateValue(heads);
            var family = families.Find(f => f.Matches(entry));
            bool first = family == null;
            if (first)
            {
                family = new SacredFamily { carrier = body.thingIDNumber, donor = other.thingIDNumber,
                    mother = body.thingIDNumber, father = other.thingIDNumber, tick = Get<int>(entry, "tick") };
                families.Add(family);
            }
            family.Observe(entry, body, other);
            if (beforeChange && first && !family.Expired && family.pregnancy == 0 && !PregnancyRules.Labor(body))
                foreach (var child in PregnancyRules.Children(body))
                    if (LivingBirth(child) && Since(child, family.tick)
                        && child.relations?.DirectRelationExists(PawnRelationDefOf.Parent, other) == true)
                        (family.children ??= new()).AddDistinct(child.thingIDNumber);
            return family;
        }

        internal static void PreserveSacred(object heads = null)
        {
            bool transfer = heads == null;
            heads ??= Heads;
            if (heads == null || Get<IList>(heads, "sacred") is not { Count: > 0 } pending)
                return;
            foreach (var entry in pending)
            {
                if (entry == null || Get<Pawn>(entry, "mother") is not { } body || Get<Pawn>(entry, "father") is not { } other)
                    continue;
                if (transfer || body.Dead || body.Discarded || other.Discarded)
                    TrackSacred(heads, entry, body, other, beforeChange: true);
            }
        }

        private static void RecordSacredBirth(Pawn body, Pawn donor, Pawn child, int pregnancy)
        {
            if (Heads is not { } heads || Get<IList>(heads, "sacred") is not { Count: > 0 } pending)
                return;
            foreach (var entry in pending)
            {
                if (entry == null || Get<Pawn>(entry, "mother") != body || Get<Pawn>(entry, "father") != donor)
                    continue;
                var family = TrackSacred(heads, entry, body, donor, beforeChange: false);
                if (family.Expired || !Since(child, family.tick)
                    || pregnancy != 0 && family.pregnancy != 0 && family.pregnancy != pregnancy)
                    continue;
                family.confirmed = true;
                (family.children ??= new()).AddDistinct(child.thingIDNumber);
            }
        }

        internal static IEnumerable<Pawn> SacredChildren(Pawn body)
        {
            var children = PregnancyRules.Children(body);
            if (body == null || Heads is not { } heads || !sacredFamilies.TryGetValue(heads, out var families))
                return children;
            return children.Where(child => !families.Exists(f => f.newborn == 0 && f.carrier == body.thingIDNumber
                && child.relations?.DirectRelations.Any(r => r.def == PawnRelationDefOf.Parent && r.otherPawn?.thingIDNumber == f.donor) == true
                && f.children?.Contains(child.thingIDNumber) != true));
        }

        private static Pawn SacredPawn(int id) => id <= 0 ? null
            : PawnsFinder.AllMapsWorldAndTemporary_AliveOrDead.FirstOrDefault(p => p?.thingIDNumber == id && !p.Discarded);

        private static Pawn Recipient(int id, Pawn original = null)
        {
            var pawn = original?.thingIDNumber == id ? original : SacredPawn(id);
            if (pawn == null || pawn.Dead || pawn.Discarded || pawn.IsEmptySleeve() || pawn.IsDummyPawn()
                || pawn.HasRemoteStack(out var remote) && remote.Needlecasted)
                return null;
            return pawn;
        }

        private static SacredFamily Award(List<SacredFamily> families, Pawn child, int mother, int father)
        {
            var award = families.Find(f => f.newborn == child.thingIDNumber);
            if (award == null)
            {
                award = new SacredFamily { newborn = child.thingIDNumber, tick = Now, mother = mother, father = father };
                families.Add(award);
            }
            return award;
        }

        internal static void SacredParents(Pawn child, ref Pawn mother, ref Pawn father)
        {
            if (child == null || Heads is not { } heads)
                return;
            var award = Award(sacredFamilies.GetOrCreateValue(heads), child, mother?.thingIDNumber ?? 0, father?.thingIDNumber ?? 0);
            mother = Recipient(award.mother, mother);
            father = Recipient(award.father, father);
        }

        internal static void RecoverSacred(object heads)
        {
            PreserveSacred(heads);
            if (!sacredFamilies.TryGetValue(heads, out var families))
                return;
            var pending = Get<IList>(heads, "sacred");
            foreach (var claim in families.Where(f => f.newborn == 0).ToList())
            {
                var entry = pending.Cast<object>().FirstOrDefault(claim.Matches);
                var body = entry == null ? null : Get<Pawn>(entry, "mother");
                var donor = entry == null ? null : Get<Pawn>(entry, "father");
                if (body != null && donor != null)
                    claim.Observe(entry, body, donor);
                if (claim.Expired || claim.children == null)
                    continue;
                bool marked = false;
                foreach (int id in claim.children)
                {
                    var child = SacredPawn(id);
                    if (!LivingBirth(child) || !Since(child, claim.tick))
                        continue;
                    Award(families, child, claim.mother, claim.father);
                    SD("HaremHeirs").GetMethod("MarkSacred").Invoke(null, new object[] { child, body, donor });
                    marked = true;
                }
                if (marked)
                {
                    if (entry != null)
                        pending.Remove(entry);
                    families.Remove(claim);
                }
            }
        }

        private static void Celebrate(SacredFamily award, Pawn child)
        {
            if (child == null || child.Dead || child.Destroyed || child.ageTracker == null
                || child.ageTracker.AgeBiologicalTicks > 2 * GenDate.TicksPerDay
                || Get<HediffDef>(SD("HaremHeirsDefOf"), "SD_SacredChild") is not { } mark
                || child.health?.hediffSet.HasHediff(mark) != true)
                return;
            var mother = Recipient(award.mother);
            var father = Recipient(award.father);
            void Tell(Pawn parent, Pawn other, bool immediate)
            {
                if (parent?.needs?.mood == null || Cooldowns?.TryGetValue("SD.Harem.SacredBorn." + parent.thingIDNumber
                    + "." + child.thingIDNumber, out var until) == true && until > Now)
                    return;
                if (!immediate && (!parent.Spawned || !child.Spawned || parent.Map != child.Map
                    || !(bool)SD("Sight").GetMethod("Sees").Invoke(null, new object[] { parent, child })))
                    return;
                AccessTools.Method(SD("HaremHeirs"), "Rejoice").Invoke(null, new object[] { parent, other, child });
            }
            Tell(mother, father, true);
            Tell(father, mother, false);
        }

        internal static bool SacredSighting(Pawn child)
        {
            if (child == null || Heads is not { } heads || !sacredFamilies.TryGetValue(heads, out var families)
                || families.Find(f => f.newborn == child.thingIDNumber) is not { } award)
                return true;
            Celebrate(award, child);
            return false;
        }

        internal static void RetrySacred(Pawn pawn)
        {
            if (pawn == null || !HaremOn || Heads is not { } heads || !sacredFamilies.TryGetValue(heads, out var families))
                return;
            foreach (var award in families)
                if (award.newborn != 0 && (award.mother == pawn.thingIDNumber || award.father == pawn.thingIDNumber))
                    Celebrate(award, SacredPawn(award.newborn));
        }

        internal static void FinishSacred(object heads)
        {
            if (!sacredFamilies.TryGetValue(heads, out var families))
                return;
            var pending = Get<IList>(heads, "sacred");
            families.RemoveAll(f => f.newborn == 0 ? !pending.Cast<object>().Any(f.Matches)
                    && (f.Expired || f.children?.Exists(id => SacredPawn(id) is not { } child || LivingBirth(child)) != true)
                : Now - f.tick > 2 * GenDate.TicksPerDay
                    && !(SacredPawn(f.newborn)?.ageTracker?.AgeBiologicalTicks <= 2 * GenDate.TicksPerDay));
            foreach (var award in families)
                if (award.newborn != 0 && award.tick < Now)
                    Celebrate(award, SacredPawn(award.newborn));
        }
    }
}
