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
        private void RestoreFixation(object data, Transfer t)
        {
            Set(data, "fixationCooldownUntil", fixationCooldownUntil);
            Set(data, "nextFixationCheck", nextFixationCheck);
            Set(data, "nextActionTick", nextActionTick);
            Set(data, "lastActivityTick", lastActivityTick);
            Set(data, "lastEnded", lastEnded?.Restore(t.Resolve));
            var next = pending == null ? null : GenDefDatabase.GetDefSilentFail(SD("FixationDef"), pending, false);
            Set(data, "pending", ValidDefinition(data, next) ? next : null);
            var fixation = active?.Restore(t.Resolve);
            if (fixation != null && !ValidFixation(data, fixation, active.HadTarget))
            {
                ClearWatch(fixation, t.pawn);
                fixation = null;
            }
            if (fixation?.GetType().Name == "Fixation_Step")
                RemapIds(Get<List<int>>(fixation, "countedWith"), t.Id, t.destination);
            Set(data, "active", fixation);
            if (fixation == null)
                SD("FixationMoments").GetMethod("ClearStage").Invoke(null, new object[] { t.pawn });
        }

        private static bool ValidDefinition(object data, Def def)
        {
            if (def == null || Get<object>(def, "theme") is not { } theme || !(bool)Property(theme, "IsActive"))
                return false;
            var pawn = Get<Pawn>(data, "pawn");
            if (!Allowed(pawn))
                return false;
            if (def.defName is "SD_Duty_Win" or "SD_Fix_VisitMember" && RecognizedHead() != pawn)
                return false;
            if (def.defName is "SD_Fix_SeeLover" or "SD_Fix_SeeAnyone"
                && (!ExposureOn || (bool)SD("Detection.InfoHelper").GetMethod("IsBlind").Invoke(null, new object[] { pawn })
                    || def.defName == "SD_Fix_SeeLover" && !LovePartnerRelationUtility.HasAnyLovePartner(pawn, false)))
                return false;
            var system = SD("FixationSystem");
            var kind = Get<object>(def, "kind");
            string name = kind.ToString();
            if (name == "Growth" && Get<Def>(def, "track") == null
                || (name == "Expression" || name == "LettingGo") && Get<Def>(def, "identity") == null
                || Get<bool>(def, "goalWithLover") && !LovePartnerRelationUtility.HasAnyLovePartner(pawn, false))
                return false;
            if (name == "Growth" || name == "Expression" || name == "Role" || name == "LettingGo" && Get<bool>(def, "offeredByChance"))
                return (bool)system.GetMethod("CanOffer").Invoke(null, new object[] { data, def });

            if (name != "TurningPoint" && name != "LettingGo")
                return false;
            var identity = Get<object>(def, "identity");
            var settings = Property(SD("SDMod"), "Settings");
            if (identity == null || !(bool)settings.GetType().GetMethod("KindEnabled").Invoke(settings, new[] { kind })
                || !(bool)system.GetMethod("Prerequisites").Invoke(null, new object[] { data, def }))
                return false;
            if (Get<bool>(def, "sexual") && AccessTools.TypeByName("rjw.xxx")?.GetMethod("is_asexual", new[] { typeof(Pawn) })
                ?.Invoke(null, new object[] { pawn }) is not false)
                return false;

            bool Forbidden(object situation)
            {
                var law = SD("LawResolver");
                var stance = law.GetMethod("Stance").Invoke(null, new object[] { pawn, situation, null });
                return (bool)law.GetMethod("Forbids").Invoke(null, new[] { stance });
            }
            if (Get<object>(def, "requireLawAllows") is { } allow && Forbidden(allow)
                || Get<object>(def, "requireLawForbids") is { } forbid && !Forbidden(forbid))
                return false;

            var identities = SD("SDIdentity");
            bool Has(object id) => id != null && (bool)identities.GetMethod("Has").Invoke(null, new[] { pawn, id });
            if (Has(Get<object>(def, "notForIdentity")))
                return false;
            if (name == "TurningPoint")
                return !Has(identity) && (bool)identities.GetMethod("CanGrow").Invoke(null, new[] { data, identity });
            return Has(identity) && !(bool)identities.GetMethod("IsPermanent").Invoke(null, new[] { pawn, identity });
        }

        private static bool ValidFixation(object data, object fixation, bool hadTarget)
        {
            var pawn = Get<Pawn>(data, "pawn");
            var def = Get<Def>(fixation, "def");
            var target = Get<Pawn>(fixation, "target");
            var urge = Get<float>(fixation, "urge");
            if (Get<Pawn>(fixation, "pawn") != pawn || Get<bool>(fixation, "ended") || !(urge >= 0f && urge < 100f)
                || !ValidDefinition(data, def))
                return false;

            bool lover = Get<bool>(def, "targetsLover");
            bool withLover = (bool)Property(fixation, "WithLover");
            if ((hadTarget || lover) && target == null || target != null && (target == pawn || !Allowed(target))
                || withLover && !LovePartnerRelationUtility.HasAnyLovePartner(pawn, false)
                || target != null && (lover || withLover) && !LovePartnerRelationUtility.LovePartnerRelationExists(pawn, target)
                || (bool)AccessTools.Method(SD("FixationSystem"), "HeadGone").Invoke(null, new[] { fixation }))
                return false;
            if (fixation.GetType().Name is "Fixation_HeadDuty" or "Fixation_HeadWin")
                return ValidDuty(fixation, pawn, target);
            if (Watching(fixation))
                return ValidWatch(fixation, pawn, target);
            if (fixation.GetType().Name != "Fixation_Step")
                return true;

            var ladder = Get<Def>(def, "ladder");
            if (ladder == null || Property(fixation, "Step") is not { } step || !(bool)Property(ladder, "IsActive")
                || Get<bool>(ladder, "needsLover") && !LovePartnerRelationUtility.HasAnyLovePartner(pawn, false))
                return false;
            var state = Get<IList>(data, "ladders").Cast<object>().FirstOrDefault(row => Get<Def>(row, "def") == ladder);
            var track = Get<IList>(data, "tracks").Cast<object>().FirstOrDefault(row => Get<Def>(row, "def") == Get<Def>(ladder, "track"));
            if (state == null || track == null || Get<int>(fixation, "step") !=
                (int)SD("Ladders").GetMethod("StepAt").Invoke(null, new[] { state, Get<object>(track, "value") }))
                return false;

            var role = Get<object>(step, "target");
            string kind = role.ToString();
            bool courts = Get<bool>(ladder, "courts") && (kind == "Anyone" || kind == "NotLover");
            if (target == null)
                return !courts && kind != "Lover" && kind != "SeeLover" && kind != "Head";
            if (kind == "SeeLover")
                return LovePartnerRelationUtility.LovePartnerRelationExists(pawn, target);
            if (!(bool)SD("LadderSteering").GetMethod("Allows").Invoke(null, new[] { role, pawn, target }))
                return false;
            return !courts || Get<Pawn>(state, "courting") == target
                && (bool)AccessTools.Method(SD("Courting"), "Courtable").Invoke(null, new object[] { pawn, target, state, false });
        }
    }
}
