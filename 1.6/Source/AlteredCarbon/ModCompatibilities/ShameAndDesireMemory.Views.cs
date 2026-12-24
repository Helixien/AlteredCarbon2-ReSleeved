using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Verse;

namespace AlteredCarbon
{
    internal sealed partial class ShameAndDesireMemory
    {
        private static readonly Type ViewData = SD("ViewsData");
        private static readonly Type ViewTrack = SD("TrackDef");

        private sealed class View : IExposable
        {
            public int other, tick, way;
            public string track;
            public float opinion;

            public void ExposeData()
            {
                Scribe_Values.Look(ref other, "other");
                Scribe_Values.Look(ref track, "track");
                Scribe_Values.Look(ref way, "way");
                Scribe_Values.Look(ref tick, "tick");
                Scribe_Values.Look(ref opinion, "opinion");
            }
        }

        private static object ExistingViews(object data) => ViewData == null ? null :
            Get<IList>(data, "themeData").Cast<object>().FirstOrDefault(ViewData.IsInstanceOfType);

        private static List<View> CaptureViews(object data)
        {
            if (ExistingViews(data) is not { } current)
                return null;

            var saved = new List<View>();
            var known = Get<List<int>>(current, "knownOther");
            var topics = Get<IList>(current, "knownTrack");
            var values = Get<List<float>>(current, "knownView");
            var ticks = Get<List<int>>(current, "knownTick");
            for (int i = 0; i < known.Count; i++)
                if (topics[i] is Def topic)
                    saved.Add(new View { other = known[i], track = topic.defName, opinion = values[i], tick = ticks[i] });

            var orders = Get<List<Pawn>>(current, "orderOther");
            var tracks = Get<IList>(current, "orderTrack");
            var ways = Get<List<int>>(current, "orderWay");
            for (int i = 0; i < orders.Count; i++)
                if (tracks[i] is Def track && ways[i] != 0 && Allowed(orders[i]))
                    saved.Add(new View { other = orders[i].thingIDNumber, track = track.defName, way = ways[i] });
            return saved;
        }

        private static bool CanInfluence(Pawn other) => !other.Discarded
            && (bool)Gate.GetMethod("CanTrack").Invoke(null, new object[] { other });

        private void RestoreViews(object data, Transfer t)
        {
            if (ExistingViews(data) is { } previous)
                Get<IList>(data, "themeData").Remove(previous);
            if (ViewData == null || views == null || views.Count == 0)
                return;

            AddViews(data, views, t.Resolve);
        }

        private static void AddViews(object data, List<View> views, Func<int, Pawn> resolve)
        {
            var current = SD("ViewsDataAccess").GetMethod("OfViews").Invoke(null, new[] { data });
            var added = new HashSet<(int, string, bool)>();
            foreach (var view in views.OrderByDescending(x => x?.tick))
            {
                if (view?.track == null || resolve(view.other) is not Pawn other || other == Get<Pawn>(data, "pawn")
                    || GenDefDatabase.GetDefSilentFail(ViewTrack, view.track, false) is not Def track)
                    continue;

                bool order = view.way != 0;
                if (order ? !CanInfluence(other) : !PartnerAllowed(other))
                    continue;
                if (!added.Add((other.thingIDNumber, view.track, order)))
                    continue;
                if (order)
                {
                    Get<List<Pawn>>(current, "orderOther").Add(other);
                    Get<IList>(current, "orderTrack").Add(track);
                    Get<List<int>>(current, "orderWay").Add(view.way);
                }
                else
                {
                    Get<List<int>>(current, "knownOther").Add(other.thingIDNumber);
                    Get<IList>(current, "knownTrack").Add(track);
                    Get<List<float>>(current, "knownView").Add(view.opinion);
                    Get<List<int>>(current, "knownTick").Add(view.tick);
                }
            }
            ViewData.GetMethod("Prune").Invoke(current, new object[] { Now });
        }

        private static void RemapViews(object data, Transfer t)
        {
            if (ExistingViews(data) is not { } current)
                return;

            if (t.returning != null)
            {
                var people = Get<List<int>>(current, "knownOther");
                if (people.Contains(t.source))
                {
                    var topics = Get<IList>(current, "knownTrack");
                    var ticks = Get<List<int>>(current, "knownTick");
                    var values = Get<List<float>>(current, "knownView");
                    for (int i = people.Count - 1; i >= 0; i--)
                    {
                        if (people[i] != t.source)
                            continue;
                        int match = -1;
                        for (int j = 0; j < people.Count; j++)
                            if (people[j] == t.destination && topics[j] == topics[i])
                                match = j;
                        if (match < 0)
                            people[i] = t.destination;
                        else
                        {
                            if (ticks[i] >= ticks[match])
                            {
                                ticks[match] = ticks[i];
                                values[match] = values[i];
                            }
                            AccessTools.Method(ViewData, "RemoveKnown").Invoke(current, new object[] { i });
                        }
                    }
                }
                var targets = Get<List<Pawn>>(current, "orderOther");
                var tracks = Get<IList>(current, "orderTrack");
                var ways = Get<List<int>>(current, "orderWay");
                for (int i = targets.Count - 1; i >= 0; i--)
                    if (t.Old(targets[i]))
                    {
                        if (t.pawn != null && CanInfluence(t.pawn))
                        {
                            int match = -1;
                            for (int j = 0; j < targets.Count; j++)
                                if (targets[j] == t.pawn && tracks[j] == tracks[i])
                                    match = j;
                            if (match < 0)
                            {
                                targets[i] = t.pawn;
                                continue;
                            }
                            ways[match] = ways[i];
                        }
                        AccessTools.Method(ViewData, "RemoveOrder").Invoke(current, new object[] { i });
                    }
                return;
            }

            var known = Get<List<int>>(current, "knownOther");
            for (int i = known.Count - 1; i >= 0; i--)
            {
                if (known[i] == t.destination)
                    AccessTools.Method(ViewData, "RemoveKnown").Invoke(current, new object[] { i });
                else if (known[i] == t.source)
                    known[i] = t.destination;
            }
            var orders = Get<List<Pawn>>(current, "orderOther");
            for (int i = orders.Count - 1; i >= 0; i--)
            {
                if (orders[i] == t.pawn)
                    AccessTools.Method(ViewData, "RemoveOrder").Invoke(current, new object[] { i });
                else if (t.Old(orders[i]))
                    orders[i] = t.pawn;
            }
        }
    }
}
