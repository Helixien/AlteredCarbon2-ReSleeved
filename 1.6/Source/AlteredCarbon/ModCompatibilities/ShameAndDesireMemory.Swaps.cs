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
        private static object SwapWorld => Property(SD("Swaps"), "Instance");

        private static bool HasPact(int id) => InfidelityType != null && SwapWorld is { } world
            && Get<IList>(world, "pacts").Cast<object>().Any(live => Pact.Has(live, id));

        private sealed class Pact : IExposable
        {
            private static readonly string[] Slots = { "x1", "x2", "y1", "y2" };
            private static readonly string[] Results = { "doneA", "doneB", "enjoyedX1", "enjoyedX2", "enjoyedY1", "enjoyedY2" };
            public List<int> ids = new();
            private List<int> pregnancies = new();
            private List<string> results = new();
            private bool guests, settled;
            private float trust;
            private int lastSeen, lastSwap = -1;

            public void ExposeData()
            {
                Scribe_Collections.Look(ref ids, "participants", LookMode.Value);
                Scribe_Collections.Look(ref pregnancies, "knownPregnancies", LookMode.Value);
                Scribe_Collections.Look(ref results, "results", LookMode.Value);
                Scribe_Values.Look(ref guests, "guests");
                Scribe_Values.Look(ref settled, "settled");
                Scribe_Values.Look(ref trust, "trust");
                Scribe_Values.Look(ref lastSeen, "lastSeen");
                Scribe_Values.Look(ref lastSwap, "lastSwap", -1);
            }

            public Pact Copy()
            {
                var copy = (Pact)MemberwiseClone();
                copy.ids = ids.ToList();
                copy.pregnancies = pregnancies.ToList();
                copy.results = results.ToList();
                return copy;
            }

            public static bool Has(object live, int id)
            {
                foreach (string field in Slots)
                    if (Get<int>(live, field) == id)
                        return true;
                return false;
            }

            public static Pact Read(object live)
            {
                var pact = new Pact
                {
                    guests = Get<bool>(live, "guests"),
                    settled = Get<bool>(live, "settled"),
                    trust = Get<float>(live, "trust"),
                    lastSeen = Get<int>(live, "lastSeen"),
                    lastSwap = Get<int>(live, "lastSwap"),
                    pregnancies = Get<List<int>>(live, "knownPregnancies").ToList()
                };
                foreach (var slot in Slots)
                    pact.ids.Add(Get<int>(live, slot));
                if (Get<bool>(live, "concluded"))
                    foreach (var field in Results)
                        if (Get<bool>(live, field))
                            pact.results.Add(field);
                return pact;
            }

            public void Remap(Func<int, int> map)
            {
                for (int i = 0; i < ids.Count; i++)
                    ids[i] = map(ids[i]);
            }

            public bool Valid(Transfer t, IList existing, HashSet<int> ended)
            {
                if (ids.Count != 4 || !(trust > 0))
                    return false;
                var four = ids.ConvertAll(t.Resolve);
                Remap(t.Id);
                if (!ids.Contains(t.destination) || ids.Any(id => id <= 0) || ids.Distinct().Count() != 4)
                    return false;
                if (ended.Contains(ids[ids.IndexOf(t.destination) ^ 1]))
                    return false;
                var swaps = SD("Swaps");
                if (guests && (bool)Property(swaps, "On") && Property(SD("InfidelityMod"), "Settings") is { } settings
                    && (long)Now - lastSeen > (long)Get<int>(settings, "guestPactDays") * GenDate.TicksPerDay)
                    return false;
                for (int i = 0; i < four.Count; i++)
                {
                    var p = four[i];
                    if (p == null && guests && i >= 2)
                        continue;
                    if (!Participant(p) || Refuses("RefusesToGive", p))
                        return false;
                }
                if (!LovePartnerRelationUtility.LovePartnerRelationExists(four[0], four[1])
                    || four[2] != null && four[3] != null && !LovePartnerRelationUtility.LovePartnerRelationExists(four[2], four[3])
                    || (bool)AccessTools.Method(swaps, "Crossed").Invoke(null, new object[] { four }))
                    return false;
                int visitors = 0;
                foreach (object other in existing)
                {
                    if (ids.All(id => Has(other, id)))
                        return false;
                    if (guests && Get<bool>(other, "guests") && Has(other, ids[0]) && Has(other, ids[1]))
                        visitors++;
                }
                return !guests || visitors < Get<int>(swaps, "MaxGuestPacts");
            }

            public object Restore(object live = null)
            {
                live ??= Activator.CreateInstance(SD("SwapPact"));
                for (int i = 0; i < Slots.Length; i++)
                    Set(live, Slots[i], ids[i]);
                Set(live, "guests", guests);
                Set(live, "trust", trust);
                Set(live, "settled", settled);
                Set(live, "lastSeen", lastSeen);
                Set(live, "lastSwap", lastSwap);
                Set(live, "knownPregnancies", pregnancies.ToList());
                foreach (var field in Results)
                    Set(live, field, results.Contains(field));
                return live;
            }

            public static void Cancel(object live)
            {
                bool running = !Get<bool>(live, "concluded");
                Set(live, "concluded", true);
                Set(live, "planUntil", 0);
                Set(live, "runningUntil", 0);
                Set(live, "ordered", false);
                var defaults = Activator.CreateInstance(live.GetType());
                Set(live, "spotA", Get<object>(defaults, "spotA"));
                Set(live, "spotB", Get<object>(defaults, "spotB"));
                Set(live, "lookedAt", Get<int>(defaults, "lookedAt"));
                Array.Clear(Get<Pawn[]>(live, "found"), 0, 4);
                if (running)
                {
                    foreach (var field in Results)
                        Set(live, field, false);
                    StopPair("x1", "y1", "startedA");
                    StopPair("x2", "y2", "startedB");
                }
                Set(live, "startedA", false);
                Set(live, "startedB", false);

                void StopPair(string first, string second, string started)
                {
                    if (!Get<bool>(live, started))
                        return;
                    var all = PawnsFinder.AllMapsWorldAndTemporary_AliveOrDead;
                    int a = Get<int>(live, first), b = Get<int>(live, second);
                    var x = all.FirstOrDefault(p => p?.thingIDNumber == a);
                    var y = all.FirstOrDefault(p => p?.thingIDNumber == b);
                    if (x != null && y != null && x != y)
                    {
                        Stop(x, y);
                        Stop(y, x);
                    }
                }
            }
        }

        internal static void InterruptPacts(int id)
        {
            if (SwapWorld is not { } world)
                return;
            var due = Get<IList>(world, "due");
            foreach (var live in Get<IList>(world, "pacts").Cast<object>().Where(p => Pact.Has(p, id)).ToList())
            {
                due.Remove(live);
                Pact.Cancel(live);
            }
        }

        private static List<object> DetachPacts(int id)
        {
            var removed = new List<object>();
            if (SwapWorld is not { } world)
                return removed;
            var pacts = Get<IList>(world, "pacts");
            var due = Get<IList>(world, "due");
            for (int i = pacts.Count - 1; i >= 0; i--)
            {
                var live = pacts[i];
                if (!Pact.Has(live, id))
                    continue;
                removed.Add(live);
                pacts.RemoveAt(i);
                due.Remove(live);
            }
            if (removed.Count > 0)
            {
                AccessTools.Method(world.GetType(), "Reindex").Invoke(world, null);
                foreach (var live in removed)
                    Pact.Cancel(live);
            }
            return removed;
        }

        private static void RestorePacts(Transfer t, List<Pact> saved, bool recover, HashSet<int> ended)
        {
            if (SwapWorld is not { } world)
                return;
            var live = DetachPacts(t.source);
            var pacts = Get<IList>(world, "pacts");
            var seen = new List<Pact>();
            try
            {
                foreach (var current in live)
                {
                    var pact = Pact.Read(current);
                    seen.Add(pact.Copy());
                    if (pact.Valid(t, pacts, ended))
                        pacts.Add(pact.Restore(current));
                }
                if (recover && saved != null)
                    foreach (var prior in saved)
                    {
                        if (seen.Any(s => prior.ids.All(s.ids.Contains)))
                            continue;
                        var pact = prior.Copy();
                        if (pact.Valid(t, pacts, ended))
                            pacts.Add(pact.Restore());
                    }
            }
            finally
            {
                if (live.Count > 0 || recover && saved?.Count > 0)
                    AccessTools.Method(world.GetType(), "Reindex").Invoke(world, null);
            }
        }
    }
}
