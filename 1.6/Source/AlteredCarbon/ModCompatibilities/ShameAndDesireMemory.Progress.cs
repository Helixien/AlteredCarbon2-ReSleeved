using System.Collections;
using System.Collections.Generic;
using System.Linq;
using PawnSnapshot;
using Verse;

namespace AlteredCarbon
{
    internal sealed partial class ShameAndDesireMemory
    {
        private sealed class Progress : IExposable
        {
            private List<TrackHistory> tracks;
            private List<IExposable> scores;
            private int teacherFedTick = -1, studentsTaught, teacherChangeTick = -1;
            private int everydayHeldDay = -1, everydayHeld;

            public void ExposeData()
            {
                Scribe_Collections.Look(ref tracks, "tracks", LookMode.Deep);
                Scribe_Collections.Look(ref scores, "scores", LookMode.Deep);
                Scribe_Values.Look(ref teacherFedTick, "teacherFedTick", -1);
                Scribe_Values.Look(ref studentsTaught, "studentsTaught");
                Scribe_Values.Look(ref teacherChangeTick, "teacherChangeTick", -1);
                Scribe_Values.Look(ref everydayHeldDay, "everydayHeldDay", -1);
                Scribe_Values.Look(ref everydayHeld, "everydayHeld");
            }

            public static Progress Capture(object data)
            {
                return new Progress
                {
                    tracks = Get<IList>(data, "tracks").Cast<object>()
                        .Where(track => track != null && Get<Def>(track, "def") != null)
                        .Select(TrackHistory.Capture).ToList(),
                    scores = Get<IList>(data, "scoreEntries").OfType<IExposable>()
                        .Where(score => Get<Def>(score, "identity") != null)
                        .Select(score => CopyListHelper.Clone(score)).ToList(),
                    teacherFedTick = Get<int>(data, "teacherFedTick"),
                    studentsTaught = Get<int>(data, "studentsTaught"),
                    teacherChangeTick = Get<int>(data, "teacherChangeTick"),
                    everydayHeldDay = Get<int>(data, "everydayHeldDay"),
                    everydayHeld = Get<int>(data, "everydayHeld")
                };
            }

            public Progress DetachedCopy()
            {
                var copy = (Progress)MemberwiseClone();
                copy.tracks = tracks?.ConvertAll(track => track?.DetachedCopy());
                copy.scores = scores?.ConvertAll(score => score == null ? null : CopyListHelper.Clone(score));
                return copy;
            }

            public void Restore(object data)
            {
                if (tracks != null)
                {
                    foreach (var state in Get<IList>(data, "tracks"))
                    {
                        var def = Get<Def>(state, "def");
                        if (def != null)
                            tracks.FirstOrDefault(track => track?.name == def.defName)?.Restore(state);
                    }
                }

                var entries = Get<IList>(data, "scoreEntries");
                entries.Clear();
                if (scores != null)
                    foreach (var score in scores)
                        if (score != null && Get<Def>(score, "identity") != null)
                            entries.Add(CopyListHelper.Clone(score));
                data.GetType().GetMethod("RefreshScores").Invoke(data, null);

                Set(data, "teacherFedTick", teacherFedTick);
                Set(data, "studentsTaught", studentsTaught);
                Set(data, "teacherChangeTick", teacherChangeTick);
                Set(data, "everydayHeldDay", everydayHeldDay);
                Set(data, "everydayHeld", everydayHeld);
            }
        }

        private sealed class TrackHistory : IExposable
        {
            public string name;
            private int limitDay, talkDay;
            private float movedToday, talkedToday;
            private List<float> history;

            public void ExposeData()
            {
                Scribe_Values.Look(ref name, "name");
                Scribe_Values.Look(ref limitDay, "limitDay");
                Scribe_Values.Look(ref movedToday, "movedToday");
                Scribe_Values.Look(ref talkDay, "talkDay");
                Scribe_Values.Look(ref talkedToday, "talkedToday");
                Scribe_Collections.Look(ref history, "history", LookMode.Value);
            }

            public static TrackHistory Capture(object state) => new()
            {
                name = Get<Def>(state, "def").defName,
                limitDay = Get<int>(state, "limitDay"),
                movedToday = Get<float>(state, "movedToday"),
                talkDay = Get<int>(state, "talkDay"),
                talkedToday = Get<float>(state, "talkedToday"),
                history = new List<float>(Get<List<float>>(state, "history"))
            };

            public TrackHistory DetachedCopy()
            {
                var copy = (TrackHistory)MemberwiseClone();
                copy.history = history == null ? null : new List<float>(history);
                return copy;
            }

            public void Restore(object state)
            {
                Set(state, "limitDay", limitDay);
                Set(state, "movedToday", movedToday);
                Set(state, "talkDay", talkDay);
                Set(state, "talkedToday", talkedToday);
                Set(state, "history", history == null ? new List<float>() : new List<float>(history));
            }
        }
    }
}
