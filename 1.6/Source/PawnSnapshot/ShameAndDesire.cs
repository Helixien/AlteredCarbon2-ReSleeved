using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace PawnSnapshot
{
    internal static class ShameAndDesire
    {
        private static readonly Type Component = AccessTools.TypeByName("ShameAndDesire.SDGameComponent");
        private static readonly Type Data = AccessTools.TypeByName("ShameAndDesire.SDPawnData");
        private static readonly Type Identity = AccessTools.TypeByName("ShameAndDesire.SDIdentity");
        private static readonly Type IdentityDef = AccessTools.TypeByName("ShameAndDesire.IdentityDef");

        public static readonly Func<Pawn, bool> Allowed = (Func<Pawn, bool>)AccessTools.TypeByName("ShameAndDesire.SDGate")
            .GetMethod("Allowed").CreateDelegate(typeof(Func<Pawn, bool>));
        public static readonly Func<Pawn, object> Find = (Func<Pawn, object>)Component.GetMethod("Find").CreateDelegate(typeof(Func<Pawn, object>));
        public static readonly Func<Pawn, object> For = (Func<Pawn, object>)Component.GetMethod("For").CreateDelegate(typeof(Func<Pawn, object>));

        private static readonly MethodInfo RereadOwned = Data.GetMethod("RereadOwned");
        private static readonly MethodInfo GiveGeneQuirks = Identity.GetMethod("GiveGeneQuirks");
        private static readonly MethodInfo IsPermanent = Identity.GetMethod("IsPermanent");
        private static readonly MethodInfo ConflictsWith = IdentityDef.GetMethod("ConflictsWith");
        private static readonly FieldInfo Quirk = IdentityDef.GetField("quirk");
        private static readonly FieldInfo[] Progress = new[] { "tracks", "ladders", "desireTracks", "desireValues" }
            .Select(name => AccessTools.Field(Data, name) ?? throw new MissingFieldException(Data.FullName, name)).ToArray();

        public static readonly (Func<Pawn, string> write, Action<Pawn, string> read) Tracks = Part("tracks");
        public static readonly (Func<Pawn, string> write, Action<Pawn, string> read) Ladders = Part("ladders");
        public static readonly (Func<Pawn, string> write, Action<Pawn, string> read) Acts = Part("acts");
        public static readonly (Func<Pawn, string> write, Action<Pawn, string> read) Wishes = Part("wishes");
        private static readonly (Func<Pawn, string> write, Action<Pawn, string> read) Quirks = Part("quirks");

        private static (Func<Pawn, string> write, Action<Pawn, string> read) Part(string name)
        {
            var carry = AccessTools.TypeByName("ShameAndDesire.PawnCarry");
            var parts = (IEnumerable<(string key, Func<Pawn, string> write, Action<Pawn, string> read)>)carry.GetField("Parts").GetValue(null);
            var part = parts.First(p => p.key == name);
            return (part.write, part.read);
        }

        public static void ClearProgress(object data)
        {
            foreach (var field in Progress)
                ((IList)field.GetValue(data)).Clear();
        }

        private static IEnumerable<Def> Identities => GenDefDatabase.GetAllDefsInDatabaseForDef(IdentityDef);

        private static IEnumerable<object> GeneticIdentities(Pawn pawn)
        {
            return Identities.Where(identity => (bool)IsPermanent.Invoke(null, new object[] { pawn, identity }));
        }

        public static string CaptureQuirks(Pawn pawn)
        {
            var names = Quirks.write(pawn);
            if (string.IsNullOrEmpty(names))
                return names;

            var inherited = GeneticIdentities(pawn).Select(identity => (string)Quirk.GetValue(identity));
            return string.Join(",", names.Split(',').Except(inherited));
        }

        public static void RestoreQuirks(Pawn pawn, object data, string saved)
        {
            if (saved != null && Quirks.write(pawn) is string current)
            {
                var genes = GeneticIdentities(pawn).ToList();
                var inherited = genes.Select(identity => (string)Quirk.GetValue(identity));
                var names = new HashSet<string>(current.Split(',').Intersect(inherited));
                foreach (var name in saved.Split(','))
                {
                    if (name.Length == 0)
                        continue;

                    var identity = Identities.FirstOrDefault(def => (string)Quirk.GetValue(def) == name);
                    if (identity == null || !genes.Any(gene => (bool)ConflictsWith.Invoke(identity, new[] { gene })))
                        names.Add(name);
                }
                Quirks.read(pawn, string.Join(",", names));
            }
            else
            {
                RereadOwned.Invoke(data, null);
            }

            GiveGeneQuirks.Invoke(null, new[] { data });
        }
    }
}
