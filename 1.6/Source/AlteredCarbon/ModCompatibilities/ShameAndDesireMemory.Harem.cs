using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace AlteredCarbon
{
    internal sealed partial class ShameAndDesireMemory
    {
        private static readonly string[] HaremPackages = { "eagleowl.sd.harem" };
        internal static bool HasHarem => ModLister.AnyModActiveNoSuffix(HaremPackages);
        private static Type HaremType => HasHarem ? SD("HaremData") : null;
        internal static bool HaremOn => HasHarem && SD("HaremDefOf") is { } defs
            && Get<object>(defs, "SD_Harem") is { } theme && (bool)Property(theme, "IsActive");
        private HaremProfile harem;

        private static bool HasCourtRecord(Pawn pawn) => HaremType != null
            && (Court.Read(pawn) != null || BedChoice.Read(pawn).Count > 0);

        private sealed class HaremProfile : IExposable
        {
            public bool personal, pending;
            public int departed;
            public int dutyWish, gossipKind, daysApart, boreHeadsChildren, fatheredHeadsChildren, primaeNoctisTick;
            public List<int> courtesanNights = new();
            public List<CourtLink> links = new();
            public List<BedChoice> beds = new();
            public Court court;

            public void ExposeData()
            {
                Scribe_Values.Look(ref personal, "personal");
                Scribe_Values.Look(ref pending, "pending");
                Scribe_Values.Look(ref departed, "departed");
                Scribe_Values.Look(ref dutyWish, "dutyWish");
                Scribe_Values.Look(ref gossipKind, "gossipKind");
                Scribe_Values.Look(ref daysApart, "daysApart");
                Scribe_Values.Look(ref boreHeadsChildren, "boreHeadsChildren");
                Scribe_Values.Look(ref fatheredHeadsChildren, "fatheredHeadsChildren");
                Scribe_Values.Look(ref primaeNoctisTick, "primaeNoctisTick");
                Scribe_Collections.Look(ref courtesanNights, "courtesanNights", LookMode.Value);
                Scribe_Collections.Look(ref links, "links", LookMode.Deep);
                Scribe_Collections.Look(ref beds, "beds", LookMode.Deep);
                Scribe_Deep.Look(ref court, "court");
                if (Scribe.mode == LoadSaveMode.LoadingVars && !HasHarem)
                    pending = true;
            }

            public HaremProfile Copy()
            {
                var copy = (HaremProfile)MemberwiseClone();
                copy.courtesanNights = courtesanNights.ToList();
                copy.links = links.ConvertAll(link => link.Copy());
                copy.beds = beds.ConvertAll(b => b.Copy());
                copy.court = court?.Copy();
                return copy;
            }

            public void Separate()
            {
                departed = 0;
                court = null;
                beds.Clear();
                links.RemoveAll(link => link.reverse);
                foreach (var link in links)
                    link.claim = false;
            }

            public void Remap(Transfer t)
            {
                if (t.clearing)
                    links.RemoveAll(link => link.other == t.source);
                else
                    foreach (var link in links)
                        link.other = t.Redirect(link.other);
                if (t.returning == null)
                    court?.Remap(t);
            }

            public static HaremProfile Read(Pawn pawn, object data)
            {
                int id = pawn.thingIDNumber;
                var type = HaremType;
                var result = new HaremProfile { court = Court.Read(pawn), beds = BedChoice.Read(pawn) };
                if (data != null && ExistingTheme(data, type) is { } own)
                {
                    result.personal = true;
                    result.dutyWish = Get<int>(own, "dutyWish");
                    result.gossipKind = Get<int>(own, "gossipKind");
                    result.daysApart = Get<int>(own, "daysApart");
                    result.boreHeadsChildren = Get<int>(own, "boreHeadsChildren");
                    result.fatheredHeadsChildren = Get<int>(own, "fatheredHeadsChildren");
                    result.primaeNoctisTick = Get<int>(own, "primaeNoctisTick");
                    result.courtesanNights.AddRange(Get<List<int>>(own, "courtesanNights"));
                    result.ReadLinks(own, id, id);
                }
                foreach (var profile in Profiles())
                {
                    var holder = Get<Pawn>(profile, "pawn");
                    if (holder == null || holder == pawn || holder.Discarded || holder.IsDummyPawn()
                        || ExistingTheme(profile, type) is not { } live)
                        continue;
                    result.ReadLinks(live, holder.thingIDNumber, id);
                }
                return result.personal || result.court != null || result.links.Count > 0 || result.beds.Count > 0 ? result : null;
            }

            private void ReadLinks(object live, int holder, int id)
            {
                bool reverse = holder != id;
                CourtLink Link(Pawn target)
                {
                    if (target == null || target.Discarded || target.thingIDNumber == holder || reverse && target.thingIDNumber != id)
                        return null;
                    int other = reverse ? holder : target.thingIDNumber;
                    var link = links.Find(row => row.other == other && row.reverse == reverse);
                    if (link == null)
                        links.Add(link = new CourtLink { other = other, reverse = reverse });
                    return link;
                }

                if (Link(Get<Pawn>(live, "bondHead")) is { } bond)
                    bond.bond = true;
                if (Link(Get<Pawn>(live, "claimedBy")) is { } claim)
                    claim.claim = true;
                if (Link(Get<Pawn>(live, "primaeNoctisBy")) is { } previous)
                    previous.previous = true;
                foreach (var partner in Get<List<Pawn>>(live, "partnersBefore"))
                    if (Link(partner) is { } prior)
                        prior.before = true;
                foreach (object row in Get<IList>(live, "suits"))
                    if (row != null && Link(Get<Pawn>(row, "pawn")) is { } suit)
                    {
                        suit.suit = true;
                        suit.refusals = Get<int>(row, "refusals");
                        suit.givenUp = Get<bool>(row, "givenUp");
                        suit.devotionAtGiveUp = Get<float>(row, "devotionAtGiveUp");
                    }
                foreach (object row in Get<IList>(live, "nights"))
                    if (row != null && Link(Get<Pawn>(row, "partner")) is { } night)
                        night.nights.Add(Get<int>(row, "tick"));
            }

            public object Personal(Type type)
            {
                if (!personal)
                    return null;
                var live = Activator.CreateInstance(type);
                Set(live, "dutyWish", dutyWish);
                Set(live, "daysApart", daysApart);
                Set(live, "gossipKind", gossipKind);
                Set(live, "boreHeadsChildren", boreHeadsChildren);
                Set(live, "fatheredHeadsChildren", fatheredHeadsChildren);
                Set(live, "primaeNoctisTick", primaeNoctisTick);
                Set(live, "courtesanNights", courtesanNights.FindAll(tick => tick <= Now && Now - tick <= 30 * GenDate.TicksPerDay));
                return live;
            }
        }

        private sealed class CourtLink : IExposable
        {
            public int other, refusals;
            public bool reverse, bond, claim, previous, before, suit, givenUp;
            public float devotionAtGiveUp;
            public List<int> nights = new();

            public void ExposeData()
            {
                Scribe_Values.Look(ref other, "other");
                Scribe_Values.Look(ref reverse, "reverse");
                Scribe_Values.Look(ref bond, "bond");
                Scribe_Values.Look(ref claim, "claim");
                Scribe_Values.Look(ref previous, "previous");
                Scribe_Values.Look(ref before, "before");
                Scribe_Values.Look(ref suit, "suit");
                Scribe_Values.Look(ref refusals, "refusals");
                Scribe_Values.Look(ref givenUp, "givenUp");
                Scribe_Values.Look(ref devotionAtGiveUp, "devotionAtGiveUp");
                Scribe_Collections.Look(ref nights, "nights", LookMode.Value);
            }

            public CourtLink Copy()
            {
                var copy = (CourtLink)MemberwiseClone();
                copy.nights = nights.ToList();
                return copy;
            }

            public void Restore(Transfer t, Type type, Pawn head, bool projection)
            {
                var partner = t.Resolve(other);
                if (!Participant(partner) || partner == t.pawn || reverse && (t.copy || projection))
                    return;
                Pawn holder = reverse ? partner : t.pawn, target = reverse ? t.pawn : partner;
                var profile = Data(holder);
                if (profile == null)
                    return;
                var live = ExistingTheme(profile, type);
                if (live == null)
                {
                    live = Activator.CreateInstance(type);
                    Get<IList>(profile, "themeData").Add(live);
                }
                if (bond && head == target)
                    Set(live, "bondHead", target);
                if (claim && head == target && !projection && !t.copy && CourtMember(head, holder))
                    Set(live, "claimedBy", target);
                if (previous)
                    Set(live, "primaeNoctisBy", target);
                if (before && !Get<List<Pawn>>(live, "partnersBefore").Contains(target))
                    Get<List<Pawn>>(live, "partnersBefore").Add(target);
                if (suit)
                {
                    var row = Activator.CreateInstance(SD("HaremSuit"));
                    Set(row, "pawn", target);
                    Set(row, "refusals", refusals);
                    Set(row, "givenUp", givenUp);
                    Set(row, "devotionAtGiveUp", devotionAtGiveUp);
                    Get<IList>(live, "suits").Add(row);
                }
                foreach (int tick in nights)
                {
                    if (tick < 0 || tick > Now || Now - tick > 60 * GenDate.TicksPerDay
                        || Now - tick > 30 * GenDate.TicksPerDay && nights.Any(later => later > tick && later <= Now))
                        continue;
                    var row = Activator.CreateInstance(SD("PartnerNight"));
                    Set(row, "partner", target);
                    Set(row, "tick", tick);
                    Get<IList>(live, "nights").Add(row);
                }
            }
        }

        private static void DetachCourtLinks(int id, bool visiting = false)
        {
            if (HaremType is not { } type)
                return;
            foreach (var profile in Profiles())
            {
                var holder = Get<Pawn>(profile, "pawn");
                if (holder == null || holder.thingIDNumber == id || ExistingTheme(profile, type) is not { } live)
                    continue;
                if (!visiting)
                {
                    Clear("bondHead");
                    Clear("claimedBy");
                }
                Clear("primaeNoctisBy");
                Get<List<Pawn>>(live, "partnersBefore").RemoveAll(p => p?.thingIDNumber == id);
                Remove(Get<IList>(live, "suits"), "pawn");
                Remove(Get<IList>(live, "nights"), "partner");

                void Clear(string field)
                {
                    if (Get<Pawn>(live, field)?.thingIDNumber == id)
                        Set(live, field, null);
                }
            }

            void Remove(IList rows, string field)
            {
                for (int i = rows.Count - 1; i >= 0; i--)
                    if (rows[i] != null && Get<Pawn>(rows[i], field)?.thingIDNumber == id)
                        rows.RemoveAt(i);
            }
        }

        private void CaptureHarem(Pawn pawn, object data, HaremProfile prior, bool projected)
        {
            if (prior != null && (prior.pending || !HaremOn))
            {
                harem = prior.Copy();
                harem.pending = true;
                return;
            }
            if (HaremType == null)
                return;
            harem = HaremProfile.Read(pawn, data);
            if (projected)
            {
                if (harem == null && prior != null)
                    harem = new HaremProfile();
                if (harem != null)
                {
                    harem.court = prior?.court?.Copy();
                    harem.beds = prior?.beds.ConvertAll(b => b.Copy()) ?? new();
                    foreach (var link in harem.links.Where(row => row.reverse))
                        link.bond = link.claim = false;
                    if (prior != null)
                        foreach (var old in prior.links.Where(row => row.reverse || row.claim || row.bond))
                        {
                            var current = harem.links.Find(row => row.reverse == old.reverse && row.other == old.other);
                            if (current == null)
                                harem.links.Add(old.Copy());
                            else
                            {
                                if (old.reverse)
                                {
                                    current.nights.InsertRange(0, old.nights.Where(tick => !current.nights.Contains(tick)).ToList());
                                    if (old.suit && !current.suit)
                                    {
                                        current.suit = true;
                                        current.refusals = old.refusals;
                                        current.givenUp = old.givenUp;
                                        current.devotionAtGiveUp = old.devotionAtGiveUp;
                                    }
                                }
                                current.bond |= old.bond;
                                current.claim |= old.claim;
                                current.before |= old.before;
                                current.previous |= old.previous;
                            }
                        }
                }
            }
            if (harem != null)
                harem.pending = !HaremOn;
        }

        private void RestoreHarem(object data, Transfer t, bool refresh = false)
        {
            if (t.copy)
                harem?.Separate();
            var type = HaremType;
            if (type == null || data == null || !HaremOn)
            {
                if (harem != null)
                {
                    if (t.Move && harem.departed == 0)
                        harem.departed = t.source;
                    harem.pending = true;
                }
                if (type != null && data != null && !refresh)
                    ReplaceTheme(data, type, WithPregnancy(t.pawn, data, type, null), () => { });
                return;
            }
            if (refresh && !t.temporary && harem?.pending != true && ExistingTheme(data, type) != null)
                return;
            bool projection = t.temporary && ShameAndDesire_Patch.Returning == null
                && t.pawn.HasRemoteStack(out var channel) && channel.Needlecasted;
            int departed = harem?.departed > 0 ? harem.departed : t.source;
            var incoming = WithPregnancy(t.pawn, data, type, harem?.Personal(type));
            ReplaceTheme(data, type, incoming, () =>
            {
                if (!t.temporary && !t.copy && departed != t.destination)
                {
                    DetachCourtLinks(departed);
                    var old = PawnsFinder.AllMapsWorldAndTemporary_AliveOrDead.FirstOrDefault(p => p?.thingIDNumber == departed);
                    if (old != null)
                        CancelCourtEvents(old);
                    else
                        CancelCourtLetters(departed);
                }
                if (!projection)
                    DetachCourtLinks(t.destination, t.temporary && ShameAndDesire_Patch.Returning?.pawn == t.pawn);
                if (!t.temporary && !t.copy)
                    RestoreCourt(t, harem?.court, departed);
                var head = RecognizedHead();
                if (harem != null)
                    foreach (var link in harem.links)
                        link.Restore(t, type, head, projection);
                if (!t.temporary && !t.copy && harem != null)
                    foreach (var choice in harem.beds)
                        choice.Restore(t);
            });
            if (harem != null)
            {
                harem.departed = 0;
                harem.pending = false;
            }
        }
    }
}
