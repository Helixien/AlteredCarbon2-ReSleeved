using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using PawnSnapshot;
using RimWorld;
using Verse;

namespace AlteredCarbon
{
    internal sealed partial class ShameAndDesireMemory
    {
        internal static bool HaremIdeology(object role) => CourtLevel(Get<object>(role, "ideo")) > 0;

        internal bool WaitingForCourt => harem?.pending == true && HaremOn;

        internal void ResumeOffice(Pawn leader)
        {
            if (!WaitingForCourt || !BelongsTo(leader) || harem.court?.head != owner || !Participant(leader))
                return;
            var transfer = new Transfer(owner, leader, false);
            if (!transfer.temporary)
                RestoreCourt(transfer, harem.court, harem.departed == 0 ? owner : harem.departed);
        }

        internal static void Successor(Pawn leader)
        {
            if (AlteredCarbonManager.Instance == null)
                return;
            VisitStored(data =>
            {
                var entry = data.modCompatibilityEntries?.OfType<ShameAndDesireCompatibilityEntry>().FirstOrDefault();
                if (entry?.memories is ShameAndDesireMemory memory && memory.harem?.court is { } court
                    && court.head != leader.thingIDNumber)
                    memory.harem.court = null;
            });
        }

        private static object Heads => Property(SD("HaremHead"), "Instance");
        private static object PrimaryIdeo()
        {
            var faction = Property(AccessTools.TypeByName("RimWorld.Faction"), "OfPlayer");
            return faction != null && Get<object>(faction, "ideos") is { } tracker ? Property(tracker, "PrimaryIdeo") : null;
        }

        private static int CourtLevel(object ideo) => ideo == null ? 0
            : (int)SD("Harem").GetMethod("Level").Invoke(null, new[] { ideo });

        private static string IdeoKey(object ideo) => (string)AccessTools.Method(ideo.GetType(), "GetUniqueLoadID").Invoke(ideo, null);

        private static Pawn Leader(object ideo) => (Pawn)SD("Harem").GetMethod("Leader").Invoke(null, new[] { ideo });

        internal static Pawn RecognizedHead()
        {
            if (!HaremOn || Heads is not { } heads || Property(heads, "Head") is not Pawn head || !Participant(head))
                return null;
            var ideo = Get<object>(heads, "ideo");
            return ideo != null && ideo == PrimaryIdeo() && CourtLevel(ideo) > 0 && Leader(ideo) == head ? head : null;
        }

        private static bool CourtMember(Pawn head, Pawn other) => CourtLevel(Get<object>(Heads, "ideo")) >= 2
            && (bool)SD("HaremRules").GetMethod("IsMember").Invoke(null, new object[] { head, other });

        private sealed class Court : IExposable
        {
            public string ideology;
            public int head, since, awaySince, lastTakenTick, sacredActs, gatherings, lastRefusalTick, respectBumpDay;
            public bool titlesKnown;
            public float respect, respectBumpToday;
            public List<int> awayFrom = new(), awayTo = new();
            public List<CourtPlace> places = new();

            public void ExposeData()
            {
                Scribe_Values.Look(ref ideology, "ideology");
                Scribe_Values.Look(ref head, "head");
                Scribe_Values.Look(ref since, "since");
                Scribe_Values.Look(ref awaySince, "awaySince");
                Scribe_Values.Look(ref lastTakenTick, "lastTakenTick");
                Scribe_Values.Look(ref sacredActs, "sacredActs");
                Scribe_Values.Look(ref gatherings, "gatherings");
                Scribe_Values.Look(ref lastRefusalTick, "lastRefusalTick");
                Scribe_Values.Look(ref titlesKnown, "titlesKnown");
                Scribe_Values.Look(ref respect, "respect");
                Scribe_Values.Look(ref respectBumpDay, "respectBumpDay");
                Scribe_Values.Look(ref respectBumpToday, "respectBumpToday");
                Scribe_Collections.Look(ref awayFrom, "awayFrom", LookMode.Value);
                Scribe_Collections.Look(ref awayTo, "awayTo", LookMode.Value);
                Scribe_Collections.Look(ref places, "places", LookMode.Deep);
            }

            public Court Copy()
            {
                var copy = (Court)MemberwiseClone();
                copy.awayFrom = awayFrom.ToList();
                copy.awayTo = awayTo.ToList();
                copy.places = places.ConvertAll(row => row.Copy());
                return copy;
            }

            public void Remap(Transfer t)
            {
                head = t.Redirect(head);
                if (t.clearing)
                    places.RemoveAll(p => p.who == t.source);
                else
                    foreach (var place in places)
                        place.who = t.Redirect(place.who);
            }

            public static Court Read(Pawn pawn)
            {
                var heads = Heads;
                if (heads == null || Get<Pawn>(heads, "head") is not { } leader || Get<object>(heads, "ideo") is not { } ideo)
                    return null;
                var court = new Court
                {
                    head = leader.thingIDNumber,
                    since = Get<int>(heads, "headSinceTick"),
                    ideology = IdeoKey(ideo)
                };
                if (pawn == leader)
                {
                    court.awayFrom = Get<List<int>>(heads, "awayFrom").ToList();
                    court.awayTo = Get<List<int>>(heads, "awayTo").ToList();
                    court.awaySince = Get<int>(heads, "awaySince");
                    court.lastTakenTick = Get<int>(heads, "lastTakenTick");
                    court.sacredActs = Get<int>(heads, "sacredActs");
                    court.gatherings = Get<int>(heads, "gatherings");
                    court.lastRefusalTick = Get<int>(heads, "lastRefusalTick");
                    court.titlesKnown = Get<bool>(heads, "titlesKnown");
                    court.respect = Get<float>(heads, "respect");
                    court.respectBumpDay = Get<int>(heads, "respectBumpDay");
                    court.respectBumpToday = Get<float>(heads, "respectBumpToday");
                }
                CourtPlace Place(Pawn member)
                {
                    if (member == null || member == leader || pawn != leader && pawn != member)
                        return null;
                    var place = court.places.Find(row => row.who == member.thingIDNumber);
                    if (place == null)
                        court.places.Add(place = new CourtPlace { who = member.thingIDNumber });
                    return place;
                }

                foreach (var pair in Get<Dictionary<Pawn, int>>(heads, "consorts"))
                    if (Place(pair.Key) is { } member)
                        member.consort = pair.Value;
                foreach (object row in Get<IList>(heads, "firstNights"))
                    if (row != null && Place(Get<Pawn>(row, "pawn")) is { } first)
                        first.firstNight = Get<int>(row, "tick");
                foreach (var p in Get<List<Pawn>>(heads, "favoured"))
                    if (Place(p) is { } favoured)
                        favoured.favoured = true;
                foreach (var p in Get<List<Pawn>>(heads, "bloodConsorts"))
                    if (Place(p) is { } blood)
                        blood.blood = true;
                if (Place(Get<Pawn>(heads, "newest")) is { } newest)
                    newest.newest = Get<int>(heads, "newestTick");
                if (Place(Get<Pawn>(heads, "lastRefuser")) is { } refused)
                    refused.refused = Get<int>(heads, "lastRefusalTick");
                if (Place(Get<Pawn>(heads, "lastChiefSpouse")) is { } chief)
                    chief.chief = true;
                if (Place(Get<Pawn>(heads, "lastFavourite")) is { } favourite)
                    favourite.favourite = true;
                if (Place(Get<Pawn>(heads, "lastCourtesan")) is { } courtesan)
                    courtesan.courtesan = true;
                return pawn == leader || court.places.Count != 0 ? court : null;
            }

            public void RestoreHistory(object heads)
            {
                Set(heads, "headSinceTick", since);
                Set(heads, "awayFrom", awayFrom.ToList());
                Set(heads, "awayTo", awayTo.ToList());
                Set(heads, "awaySince", awaySince);
                Set(heads, "lastTakenTick", lastTakenTick);
                Set(heads, "sacredActs", sacredActs);
                Set(heads, "gatherings", gatherings);
                Set(heads, "lastRefusalTick", lastRefusalTick);
                Set(heads, "titlesKnown", titlesKnown);
                Set(heads, "respect", respect);
                Set(heads, "respectBumpDay", respectBumpDay);
                Set(heads, "respectBumpToday", respectBumpToday);
            }
        }

        private sealed class CourtPlace : IExposable
        {
            public int who, consort = -1, firstNight = -1, newest = -1, refused = -1;
            public bool favoured, blood, chief, favourite, courtesan;

            public void ExposeData()
            {
                Scribe_Values.Look(ref who, "who");
                Scribe_Values.Look(ref consort, "consort", -1);
                Scribe_Values.Look(ref firstNight, "firstNight", -1);
                Scribe_Values.Look(ref newest, "newest", -1);
                Scribe_Values.Look(ref refused, "refused", -1);
                Scribe_Values.Look(ref favoured, "favoured");
                Scribe_Values.Look(ref blood, "blood");
                Scribe_Values.Look(ref chief, "chief");
                Scribe_Values.Look(ref favourite, "favourite");
                Scribe_Values.Look(ref courtesan, "courtesan");
            }

            public CourtPlace Copy() => (CourtPlace)MemberwiseClone();

            public void Restore(object heads, Pawn head, Transfer t)
            {
                var member = t.Resolve(who);
                if (member == head || !Participant(member))
                    return;
                var consorts = Get<Dictionary<Pawn, int>>(heads, "consorts");
                bool lover = LovePartnerRelationUtility.LovePartnerRelationExists(head, member);
                if (consort >= 0 && (lover || Now - consort <= 60 * GenDate.TicksPerDay)
                    && (!consorts.TryGetValue(member, out int seen) || seen < consort))
                    consorts[member] = consort;
                if (firstNight >= 0)
                {
                    var records = Get<IList>(heads, "firstNights");
                    if (!records.Cast<object>().Any(row => Get<Pawn>(row, "pawn") == member))
                    {
                        var record = Activator.CreateInstance(SD("CourtRecord"));
                        Set(record, "pawn", member);
                        Set(record, "tick", firstNight);
                        records.Add(record);
                    }
                }
                if (refused >= 0 && refused >= Get<int>(heads, "lastRefusalTick"))
                {
                    Set(heads, "lastRefuser", member);
                    Set(heads, "lastRefusalTick", refused);
                }
                if (!lover && !consorts.ContainsKey(member))
                    return;
                if (newest >= 0 && Now - newest <= 15 * GenDate.TicksPerDay
                    && (Get<Pawn>(heads, "newest") == null || newest >= Get<int>(heads, "newestTick")))
                {
                    Set(heads, "newest", member);
                    Set(heads, "newestTick", newest);
                }
                if (favoured)
                    Include("favoured");
                if (blood && (bool)AccessTools.Method(SD("SDKin"), "AreKin").Invoke(null, new object[] { head, member }))
                    Include("bloodConsorts");
                if (chief && (Pawn)SD("HaremCourt").GetMethod("ChiefSpouse").Invoke(null, new object[] { head }) == member)
                    Set(heads, "lastChiefSpouse", member);
                if (favourite && Get<Pawn>(heads, "lastFavourite") == null)
                    Set(heads, "lastFavourite", member);
                if (courtesan && Get<Pawn>(heads, "lastCourtesan") == null)
                    Set(heads, "lastCourtesan", member);

                void Include(string field)
                {
                    var list = Get<List<Pawn>>(heads, field);
                    if (!list.Contains(member))
                        list.Add(member);
                }
            }
        }

        private static void DetachPlace(object heads, int id)
        {
            var consorts = Get<Dictionary<Pawn, int>>(heads, "consorts");
            foreach (var key in consorts.Keys.Where(p => p.thingIDNumber == id).ToList())
                consorts.Remove(key);
            Get<List<Pawn>>(heads, "favoured").RemoveAll(p => p?.thingIDNumber == id);
            Get<List<Pawn>>(heads, "bloodConsorts").RemoveAll(p => p?.thingIDNumber == id);
            var records = Get<IList>(heads, "firstNights");
            for (int i = records.Count - 1; i >= 0; i--)
                if (records[i] != null && Get<Pawn>(records[i], "pawn")?.thingIDNumber == id)
                    records.RemoveAt(i);
            foreach (var field in new[] { "newest", "lastFavourite", "lastRefuser", "lastChiefSpouse", "lastCourtesan" })
                if (Get<Pawn>(heads, field)?.thingIDNumber == id)
                    Set(heads, field, null);
        }

        private static void LeaveCourt(Pawn pawn)
        {
            if (HaremType == null)
                return;
            DetachCourtLinks(pawn.thingIDNumber);
            BedChoice.Forget(pawn.thingIDNumber);
            if (Heads is not { } heads)
                return;
            DetachPlace(heads, pawn.thingIDNumber);
            if (Get<Pawn>(heads, "head") == pawn)
                AccessTools.Method(heads.GetType(), "SetHead").Invoke(heads, new object[] { null });
        }

        private static void RestoreCourt(Transfer t, Court saved, int departed)
        {
            if (Heads is not { } heads)
                return;
            var head = Get<Pawn>(heads, "head");
            if (departed != t.destination)
            {
                BedChoice.Forget(departed);
                DetachPlace(heads, departed);
            }
            if (saved == null || PrimaryIdeo() is not { } primary || IdeoKey(primary) != saved.ideology
                || CourtLevel(primary) == 0 || Leader(primary) is not { } leader || !Participant(leader))
                return;
            if (saved.head == t.source && leader == t.pawn)
            {
                if (head != null && head != t.pawn && head.thingIDNumber != departed)
                    return;
                bool missing = head == null || head == t.pawn && Get<int>(heads, "headSinceTick") != saved.since;
                Set(heads, "ideo", primary);
                Set(heads, "head", t.pawn);
                Set(heads, "lostRoleTick", -1);
                Set(heads, "bondsKnown", true);
                if (missing)
                {
                    saved.RestoreHistory(heads);
                    foreach (var place in saved.places)
                        place.Restore(heads, leader, t);
                }
                Set(heads, "coveredTick", -1);
                Set(heads, "moved", true);
            }
            else if (head == leader && t.Resolve(saved.head) == leader && Get<int>(heads, "headSinceTick") == saved.since)
            {
                foreach (var place in saved.places)
                    if (place.who == t.source)
                        place.Restore(heads, head, t);
            }
            else
                return;
            AccessTools.Method(SD("HaremRespect"), "ResetRuntimeCaches").Invoke(null, null);
            AccessTools.Method(heads.GetType(), "Wake").Invoke(heads, null);
        }
    }
}
