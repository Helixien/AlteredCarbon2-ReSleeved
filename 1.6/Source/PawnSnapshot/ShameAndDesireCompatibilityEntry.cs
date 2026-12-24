using System;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace PawnSnapshot
{
    public sealed class ShameAndDesireCompatibilityEntry : ModCompatibilityEntry
    {
        private string tracks;
        private string ladders;
        private string acts;
        private string wishes;
        private string quirks;
        private bool quirksPending;
        private bool restoreFailed;
        private int pendingPawnId = -1;
        private int guestPawnId = -1;
        private WeakReference guestProfile;
        [ThreadStatic] private static Pawn reading;
        [ThreadStatic] private static object profile;
        private string inactiveMemoriesXml;
        private bool duplicatedWhileInactive;
        public static Action<ShameAndDesireCompatibilityEntry> DormantLoaded;
        public IExposable memories;
        public bool duplicate;
        public bool recoverAfterRemoval;
        public bool HasProfile => tracks != null;
        public bool Pending => pendingPawnId != -1;
        public bool PendingFor(Pawn pawn) => pendingPawnId == pawn.thingIDNumber;
        public bool QuirksPending => quirksPending;
        public bool RestoreFailed => restoreFailed;
        public bool CaptureFailed { get; set; }

        public ShameAndDesireCompatibilityEntry() { }

        public ShameAndDesireCompatibilityEntry(string modIdentifier) : base(modIdentifier) { }

        public static object CarryProfile(Pawn pawn) => pawn == reading ? profile : null;
        public static object ExistingProfile(Pawn pawn) => ShameAndDesire.Existing(pawn);

        public override void FetchData(Pawn pawn) => Capture(pawn, false);

        public void RefreshQuirks(Pawn pawn) => Capture(pawn, true);

        private void Capture(Pawn pawn, bool quirksOnly)
        {
            if (pawn == null || pawn.Dead && HasProfile || pendingPawnId == pawn.thingIDNumber)
                return;

            var previous = (reading, profile);
            try
            {
                CaptureFailed = false;
                var data = quirksOnly ? null : ExistingProfile(pawn);
                if (data == null)
                {
                    if (!recoverAfterRemoval && !quirksPending && !pawn.Dead && !pawn.Discarded && ShameAndDesire.Allowed(pawn))
                    {
                        var personal = ShameAndDesire.CaptureQuirks(pawn);
                        if (!HasProfile && !string.IsNullOrEmpty(personal))
                            tracks = ladders = acts = wishes = string.Empty;
                        if (HasProfile)
                            StoreQuirks(personal);
                    }
                    return;
                }
                (reading, profile) = (pawn, data);

                var capturedQuirks = quirksPending ? null : ShameAndDesire.CaptureQuirks(pawn);
                var capturedTracks = ShameAndDesire.Tracks.write(pawn);
                var capturedLadders = ShameAndDesire.Ladders.write(pawn);
                var capturedActs = ShameAndDesire.Acts.write(pawn);
                var capturedWishes = ShameAndDesire.Wishes.write(pawn);

                pendingPawnId = -1;
                TrackGuest(pawn, data);
                recoverAfterRemoval = restoreFailed = false;
                StoreQuirks(capturedQuirks);
                tracks = capturedTracks;
                ladders = capturedLadders;
                acts = capturedActs;
                wishes = capturedWishes;
            }
            catch (Exception exception)
            {
                CaptureFailed = true;
                Log.WarningOnce("[Altered Carbon] Could not capture Shame & Desire data: " + exception, 5402160);
            }
            finally
            {
                (reading, profile) = previous;
            }
        }

        private void StoreQuirks(string personal)
        {
            if (personal != null)
                quirks = personal;
            else if (quirks != null)
                quirksPending = true;
        }

        public void ClearForEmptySleeve()
        {
            quirksPending = restoreFailed = CaptureFailed = false;
            guestPawnId = pendingPawnId = -1;
            guestProfile = null;
            tracks = ladders = acts = wishes = quirks = string.Empty;
            recoverAfterRemoval = duplicate = duplicatedWhileInactive = false;
            memories = null;
            inactiveMemoriesXml = null;
        }

        public override void SetData(Pawn pawn, PawnRestoreOptions options)
        {
            if (tracks == null || pawn.Dead || options.IsDummyRestoration || !options.ChangeGlobalState)
                return;

            recoverAfterRemoval = false;
            Restore(pawn);
        }

        private void TrackGuest(Pawn pawn, object data)
        {
            if (!ShameAndDesire.IsGuest(data))
            {
                guestPawnId = -1;
                guestProfile = null;
                return;
            }
            guestPawnId = pawn.thingIDNumber;
            if (guestProfile?.Target != data)
                guestProfile = new WeakReference(data);
        }

        public bool RestoreIfPending(Pawn pawn, object data, bool recover = false)
        {
            if (reading == pawn || pawn.Dead || pawn.Discarded)
                return false;
            if (Pending)
            {
                if (pendingPawnId != pawn.thingIDNumber)
                    return false;
            }
            else if (!recover && (guestPawnId != pawn.thingIDNumber || guestProfile?.Target == data))
            {
                if (quirksPending)
                    Restore(pawn, data);
                if (guestPawnId == pawn.thingIDNumber)
                    TrackGuest(pawn, data);
                return false;
            }
            Restore(pawn);
            return !Pending;
        }

        public void MarkRestoreFailed(Pawn pawn)
        {
            pendingPawnId = pawn.thingIDNumber;
            guestPawnId = -1;
            guestProfile = null;
            restoreFailed = true;
        }

        private void Restore(Pawn pawn, object quirkProfile = null)
        {
            var previous = (reading, profile);
            try
            {
                if (quirkProfile == null)
                {
                    pendingPawnId = pawn.thingIDNumber;
                    guestPawnId = -1;
                    guestProfile = null;
                }
                if (!ShameAndDesire.Allowed(pawn))
                    return;

                (reading, profile) = (pawn, null);
                profile = quirkProfile ?? ShameAndDesire.For(pawn) ?? ShameAndDesire.FindGuest(pawn);
                if (profile == null)
                    return;

                if (quirkProfile != null)
                {
                    ShameAndDesire.RestoreProfile(pawn, profile, quirks, out quirksPending);
                    return;
                }

                ShameAndDesire.RestoreProfile(pawn, profile, quirks, out quirksPending, tracks, ladders, acts, wishes);
                TrackGuest(pawn, profile);
                pendingPawnId = -1;
                restoreFailed = false;
            }
            catch (Exception exception)
            {
                if (quirkProfile == null)
                    MarkRestoreFailed(pawn);
                Log.WarningOnce("[Altered Carbon] Could not restore Shame & Desire data: " + exception, 5402161);
            }
            finally
            {
                (reading, profile) = previous;
            }
        }

        public ShameAndDesireCompatibilityEntry CaptureBackup() => (ShameAndDesireCompatibilityEntry)MemberwiseClone();

        public void RollbackCapture(ShameAndDesireCompatibilityEntry previous, bool failed = true)
        {
            CopyProfile(previous);
            memories = previous.memories;
            guestPawnId = previous.guestPawnId;
            guestProfile = previous.guestProfile;
            pendingPawnId = previous.pendingPawnId;
            recoverAfterRemoval = previous.recoverAfterRemoval;
            restoreFailed = previous.restoreFailed;
            CaptureFailed = failed || previous.CaptureFailed;
        }

        public void PreservePendingQuirks(ShameAndDesireCompatibilityEntry source)
        {
            if (source.quirksPending)
            {
                quirks = source.quirks;
                quirksPending = true;
            }
        }

        private void CopyProfile(ShameAndDesireCompatibilityEntry source)
        {
            inactiveMemoriesXml = source.inactiveMemoriesXml;
            duplicatedWhileInactive = source.duplicatedWhileInactive;
            duplicate = source.duplicate;
            tracks = source.tracks;
            ladders = source.ladders;
            acts = source.acts;
            wishes = source.wishes;
            quirks = source.quirks;
            quirksPending = source.quirksPending;
        }

        public void MarkDormantCopy()
        {
            duplicate = true;
            duplicatedWhileInactive = inactiveMemoriesXml != null;
        }

        public void AwaitInstallation(Pawn pawn)
        {
            if (!HasProfile)
                return;
            pendingPawnId = pawn.thingIDNumber;
            guestPawnId = -1;
            guestProfile = null;
            restoreFailed = false;
        }

        public override void CopyFrom(ModCompatibilityEntry other)
        {
            var source = (ShameAndDesireCompatibilityEntry)other;
            memories = source.memories is ICloneable stored ? (IExposable)stored.Clone() : source.memories;
            CopyProfile(source);
            guestPawnId = pendingPawnId = -1;
            guestProfile = null;
            recoverAfterRemoval = restoreFailed = CaptureFailed = false;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref tracks, "tracks");
            Scribe_Values.Look(ref ladders, "ladders");
            Scribe_Values.Look(ref acts, "acts");
            Scribe_Values.Look(ref wishes, "wishes");
            Scribe_Values.Look(ref quirks, "quirks");
            Scribe_Values.Look(ref quirksPending, "quirksPending");
            Scribe_Values.Look(ref restoreFailed, "restoreFailed");
            int waiting = guestPawnId != -1 ? guestPawnId : pendingPawnId;
            Scribe_Values.Look(ref waiting, "pendingPawnId", -1);
            if (Scribe.mode != LoadSaveMode.Saving)
                pendingPawnId = waiting;
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                inactiveMemoriesXml = isActive ? null : InactiveMemories.Read();
                if (!isActive)
                    memories = null;
            }
            if (isActive)
                Scribe_Deep.Look(ref memories, "memories");
            else if (Scribe.mode == LoadSaveMode.Saving && inactiveMemoriesXml != null)
                InactiveMemories.Write(inactiveMemoriesXml);
            Scribe_Values.Look(ref duplicate, "duplicate");
            Scribe_Values.Look(ref duplicatedWhileInactive, "duplicatedWhileInactive");
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                if (isActive ? duplicate && duplicatedWhileInactive : HasProfile || duplicate || inactiveMemoriesXml != null)
                    DormantLoaded?.Invoke(this);
                if (isActive)
                    duplicatedWhileInactive = false;
            }
            if (Scribe.mode == LoadSaveMode.Saving && !isActive)
                recoverAfterRemoval = !duplicate && HasProfile && inactiveMemoriesXml != null;
            Scribe_Values.Look(ref recoverAfterRemoval, "recoverAfterRemoval");
            if (Scribe.mode == LoadSaveMode.LoadingVars && isActive && memories == null)
                recoverAfterRemoval = false;
        }

        private static class InactiveMemories
        {
            private static readonly FieldInfo Parent = AccessTools.Field(typeof(ScribeLoader), "curXmlParent");
            private static readonly PropertyInfo OuterXml = Parent.FieldType.GetProperty("OuterXml");
            private static readonly FieldInfo Writer = AccessTools.Field(typeof(ScribeSaver), "writer");
            private static readonly MethodInfo WriteRaw = Writer.FieldType.GetMethod("WriteRaw", new[] { typeof(string) });

            public static string Read()
            {
                if (!Scribe.EnterNode("memories"))
                    return null;
                try
                {
                    return (string)OuterXml.GetValue(Parent.GetValue(Scribe.loader));
                }
                finally
                {
                    Scribe.ExitNode();
                }
            }

            public static void Write(string xml) => WriteRaw.Invoke(Writer.GetValue(Scribe.saver), new object[] { xml });
        }
    }
}
