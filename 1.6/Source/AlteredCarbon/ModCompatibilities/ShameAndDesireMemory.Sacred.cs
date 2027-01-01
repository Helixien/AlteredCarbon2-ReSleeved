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
            public List<int> children;

            public void ExposeData()
            {
                Scribe_Values.Look(ref carrier, "carrier");
                Scribe_Values.Look(ref donor, "donor");
                Scribe_Values.Look(ref tick, "tick");
                Scribe_Values.Look(ref mother, "mother");
                Scribe_Values.Look(ref father, "father");
                Scribe_Values.Look(ref newborn, "newborn");
                Scribe_Collections.Look(ref children, "children", LookMode.Value);
            }

            public bool Matches(object entry) => newborn == 0 && Get<int>(entry, "tick") == tick
                && Get<Pawn>(entry, "mother")?.thingIDNumber == carrier && Get<Pawn>(entry, "father")?.thingIDNumber == donor;

            public void RememberChildren(Pawn body, Pawn other)
            {
                if (body.relations == null)
                    return;
                foreach (var child in body.relations.Children)
                    if (child != null && !child.Destroyed && !child.Dead && Since(child, tick)
                        && child.relations?.DirectRelationExists(PawnRelationDefOf.Parent, other) == true)
                        (children ??= new()).AddDistinct(child.thingIDNumber);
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

        internal static void PreserveSacred(int source, Pawn pawn)
        {
            if (Heads is not { } heads || Get<IList>(heads, "sacred") is not { Count: > 0 } pending)
                return;
            foreach (var entry in pending)
            {
                if (entry == null || Get<Pawn>(entry, "mother") is not { } body || Get<Pawn>(entry, "father") is not { } other)
                    continue;
                var a = body.thingIDNumber;
                var b = other.thingIDNumber;
                var family = sacredFamilies.TryGetValue(heads, out var list) ? list.Find(f => f.Matches(entry)) : null;
                if (pawn != body && pawn != other && source != a && source != b
                    && (family == null || family.mother != source && family.father != source
                        && family.mother != pawn.thingIDNumber && family.father != pawn.thingIDNumber))
                    continue;
                if (family == null)
                {
                    family = new SacredFamily { carrier = a, donor = b, mother = a, father = b, tick = Get<int>(entry, "tick") };
                    sacredFamilies.GetOrCreateValue(heads).Add(family);
                }
                family.RememberChildren(body, other);
            }
        }

        internal static void MoveSacred(int source, Pawn pawn)
        {
            if (Heads is not { } heads || !sacredFamilies.TryGetValue(heads, out var families))
                return;
            int destination = pawn.thingIDNumber;
            int Move(int who) => who > 0 && who == source ? destination : who == destination ? 0 : who;
            foreach (var family in families)
            {
                family.mother = Move(family.mother);
                family.father = Move(family.father);
            }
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

        internal static void SacredParents(Pawn child, ref Pawn mother, ref Pawn father)
        {
            if (child == null || mother == null || father == null || Heads is not { } heads)
                return;
            var families = sacredFamilies.GetOrCreateValue(heads);
            int a = mother.thingIDNumber, b = father.thingIDNumber;
            var claim = families.Find(f => f.newborn == 0 && f.carrier == a && f.donor == b);
            var award = families.Find(f => f.newborn == child.thingIDNumber);
            if (award == null)
            {
                award = new SacredFamily { newborn = child.thingIDNumber, tick = Now,
                    mother = claim?.mother ?? a, father = claim?.father ?? b };
                families.Add(award);
            }
            mother = Recipient(award.mother, mother);
            father = Recipient(award.father, father);
        }

        internal static void RecoverSacred(object heads)
        {
            if (!sacredFamilies.TryGetValue(heads, out var families))
                return;
            var pending = Get<IList>(heads, "sacred");
            var rules = SD("Pregnancies");
            var born = AccessTools.Method(rules, "Born");
            if (born == null)
                return;
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                var entry = pending[i];
                var claim = families.Find(f => f.Matches(entry));
                if (claim?.children == null || Now - claim.tick > GenDate.TicksPerYear)
                    continue;
                var body = Get<Pawn>(entry, "mother");
                var donor = Get<Pawn>(entry, "father");
                if (body.Dead && claim.mother == claim.carrier || !Get<bool>(entry, "confirmed")
                    && Now - claim.tick > 20 * GenDate.TicksPerDay
                    && rules.GetMethod("By").Invoke(null, new object[] { body, donor, false }) == null)
                    continue;
                claim.RememberChildren(body, donor);
                var children = claim.children.Select(SacredPawn).Where(c => c != null && !c.Dead && !c.Destroyed
                    && Since(c, claim.tick) && (bool)born.Invoke(null, new object[] { c })).ToList();
                if (children.Count == 0 || !body.Dead && children.All(c => c.relations?.DirectRelationExists(PawnRelationDefOf.Parent, donor) == true
                    && body.relations?.Children.Contains(c) == true))
                    continue;
                foreach (var child in children)
                    SD("HaremHeirs").GetMethod("MarkSacred").Invoke(null, new object[] { child, body, donor });
                pending.RemoveAt(i);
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
                : Now - f.tick > 2 * GenDate.TicksPerDay
                    && !(SacredPawn(f.newborn)?.ageTracker?.AgeBiologicalTicks <= 2 * GenDate.TicksPerDay));
            foreach (var award in families)
                if (award.newborn != 0 && award.tick < Now)
                    Celebrate(award, SacredPawn(award.newborn));
        }
    }
}
