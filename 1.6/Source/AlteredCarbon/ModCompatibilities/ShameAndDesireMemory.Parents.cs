using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using Verse;

namespace AlteredCarbon
{
    internal sealed partial class ShameAndDesireMemory
    {
        private sealed class ParentLink : IExposable
        {
            public int pregnancy, donor, parent, birth;
            public List<int> children;

            public void ExposeData()
            {
                Scribe_Values.Look(ref pregnancy, "pregnancy");
                Scribe_Values.Look(ref donor, "donor");
                Scribe_Values.Look(ref parent, "parent");
                Scribe_Values.Look(ref birth, "birth");
                Scribe_Collections.Look(ref children, "children", LookMode.Value);
            }
        }

        private static readonly ConditionalWeakTable<Pawn, List<ParentLink>> parents = new();

        private static class PregnancyRules
        {
            private static T Bind<T>(string type, string method) where T : Delegate =>
                (T)AccessTools.Method(SD(type), method).CreateDelegate(typeof(T));

            public static readonly Func<Hediff, Pawn> Father = Bind<Func<Hediff, Pawn>>("Pregnancies", "FatherOf");
            public static readonly Func<Pawn, Pawn, bool, Hediff> By = Bind<Func<Pawn, Pawn, bool, Hediff>>("Pregnancies", "By");
            public static readonly Func<Pawn, Pawn, Pawn> Other = Bind<Func<Pawn, Pawn, Pawn>>("Pregnancies", "OtherParent");
            public static readonly Func<Pawn, IEnumerable<Pawn>> Children = Bind<Func<Pawn, IEnumerable<Pawn>>>("Pregnancies", "Children");
            public static readonly Func<Pawn, bool> Born = Bind<Func<Pawn, bool>>("Pregnancies", "Born");
            public static readonly Func<Pawn, bool> Labor = Bind<Func<Pawn, bool>>("PregnancyLook", "InLabor");
        }

        private static void ExposeParents(Pawn pawn)
        {
            if (Scribe.mode == LoadSaveMode.Saving && parents.TryGetValue(pawn, out var saved))
            {
                saved.RemoveAll(link => !KeepParent(pawn, link));
                if (saved.Count > 0)
                    Scribe_Collections.Look(ref saved, "ac2SDPregnancyParents", LookMode.Deep);
            }
            else if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                List<ParentLink> loaded = null;
                Scribe_Collections.Look(ref loaded, "ac2SDPregnancyParents", LookMode.Deep);
                parents.Remove(pawn);
                loaded?.RemoveAll(link => link == null || link.pregnancy <= 0 || link.donor <= 0);
                if (loaded?.Count > 0)
                    parents.Add(pawn, loaded);
            }
        }

        private static object TrackedCourt(Pawn pawn) =>
            HaremType is { } type && Data(pawn) is { } profile ? ExistingTheme(profile, type) : null;

        private static bool KeepParent(Pawn body, ParentLink link) =>
            body.health?.hediffSet.hediffs.Any(h => h.loadID == link.pregnancy) == true
            || link.children != null && Now - link.birth <= 2 * GenDate.TicksPerDay
            || PregnancyRules.Labor(body)
            || pregnancies.TryGetValue(body, out var cached) && cached.id == link.pregnancy
            || TrackedCourt(body) is { } live && Get<int>(live, "headPregnancy") == link.pregnancy;

        private static int DisplacedParent(int destination)
        {
            var manager = AlteredCarbonManager.Instance;
            if (manager.StacksIndex.TryGetValue(destination, out var stack) && stack != null && !stack.Destroyed
                && stack.NeuralData is { isCopied: false, stackGroupID: > 0 } saved)
                return -saved.stackGroupID;
            foreach (var group in manager.stacksRelationships.Values)
                if (group?.originalStack is { Destroyed: false } original
                    && original.NeuralData is { isCopied: false, stackGroupID: > 0 } data && data.PawnID == destination)
                    return -data.stackGroupID;
            return 0;
        }

        private static int MoveParent(int id, int source, int destination, int group, int displaced)
        {
            if (source > 0 && (id == source || group > 0 && id == -group))
                return destination;
            return id == destination ? displaced : id;
        }

        internal static void MoveParents(NeuralData data, int source, Pawn pawn)
        {
            int destination = pawn.thingIDNumber;
            int group = data.isCopied ? 0 : data.stackGroupID;
            int displaced = DisplacedParent(destination);
            var court = HaremType;
            int Move(int who) => MoveParent(who, source, destination, group, displaced);
            if (court != null && Heads is { } heads && sacredFamilies.TryGetValue(heads, out var families))
                foreach (var family in families)
                {
                    family.mother = Move(family.mother);
                    family.father = Move(family.father);
                }

            foreach (var body in PawnsFinder.AllMapsWorldAndTemporary_AliveOrDead)
            {
                if (body == null || body.Discarded || body.IsDummyPawn() || body.health?.hediffSet == null)
                    continue;
                parents.TryGetValue(body, out var links);
                links?.RemoveAll(link => !KeepParent(body, link));
                foreach (var hediff in body.health.hediffSet.hediffs)
                {
                    Pawn donor = hediff is Hediff_Labor or Hediff_LaborPushing
                        ? ((HediffWithParents)hediff).Father : PregnancyRules.Father(hediff);
                    if (donor == null || donor.thingIDNumber != source && donor != pawn
                        || links?.Exists(l => l.pregnancy == hediff.loadID) == true)
                        continue;
                    links ??= parents.GetOrCreateValue(body);
                    links.Add(new ParentLink { pregnancy = hediff.loadID, donor = donor.thingIDNumber, parent = donor.thingIDNumber });
                }
                if (court == null && links == null)
                    continue;
                pregnancies.TryGetValue(body, out var cached);
                var live = court != null && Data(body) is { } profile ? ExistingTheme(profile, court) : null;
                var tracking = SleevePregnancy.Read(live) ?? cached;
                if (tracking?.other != null && (tracking.other.thingIDNumber == source || tracking.other == pawn)
                    && links?.Exists(l => l.pregnancy == tracking.id) != true)
                {
                    links ??= parents.GetOrCreateValue(body);
                    links.Add(new ParentLink { pregnancy = tracking.id, donor = tracking.other.thingIDNumber, parent = tracking.other.thingIDNumber });
                }
                if (links == null)
                    continue;
                foreach (var link in links)
                {
                    var next = Move(link.parent);
                    if (next == link.parent)
                        continue;
                    link.parent = next;
                    if (link.pregnancy != tracking?.id)
                        continue;
                    var other = next == destination ? pawn : null;
                    if (live != null && Get<int>(live, "headPregnancy") == link.pregnancy)
                        Set(live, "headPregnancyOther", other);
                    if (cached?.id == link.pregnancy)
                        cached.other = other;
                }
            }
        }

        internal static Pawn SocialFather(Hediff pregnancy)
        {
            var physical = PregnancyRules.Father(pregnancy);
            if (pregnancy?.pawn == null || pregnancy is Hediff_Labor or Hediff_LaborPushing
                || !parents.TryGetValue(pregnancy.pawn, out var links)
                || links.Find(link => link.pregnancy == pregnancy.loadID) is not { } link)
                return physical;
            return Recipient(link.parent, physical);
        }

        internal static Hediff SocialPregnancy(Pawn mother, Pawn father, bool visibleOnly)
        {
            if (mother == null || father == null || !parents.TryGetValue(mother, out var links) || links.Count == 0)
                return PregnancyRules.By(mother, father, visibleOnly);
            return mother.health?.hediffSet.hediffs.Find(h => SocialFather(h) == father && (!visibleOnly || h.Visible));
        }

        internal static Pawn SocialOther(Pawn child, Pawn bearer)
        {
            if (bearer != null && child != null && parents.TryGetValue(bearer, out var links)
                && links.Find(l => l.children?.Contains(child.thingIDNumber) == true) is { } link)
                return Recipient(link.parent);
            return PregnancyRules.Other(child, bearer);
        }

        internal static HashSet<int> BeforeBirth(Pawn body, Pawn donor)
        {
            if (body == null || donor == null || !parents.TryGetValue(body, out _)
                && !(HasHarem && Heads is { } heads && Get<System.Collections.IList>(heads, "sacred") is { Count: > 0 }))
                return null;
            return new HashSet<int>(PregnancyRules.Children(body).Select(c => c.thingIDNumber));
        }

        internal static void AfterBirth(Pawn body, Pawn donor, HashSet<int> before)
        {
            if (before == null || body == null || donor == null)
                return;
            foreach (var child in PregnancyRules.Children(body))
                if (!before.Contains(child.thingIDNumber) && child.relations?.DirectRelationExists(PawnRelationDefOf.Parent, donor) == true)
                    Delivered(body, donor, child, 0);
        }

        internal static void Delivered(Pawn body, Pawn donor, Pawn child, int pregnancy)
        {
            if (body == null || donor == null || !LivingBirth(child))
                return;
            if (parents.TryGetValue(body, out var links))
                foreach (var link in links)
                    if (link.donor == donor.thingIDNumber && (pregnancy == 0 || link.pregnancy == pregnancy)
                        && (link.children == null || link.birth == Now))
                    {
                        link.birth = Now;
                        (link.children ??= new()).AddDistinct(child.thingIDNumber);
                    }
            if (HasHarem)
                RecordSacredBirth(body, donor, child, pregnancy);
        }

        internal static bool ContinueCourtLook(Pawn body, Pawn head, List<Pawn> members, ref bool result)
        {
            if (body == null || !parents.TryGetValue(body, out var links) || TrackedCourt(body) is not { } live
                || links.Find(l => l.pregnancy == Get<int>(live, "headPregnancy")) is not { } link)
                return true;
            var other = Recipient(link.parent);
            Set(live, "headPregnancyOther", other);
            if (other == null && (body.health.hediffSet.hediffs.Any(h => h.loadID == link.pregnancy) || PregnancyRules.Labor(body)))
            {
                result = true;
                return false;
            }
            if (other == null || body != head && head != other || link.children == null || PregnancyRules.Labor(body)
                || body.health.hediffSet.hediffs.Any(h => h.loadID == link.pregnancy))
                return true;
            var children = link.children.Select(SacredPawn).Where(LivingBirth).ToList();
            if (children.Count == 0)
                return true;
            var rules = SD("HaremChildren");
            AccessTools.Method(rules, "Forget").Invoke(null, new[] { live });
            AccessTools.Method(rules, "Born").Invoke(null, new object[] { body, other, children, head, members });
            result = true;
            return false;
        }
    }
}
