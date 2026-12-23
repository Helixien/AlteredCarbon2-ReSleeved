using System;
using System.Collections;
using System.Reflection;
using HarmonyLib;
using PawnSnapshot;
using Verse;

namespace AlteredCarbon
{
    internal static class IntimacyRejections
    {
        private static readonly Type Tracker = AccessTools.TypeByName("LoveyDoveySexWithEuterpe.Lovin.GameComponent_SeductionRejectionTracker");
        private static readonly Type Record = AccessTools.TypeByName("LoveyDoveySexWithEuterpe.RejectionRecord");
        private static readonly FieldInfo Rejections = Tracker?.GetField("rejections");
        private static readonly FieldInfo PawnA = Record?.GetField("pawnA");
        private static readonly FieldInfo PawnB = Record?.GetField("pawnB");
        private static readonly FieldInfo Tick = Record?.GetField("tick");
        private static readonly ConstructorInfo CreateRecord = Record?.GetConstructor([typeof(Pawn), typeof(Pawn), typeof(int)]);
        private static readonly FieldInfo Interval = AccessTools.TypeByName("LoveyDoveySexWithEuterpe.CommonChecks")?.GetField("minTicksBetweenFailedSeductions");

        private static bool TryGetTracker(out IList records, out int cutoff)
        {
            records = null;
            cutoff = 0;
            if (Rejections == null || PawnA?.FieldType != typeof(Pawn) || PawnB?.FieldType != typeof(Pawn)
                || Tick?.FieldType != typeof(int) || CreateRecord == null || Interval?.IsStatic != true
                || Interval.GetValue(null) is not int interval)
            {
                Log.WarningOnce("[Altered Carbon] Could not access Intimacy's rejection history. Rejections will not transfer.", 51497362);
                return false;
            }

            if (Current.Game?.GetComponent(Tracker) is not { } tracker)
                return false;

            records = Rejections.GetValue(tracker) as IList;
            cutoff = Find.TickManager.TicksGame - interval;
            return records != null;
        }

        public static void Capture(IntimacyCompatibilityEntry entry, Pawn pawn)
        {
            if (pawn.Dead || !TryGetTracker(out var records, out var cutoff))
                return;

            entry.rejections?.Clear();
            foreach (var record in records)
            {
                if (record == null)
                    continue;

                var a = (Pawn)PawnA.GetValue(record);
                var b = (Pawn)PawnB.GetValue(record);
                if (a != pawn && b != pawn)
                    continue;

                var other = a == pawn ? b : a;
                var tick = (int)Tick.GetValue(record);
                if (other == null || other == pawn || other.Discarded || tick <= cutoff)
                    continue;

                var source = other.GetRemoteStack()?.Source?.ThingHolder;
                entry.rejections ??= new();
                entry.rejections.Add(new IntimacyCompatibilityEntry.Rejection
                {
                    partner = source != null && source != pawn ? source : other,
                    tick = tick,
                    initiated = a == pawn
                });
            }
        }

        public static void Restore(IntimacyCompatibilityEntry entry, NeuralData data, Pawn pawn)
        {
            if (!TryGetTracker(out var records, out var cutoff))
                return;

            for (int i = records.Count - 1; i >= 0; i--)
            {
                var record = records[i];
                if (record != null && (Replaced((Pawn)PawnA.GetValue(record)) || Replaced((Pawn)PawnB.GetValue(record))))
                    records.RemoveAt(i);
            }

            if (entry.rejections == null)
                return;

            foreach (var rejection in entry.rejections)
            {
                if (rejection.tick <= cutoff)
                    continue;

                var other = ResolvePartner(rejection.partner, pawn);
                if (other == null || other == pawn || other.Dead || other.Discarded || other.IsEmptySleeve())
                    continue;

                var a = rejection.initiated ? pawn : other;
                var b = rejection.initiated ? other : pawn;
                records.Add(CreateRecord.Invoke([a, b, rejection.tick]));
            }

            bool Replaced(Pawn previous)
            {
                if (previous == pawn)
                    return true;
                if (previous == null || previous.thingIDNumber != data.PawnID)
                    return false;

                return previous.Dead || previous.IsEmptySleeve() || (previous == data.hostPawn
                    && (!data.isCopied || AlteredCarbonManager.Instance.suppressBodyChangeRegistration
                        || previous.GetNeuralStack()?.NeuralData == data));
            }
        }

        private static Pawn ResolvePartner(Thing partner, Pawn pawn)
        {
            if (partner is NeuralStack stack)
                return stack.needleCastingInto?.pawn ?? stack.NeuralData.hostPawn;

            var current = AlteredCarbonManager.Instance.GetCurrentBody(partner as Pawn);
            if (current == null || current.Discarded || current.GetRemoteStack()?.Needlecasted == true)
                return null;

            var remote = current.GetNeuralStack()?.needleCastingInto?.pawn;
            return remote != null && remote != pawn ? remote : current;
        }
    }
}
