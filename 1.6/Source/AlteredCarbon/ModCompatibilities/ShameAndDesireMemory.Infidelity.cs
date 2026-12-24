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
        private static readonly string[] InfidelityPackages = { "eagleowl.sd.infidelity" };
        internal static bool HasInfidelity => ModLister.AnyModActiveNoSuffix(InfidelityPackages);
        private static Type InfidelityType => HasInfidelity ? SD("InfidelityData") : null;
        private Infidelity infidelity;

        private sealed class Infidelity : IExposable
        {
            public bool personal, pending;
            public int nextDealTalkTick, daysWithoutOpenDeal, lastStrayTick = -1, nextChastityAskTick, weddingWantUntil;
            public List<string> offspring = new();
            public List<Bond> bonds = new();
            public List<Sighting> sightings = new();
            public List<Pact> pacts = new();

            public void ExposeData()
            {
                Scribe_Values.Look(ref personal, "personal");
                Scribe_Values.Look(ref pending, "pending");
                Scribe_Values.Look(ref nextDealTalkTick, "nextDealTalkTick");
                Scribe_Values.Look(ref daysWithoutOpenDeal, "daysWithoutOpenDeal");
                Scribe_Values.Look(ref lastStrayTick, "lastStrayTick", -1);
                Scribe_Values.Look(ref nextChastityAskTick, "nextChastityAskTick");
                Scribe_Values.Look(ref weddingWantUntil, "weddingWantUntil");
                Scribe_Collections.Look(ref offspring, "knownOffspring", LookMode.Value);
                Scribe_Collections.Look(ref bonds, "bonds", LookMode.Deep);
                Scribe_Collections.Look(ref sightings, "sightings", LookMode.Deep);
                Scribe_Collections.Look(ref pacts, "pacts", LookMode.Deep);
                if (Scribe.mode == LoadSaveMode.LoadingVars && !HasInfidelity)
                    pending = true;
            }

            public Infidelity Copy()
            {
                var copy = (Infidelity)MemberwiseClone();
                copy.offspring = offspring.ToList();
                copy.bonds = bonds.ConvertAll(b => b.Copy());
                copy.sightings = sightings.ConvertAll(s => s.Copy());
                copy.pacts = pacts.ConvertAll(p => p.Copy());
                return copy;
            }

            public void Separate(int id)
            {
                pacts.Clear();
                sightings.RemoveAll(s => s.holder != id);
                bonds.RemoveAll(b => b.reverse);
                foreach (var b in bonds)
                    b.deal = b.tracked = b.worn = b.forced = false;
            }

            public void Remap(Transfer t)
            {
                if (t.clearing)
                {
                    bonds.RemoveAll(b => b.other == t.source);
                    sightings.RemoveAll(s => s.Includes(t.source));
                    pacts.RemoveAll(p => p.ids.Contains(t.source));
                }
                else
                {
                    foreach (var b in bonds)
                        b.other = t.Redirect(b.other);
                    foreach (var s in sightings)
                        s.Remap(t.Redirect);
                    foreach (var p in pacts)
                        p.Remap(t.Redirect);
                }
                RewriteChild(offspring, t.source, t.clearing ? -1 : t.destination);
            }

            public static Infidelity Read(Pawn pawn, object data)
            {
                int id = pawn.thingIDNumber;
                var type = InfidelityType;
                var state = new Infidelity();
                if (data != null && ExistingTheme(data, type) is { } own)
                {
                    state.personal = true;
                    state.nextDealTalkTick = Get<int>(own, "nextDealTalkTick");
                    state.daysWithoutOpenDeal = Get<int>(own, "daysWithoutOpenDeal");
                    state.lastStrayTick = Get<int>(own, "lastStrayTick");
                    state.nextChastityAskTick = Get<int>(own, "nextChastityAskTick");
                    state.weddingWantUntil = Get<int>(own, "weddingWantUntil");
                    state.offspring.AddRange(Get<List<string>>(own, "knownOffspring"));
                    state.ReadLinks(own, id, id);
                }
                foreach (object profile in Profiles())
                {
                    var holder = Get<Pawn>(profile, "pawn");
                    if (holder == null || holder == pawn || holder.Discarded || holder.IsDummyPawn()
                        || ExistingTheme(profile, type) is not { } other)
                        continue;
                    state.ReadLinks(other, holder.thingIDNumber, id);
                }
                if (SwapWorld is { } world)
                    foreach (object live in Get<IList>(world, "pacts"))
                        if (Pact.Has(live, id))
                            state.pacts.Add(Pact.Read(live));
                return state.personal || state.bonds.Count + state.sightings.Count + state.pacts.Count > 0 ? state : null;
            }

            private void ReadLinks(object live, int holder, int id)
            {
                bool reverse = holder != id;
                Bond Link(Pawn target)
                {
                    if (target == null || target.Discarded || target.thingIDNumber == holder || reverse && target.thingIDNumber != id)
                        return null;
                    return LinkTo(reverse ? holder : target.thingIDNumber, reverse);
                }

                foreach (var other in Get<List<Pawn>>(live, "dealsGiven"))
                    if (Link(other) is { } b)
                        b.deal = true;
                foreach (object item in Get<IList>(live, "dealTrust"))
                    if (item != null && Link(Get<Pawn>(item, "receiver")) is { deal: true } b)
                    {
                        b.tracked = true;
                        b.trust = Get<float>(item, "trust");
                        b.settled = Get<bool>(item, "settled");
                    }
                foreach (object item in Get<IList>(live, "together"))
                    if (item != null && Link(Get<Pawn>(item, "partner")) is { } b)
                    {
                        b.since = Get<int>(item, "since");
                        b.endedAt = Get<int>(item, "endedAt");
                        b.endedStep = Get<int>(item, "endedStep");
                    }
                foreach (object item in Get<IList>(live, "nights"))
                    if (item != null && Link(Get<Pawn>(item, "partner")) is { } b)
                        b.nights.Add(Get<int>(item, "tick"));
                foreach (var other in Get<List<Pawn>>(live, "chastityWorn"))
                    if (Link(other) is { } b)
                    {
                        b.worn = true;
                        b.forced = Get<List<Pawn>>(live, "chastityForced").Contains(other);
                    }
                if (reverse && Get<List<string>>(live, "knownOffspring").Contains("c" + id))
                    LinkTo(holder, true).child = true;
                if (Get<int>(live, "oglersDay") == Today)
                    foreach (var key in Get<List<string>>(live, "ogled"))
                        if (Sighting.Parse(key, holder) is { } sight && sight.Includes(id))
                            sightings.Add(sight);
            }

            private Bond LinkTo(int other, bool reverse)
            {
                var bond = bonds.Find(b => b.other == other && b.reverse == reverse);
                if (bond == null)
                    bonds.Add(bond = new Bond { other = other, reverse = reverse });
                return bond;
            }

            public object Personal(Type type, Transfer t)
            {
                if (!personal)
                    return null;
                var live = Activator.CreateInstance(type);
                Set(live, "nextDealTalkTick", nextDealTalkTick);
                Set(live, "daysWithoutOpenDeal", daysWithoutOpenDeal);
                Set(live, "lastStrayTick", lastStrayTick);
                Set(live, "nextChastityAskTick", nextChastityAskTick);
                Set(live, "weddingWantUntil", weddingWantUntil);
                var known = Get<List<string>>(live, "knownOffspring");
                foreach (var key in offspring)
                {
                    string value = key != null && key.StartsWith("c", StringComparison.Ordinal) && int.TryParse(key.Substring(1), out int child)
                        ? "c" + t.Id(child) : key;
                    if (value != null && !known.Contains(value))
                        known.Add(value);
                }
                return live;
            }
        }

        private static int Today => Now / GenDate.TicksPerDay;

        private sealed class Sighting : IExposable
        {
            public int day, holder, partner, looker;

            public void ExposeData()
            {
                Scribe_Values.Look(ref day, "day");
                Scribe_Values.Look(ref holder, "holder");
                Scribe_Values.Look(ref partner, "partner");
                Scribe_Values.Look(ref looker, "looker");
            }

            public Sighting Copy() => (Sighting)MemberwiseClone();
            public bool Includes(int id) => holder == id || partner == id || looker == id;
            public void Remap(Func<int, int> map)
            {
                holder = map(holder);
                partner = map(partner);
                looker = map(looker);
            }

            public static Sighting Parse(string key, int holder)
            {
                var parts = key?.Split(':');
                if (parts?.Length != 2 || !int.TryParse(parts[0], out int partner) || !int.TryParse(parts[1], out int looker))
                    return null;
                return new Sighting { holder = holder, partner = partner, looker = looker, day = Today };
            }
        }

        private static void RewriteChild(List<string> known, int source, int destination)
        {
            int index = known.IndexOf("c" + source);
            if (index < 0 || source == destination)
                return;
            known.RemoveAll(key => key == "c" + source);
            if (destination > 0 && !known.Contains("c" + destination))
                known.Insert(index, "c" + destination);
        }

        private void CaptureInfidelity(Pawn pawn, object data, Infidelity prior)
        {
            if (prior != null && (prior.pending || InfidelityType == null))
            {
                infidelity = prior.Copy();
                infidelity.pending = true;
            }
            else if (InfidelityType != null)
                infidelity = Infidelity.Read(pawn, data);
        }
    }
}
