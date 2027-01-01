using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using RimWorld;
using HarmonyLib;
using Verse;

namespace AlteredCarbon
{
    internal sealed partial class ShameAndDesireMemory
    {
        private enum TimerRule
        {
            Mind, Choice, Pair, Lovers, Cancel, Role, HeadPair, Covered, Stuffed, Evidence, Many,
            Encounter, Pregnancy, Child, Court, Outfit
        }

        private sealed class ThemeTimer
        {
            private readonly string[] parts;
            private readonly int first, count, stride;
            private readonly TimerRule rule;
            private string Last => parts[parts.Length - 1];
            private int Slot(int offset) => first + offset * stride;

            private ThemeTimer(string[] parts, int first, int count, TimerRule rule, int stride = 1)
            {
                this.parts = parts;
                this.first = first;
                this.count = count;
                this.stride = stride;
                this.rule = rule;
            }

            private static bool Number(string token, out int id) =>
                int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out id)
                && (token.Length == 1 || token[0] != '0');

            private static bool EvidenceToken(string token) => token == "c?" || token.Length > 1
                && token[0] is 'a' or 'c' && Number(token.Substring(1), out _);

            private static bool SourceToken(string token, char marker)
            {
                int index = token.IndexOf(marker);
                return index > 0 && Number(token.Substring(0, index), out int id) && id > 0
                    && EvidenceToken(token.Substring(index));
            }

            internal static ThemeTimer Parse(string key)
            {
                if (!key.StartsWith("SD.Core.", StringComparison.Ordinal)
                    && !key.StartsWith("SD.Clothes.", StringComparison.Ordinal)
                    && !key.StartsWith("SD.Exposure.", StringComparison.Ordinal)
                    && !key.StartsWith("SD.Preferences.", StringComparison.Ordinal)
                    && !key.StartsWith("SD.Infidelity.", StringComparison.Ordinal)
                    && !key.StartsWith("SD.Harem.", StringComparison.Ordinal))
                    return null;
                var p = key.Split('.');
                int length = p.Length;
                if (length < 4)
                    return null;
                string last = p[length - 1];
                ThemeTimer Match(TimerRule rule, int count = 1, int first = 3, int suffix = 0)
                {
                    if (length != first + count + suffix)
                        return null;
                    for (int i = first; i < first + count; i++)
                        if (!Number(p[i], out int id) || id <= 0)
                            return null;
                    return new ThemeTimer(p, first, count, rule);
                }

                bool Mark(string token) => int.TryParse(token, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _);

                ThemeTimer Outfit(bool wearer, bool piece = false)
                {
                    if (length < 6 || !Number(p[3], out int shown) || shown <= 0 || !Number(last, out int watcher) || watcher <= 0)
                        return null;
                    if (piece ? p.Skip(4).Take(length - 5).Any(string.IsNullOrEmpty) : length != 6 || !Mark(p[4]) || shown == watcher)
                        return null;
                    return wearer ? new ThemeTimer(p, 3, 2, TimerRule.Outfit, length - 4)
                        : new ThemeTimer(p, length - 1, 2, TimerRule.Outfit, 4 - length);
                }

                switch (p[1] + "." + p[2])
                {
                    case "Core.Approach":
                    case "Core.PromisedDate":
                    case "Core.HelpingHand":
                    case "Core.OutfitWords" when length == 4:
                    case "Preferences.CostumeLiked":
                    case "Preferences.PlaysPart":
                        return Match(TimerRule.Mind);
                    case "Core.OutfitWords":
                    case "Core.OutfitTold":
                        return Mark(last) ? Match(TimerRule.Mind, suffix: 1) : null;
                    case "Preferences.OutfitTold":
                        return p[3] is "Liked" or "Noticed" ? Match(TimerRule.Mind, first: 4) : null;
                    case "Clothes.Seen":
                    case "Preferences.Underneath":
                    case "Preferences.Undressed":
                        return Outfit(wearer: false);
                    case "Clothes.Noticed":
                        return Outfit(wearer: true);
                    case "Exposure.NakedPiece":
                        return Outfit(wearer: false, piece: true);
                    case "Core.ApproachNo":
                    case "Infidelity.HeldBack":
                    case "Infidelity.Stares":
                    case "Preferences.WeddingClothes":
                        return Match(TimerRule.Pair, 2);
                    case "Harem.CaughtTheEye":
                        return Match(TimerRule.Court);
                    case "Exposure.SceneShowOff":
                    case "Exposure.ShowAudienceLeft":
                    case "Exposure.SeenInPublic":
                    case "Preferences.CumWeather":
                    case "Infidelity.SwapRaise":
                    case "Harem.OrgyRest":
                        return Match(TimerRule.Mind);
                    case "Exposure.Defies":
                    case "Exposure.DefiesPaid":
                    case "Exposure.Complies":
                        return Match(TimerRule.Choice);
                    case "Exposure.ManyShown":
                    case "Exposure.CoverWalk":
                        return Number(last, out _) ? Match(TimerRule.Covered, suffix: 1) : null;
                    case "Exposure.SeenDeflating":
                    case "Preferences.Stuffed":
                    case "Infidelity.Trophy" when p[3] == "Deflating":
                        return last == "none" || last.Split(',').All(token => SourceToken(token, 'a'))
                            ? Match(TimerRule.Stuffed, 1, p[1] == "Infidelity" ? 4 : 3, 1) : null;
                    case "Preferences.OnMe":
                    case "Preferences.OnThem":
                        return EvidenceToken(last) && last[0] == 'c' ? Match(TimerRule.Evidence, suffix: 1) : null;
                    case "Preferences.Opinion":
                        return p[3] == "Kind" ? (last.Length > 0 ? Match(TimerRule.Pair, 2, 4, 1) : null) : Match(TimerRule.Pair, 2);
                    case "Infidelity.Compare":
                        return length >= 6 && p.Skip(3).Take(length - 5).All(s => s.Length > 0)
                            ? Match(TimerRule.Pair, 2, length - 2) : null;
                    case "Infidelity.CleanUp":
                    case "Infidelity.MouthOnly":
                    case "Infidelity.MineAgain":
                    case "Infidelity.SeduceCredit":
                        return last.Length == 0 ? Match(TimerRule.Cancel, 2, 3, 1) : null;
                    case "Infidelity.CuckoldAfter":
                    case "Infidelity.MarkBack":
                        return Match(TimerRule.Lovers, 2);
                    case "Infidelity.Collected":
                    case "Infidelity.Trophy":
                        return EvidenceToken(last) ? Match(TimerRule.Evidence, 2, 3, 1) : null;
                    case "Infidelity.Marked":
                    case "Harem.HeadsMark":
                        return p[3] is "0" or "1" or "2" && EvidenceToken(last)
                            ? Match(TimerRule.Evidence, p[1] == "Harem" ? 1 : 2, 4, 1) : null;
                    case "Infidelity.Many":
                        return length >= 6 && p.Skip(5).All(token => SourceToken(token, 'c'))
                            ? Match(TimerRule.Many, 2, 3, length - 5) : null;
                    case "Infidelity.Nursing":
                    case "Harem.NursesHeir":
                    case "Harem.SacredBorn":
                        return Match(TimerRule.Child, 2);
                    case "Harem.Heirs":
                    case "Harem.InduceLactation":
                        return Match(TimerRule.Role);
                    case "Harem.HeadsTaste":
                        return Match(TimerRule.HeadPair, 2);
                    case "Harem.BredByAnother":
                    case "Harem.CourtSeesChild":
                    case "Harem.Defiled":
                    case "Harem.PartnerHeadsChild":
                        return Number(last, out _) ? Match(TimerRule.Pregnancy, suffix: 1) : null;
                    case "Harem.ChildNews":
                        return last.Length > 0 ? Match(TimerRule.Pair, 2, 3, 1) : null;
                    case "Harem.Claim":
                    case "Harem.HeadSold":
                        return Number(last, out _) ? Match(TimerRule.Encounter, p[2] == "Claim" ? 2 : 1, 3, 1) : null;
                    case "Harem.Proof":
                        return EvidenceToken(last) ? Match(TimerRule.Evidence, 3, 3, 1) : null;
                    default:
                        return null;
                }
            }

            internal bool Cancel => rule == TimerRule.Cancel;

            internal bool Includes(int id)
            {
                for (int i = 0; i < count; i++)
                    if (parts[Slot(i)] == id.ToString())
                        return true;
                return false;
            }

            internal string Remap(Func<int, int> map, Transfer transfer)
            {
                if (Cancel)
                    return null;
                var mapped = (string[])parts.Clone();
                for (int index = 0; index < count; index++)
                {
                    int i = Slot(index);
                    int id = int.Parse(parts[i]);
                    if (transfer?.copy == true && i == first && id != transfer.source)
                        return null;
                    int next = map(id);
                    if (next <= 0)
                        return null;
                    mapped[i] = next.ToString();
                    for (int j = 0; j < index; j++)
                        if (mapped[Slot(j)] == mapped[i]
                            && !(rule == TimerRule.Outfit && parts[Slot(j)] == parts[i]))
                            return null;
                }
                try
                {
                    if (transfer != null && !Valid(transfer))
                        return null;
                }
                catch (Exception ex)
                {
                    Log.WarningOnce("[Altered Carbon] Could not verify a Shame & Desire cooldown: " + ex, 5402173);
                    return null;
                }
                return string.Join(".", mapped);
            }

            private static bool Head(Pawn pawn) => Get<Func<Pawn, bool>>(SD("ThemeLinks"), "IsHaremHead")(pawn);

            private bool Valid(Transfer transfer)
            {
                if (rule == TimerRule.Mind)
                    return true;
                Pawn Person(int offset) => transfer.Resolve(int.Parse(parts[Slot(offset)]));
                var owner = Person(0);
                if (owner == null || !PartnerAllowed(owner))
                    return false;
                var other = count > 1 ? Person(1) : null;
                if (count > 1 && (other == null || rule != TimerRule.Child && !PartnerAllowed(other)))
                    return false;
                switch (rule)
                {
                    case TimerRule.Court:
                        return !transfer.copy && RecognizedHead() is { } head
                            && (bool)SD("HaremRules").GetMethod("IsMember").Invoke(null, new object[] { head, owner });
                    case TimerRule.Choice:
                        if (!ExposureOn || owner.Drafted || IsPrude(owner))
                            return false;
                        var cover = SD("Exposure.CoverBody");
                        return (bool)cover.GetMethod("MayCover").Invoke(null, new object[] { owner })
                            && !(bool)cover.GetMethod("ShyByNature").Invoke(null, new object[] { owner })
                            && AccessTools.Method(cover, "Show").Invoke(null, new object[] { owner }) is float value && value >= 0f;
                    case TimerRule.Lovers:
                        return LovePartnerRelationUtility.LovePartnerRelationExists(owner, other);
                    case TimerRule.Role:
                    case TimerRule.HeadPair:
                        return !transfer.copy && Head(owner);
                    case TimerRule.Covered:
                        return Fluid("LastCoveredTick", owner) is int covered && covered.ToString() == Last
                            && Fluid("CoveredBy", owner) is Pawn;
                    case TimerRule.Stuffed:
                        return Last != "none" && (string)Fluid("StuffingKey", owner) == Last;
                    case TimerRule.Evidence:
                        return ValidEvidence(owner, other, count == 3 ? Person(2) : null);
                    case TimerRule.Many:
                        if (!LovePartnerRelationUtility.LovePartnerRelationExists(owner, other))
                            return false;
                        var givers = (List<Pawn>)Fluid("CoveredByAll", other);
                        return givers.Count == parts.Length - 5 && parts.Skip(5).All(token =>
                            givers.Any(g => g.thingIDNumber + (string)Fluid("Evidence", other, g, true) == token));
                    case TimerRule.Encounter:
                        int id = int.Parse(Last);
                        return id > 0 && (Get<System.Collections.IDictionary>(SD("Encounters"), "byId").Contains(id)
                            || SD("EncounterStory").GetMethod("EntryOf").Invoke(null, new object[] { owner, id }) != null);
                    case TimerRule.Pregnancy:
                        int loadId = int.Parse(Last);
                        return (parts[2] != "BredByAnother" || Head(owner))
                            && PawnsFinder.AllMapsWorldAndTemporary_AliveOrDead.Any(p => p != null && !p.Discarded
                                && p.health?.hediffSet?.hediffs?.Any(h => h.loadID == loadId
                                    && (bool)SD("PregnancyLook").GetMethod("IsPregnancy").Invoke(null, new object[] { h })) == true);
                    default:
                        return true;
                }
            }

            private static object Fluid(string method, params object[] args) =>
                SD("BodyFluids").GetMethod(method).Invoke(null, args);

            private bool ValidEvidence(Pawn owner, Pawn other, Pawn giver)
            {
                bool Matches(Pawn carrier, Pawn source)
                {
                    if (carrier == null || source == null || carrier == source || Last == "c?" || Last == "a0")
                        return false;
                    bool covered = Last[0] == 'c';
                    return (string)Fluid("Evidence", carrier, source, covered) == Last
                        && (!covered || ((List<Pawn>)Fluid("CoveredByAll", carrier)).Contains(source));
                }

                var pawns = PawnsFinder.AllMapsWorldAndTemporary_AliveOrDead;
                switch (parts[2])
                {
                    case "OnMe":
                        return ((List<Pawn>)Fluid("CoveredByAll", owner)).Any(p => Matches(owner, p));
                    case "OnThem":
                        return pawns.Any(p => p != null && !p.Discarded && Matches(p, owner));
                    case "Marked":
                        return pawns.Any(p => p != null && !p.Discarded && LovePartnerRelationUtility.LovePartnerRelationExists(owner, p)
                            && Matches(p, other));
                    case "HeadsMark":
                        return pawns.Any(p => p != null && !p.Discarded && Head(p) && Matches(owner, p));
                    case "Proof":
                        return giver != null && PartnerAllowed(giver) && Matches(other, giver);
                    default:
                        return Matches(owner, other);
                }
            }
        }

        private static void CheckPartTimers(Pawn pawn)
        {
            if (Preferences.Type == null || Cooldowns is not { } current)
                return;
            string prefix = "SD.Preferences.NewPart." + pawn.thingIDNumber + ".";
            foreach (var key in current.Keys.Where(key => key.StartsWith(prefix, StringComparison.Ordinal)).ToList())
            {
                string name = key.Substring(prefix.Length);
                if (name.Length > 0 && GenDefDatabase.GetDefSilentFail(PreferenceTypes.Definition, name, false) is Def def
                    && Get<bool>(def, "self") && !(bool)def.GetType().GetMethod("CanHold").Invoke(def, new object[] { pawn }))
                    current.Remove(key);
            }
        }

        private static void CancelThemeActions(int id)
        {
            if (Cooldowns is not { } current)
                return;
            foreach (var key in current.Keys.Where(key => key.StartsWith("SD.Infidelity.", StringComparison.Ordinal)
                && ThemeTimer.Parse(key) is { Cancel: true } action && action.Includes(id)).ToList())
                current.Remove(key);
        }
    }
}
