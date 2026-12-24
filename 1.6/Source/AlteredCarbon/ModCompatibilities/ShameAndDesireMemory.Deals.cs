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
        private sealed class Bond : IExposable
        {
            public int other, since = -1, endedAt = -1, endedStep;
            public bool reverse, deal, tracked, settled, worn, forced, child;
            public float trust;
            public List<int> nights = new();

            public void ExposeData()
            {
                Scribe_Values.Look(ref other, "other");
                Scribe_Values.Look(ref reverse, "reverse");
                Scribe_Values.Look(ref since, "since", -1);
                Scribe_Values.Look(ref endedAt, "endedAt", -1);
                Scribe_Values.Look(ref endedStep, "endedStep");
                Scribe_Values.Look(ref deal, "deal");
                Scribe_Values.Look(ref tracked, "tracked");
                Scribe_Values.Look(ref trust, "trust");
                Scribe_Values.Look(ref settled, "settled");
                Scribe_Values.Look(ref worn, "worn");
                Scribe_Values.Look(ref forced, "forced");
                Scribe_Values.Look(ref child, "child");
                Scribe_Collections.Look(ref nights, "nights", LookMode.Value);
            }

            public Bond Copy()
            {
                var copy = (Bond)MemberwiseClone();
                copy.nights = nights.ToList();
                return copy;
            }

            public void Restore(Transfer t, Type type, bool ended)
            {
                Pawn partner = t.Resolve(other);
                if (partner == t.pawn || !Participant(partner) || reverse && t.copy)
                    return;
                Pawn giver = reverse ? partner : t.pawn, receiver = reverse ? t.pawn : partner;
                if (InfidelityFor(giver, type) is not { } live)
                    return;
                if (child)
                {
                    var known = Get<List<string>>(live, "knownOffspring");
                    string key = "c" + receiver.thingIDNumber;
                    if (!known.Contains(key))
                        known.Add(key);
                }
                foreach (int tick in nights)
                {
                    if (tick < 0 || tick > Now || Now - tick > 30 * GenDate.TicksPerDay)
                        continue;
                    var night = Activator.CreateInstance(SD("NightWith"));
                    Set(night, "partner", receiver);
                    Set(night, "tick", tick);
                    Get<IList>(live, "nights").Add(night);
                }
                bool together = LovePartnerRelationUtility.LovePartnerRelationExists(giver, receiver);
                if (since >= 0 && (together && !ended || endedAt >= 0))
                {
                    var row = Activator.CreateInstance(SD("TogetherSince"));
                    Set(row, "partner", receiver);
                    Set(row, "since", since);
                    Set(row, "endedAt", endedAt);
                    Set(row, "endedStep", endedStep);
                    Get<IList>(live, "together").Add(row);
                }
                if (!together || t.copy || ended)
                    return;
                if (deal && (!tracked || trust > 0) && !Refuses("RefusesToTake", receiver))
                {
                    Get<List<Pawn>>(live, "dealsGiven").Add(receiver);
                    if (tracked)
                    {
                        var row = Activator.CreateInstance(SD("DealTrust"));
                        Set(row, "receiver", receiver);
                        Set(row, "trust", trust);
                        Set(row, "settled", settled);
                        Get<IList>(live, "dealTrust").Add(row);
                    }
                }
                if (worn && (bool)AccessTools.Method(SD("InfidelityChastity"), "Wears").Invoke(null, new object[] { receiver })
                    && !(bool)AccessTools.Method(SD("InfidelityChastity"), "KeyWentOn").Invoke(null, new object[] { giver, receiver }))
                {
                    Get<List<Pawn>>(live, "chastityWorn").Add(receiver);
                    if (forced)
                        Get<List<Pawn>>(live, "chastityForced").Add(receiver);
                }
            }
        }

        private static bool Participant(Pawn pawn) => pawn != null && !pawn.Dead && !pawn.Discarded
            && !pawn.IsDummyPawn() && !pawn.IsEmptySleeve() && Allowed(pawn);

        private static bool Refuses(string rule, Pawn pawn) =>
            (bool)AccessTools.Method(SD("DealRules"), rule).Invoke(null, new[] { Data(pawn) });

        private static object InfidelityFor(Pawn pawn, Type type)
        {
            var profile = Data(pawn);
            if (profile == null)
                return null;
            if (ExistingTheme(profile, type) is { } live)
                return live;
            var created = Activator.CreateInstance(type);
            Get<IList>(profile, "themeData").Add(created);
            return created;
        }

        private static void DetachLinks(int id, Type type)
        {
            bool Matches(Pawn p) => p?.thingIDNumber == id;
            foreach (object data in Profiles())
            {
                var holder = Get<Pawn>(data, "pawn");
                if (holder == null || Matches(holder) || ExistingTheme(data, type) is not { } live)
                    continue;
                Get<List<Pawn>>(live, "dealsGiven").RemoveAll(Matches);
                Get<List<Pawn>>(live, "chastityWorn").RemoveAll(Matches);
                Get<List<Pawn>>(live, "chastityForced").RemoveAll(Matches);
                if (Matches(Get<Pawn>(live, "chastityPending")))
                {
                    Set(live, "chastityPending", null);
                    Set(live, "chastityPendingForced", false);
                    Set(live, "chastityPendingUntil", 0);
                }
                Remove(Get<IList>(live, "dealTrust"), "receiver");
                Remove(Get<IList>(live, "nights"), "partner");
                Remove(Get<IList>(live, "together"), "partner");
                RewriteChild(Get<List<string>>(live, "knownOffspring"), id, -1);
                Get<List<string>>(live, "ogled").RemoveAll(key => Sighting.Parse(key, holder.thingIDNumber)?.Includes(id) == true);
            }

            void Remove(IList rows, string field)
            {
                for (int i = rows.Count - 1; i >= 0; i--)
                    if (rows[i] != null && Matches(Get<Pawn>(rows[i], field)))
                        rows.RemoveAt(i);
            }
        }

        internal static void LeaveInfidelity(int id)
        {
            if (InfidelityType is not { } type)
                return;
            DetachLinks(id, type);
            DetachPacts(id);
        }

        private static HashSet<int> EndedRelationships(Infidelity saved, Transfer t, Type type)
        {
            var ended = new HashSet<int>();
            if (saved == null)
                return ended;
            foreach (var b in saved.bonds)
            {
                if (b.endedAt >= 0)
                    ended.Add(t.Id(b.other));
                if (t.copy || t.source == t.destination || !b.reverse || t.Resolve(b.other) is not { } partner
                    || !Participant(partner) || Data(partner) is not { } data || ExistingTheme(data, type) is not { } live)
                    continue;
                foreach (object row in Get<IList>(live, "together"))
                {
                    if (row == null || !t.Old(Get<Pawn>(row, "partner")) || Get<int>(row, "endedAt") < 0)
                        continue;
                    ended.Add(partner.thingIDNumber);
                    b.since = Get<int>(row, "since");
                    b.endedAt = Get<int>(row, "endedAt");
                    b.endedStep = Get<int>(row, "endedStep");
                    break;
                }
            }
            return ended;
        }

        private void RestoreInfidelity(object data, Transfer t, bool refresh = false)
        {
            if (InfidelityType is not { } type || data == null)
            {
                if (infidelity != null)
                    infidelity.pending = true;
                return;
            }
            if (refresh && !t.temporary && infidelity?.pending != true && ExistingTheme(data, type) != null)
                return;

            var saved = infidelity;
            bool moving = t.source != t.destination && !t.copy;
            var old = moving ? PawnsFinder.AllMapsWorldAndTemporary_AliveOrDead
                .FirstOrDefault(p => p?.thingIDNumber == t.source) : null;
            bool recover = t.temporary && ShameAndDesire_Patch.Returning != null || saved?.pending == true
                || moving && (old == null || old.Dead || old.Discarded || old.IsEmptySleeve());
            if (moving && !recover && Data(old) is { } source)
            {
                var current = Infidelity.Read(old, source);
                if (current?.personal == true)
                {
                    if (saved == null)
                        saved = current;
                    else
                    {
                        saved = saved.Copy();
                        saved.bonds = current.bonds;
                        saved.sightings = current.sightings;
                    }
                }
            }
            var ended = EndedRelationships(saved, t, type);
            var incoming = saved?.Personal(type, t);
            ReplaceTheme(data, type, incoming, () =>
            {
                if (moving)
                    DetachLinks(t.source, type);
                DetachLinks(t.destination, type);
                if (saved != null)
                {
                    foreach (var b in saved.bonds)
                        b.Restore(t, type, ended.Contains(t.Id(b.other)));
                    foreach (var s in saved.sightings)
                    {
                        if (s.day != Today || t.copy && s.holder != owner)
                            continue;
                        var holder = t.Resolve(s.holder);
                        int partner = t.Id(s.partner), looker = t.Id(s.looker);
                        if (!Participant(holder) || partner == looker || InfidelityFor(holder, type) is not { } live)
                            continue;
                        var looks = Get<List<string>>(live, "ogled");
                        if (Get<int>(live, "oglersDay") != Today)
                        {
                            Set(live, "oglersDay", Today);
                            looks.Clear();
                        }
                        string key = partner + ":" + looker;
                        if (!looks.Contains(key))
                            looks.Add(key);
                    }
                }
                if (!t.copy)
                    RestorePacts(t, saved?.pacts, recover, ended);
            });
            if (!t.temporary)
                infidelity = Infidelity.Read(t.pawn, data);
            else if (infidelity != null)
                infidelity.pending = false;
        }
    }
}
