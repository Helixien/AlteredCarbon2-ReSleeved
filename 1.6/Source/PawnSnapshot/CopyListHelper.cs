using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using RimWorld;
using Verse;

namespace PawnSnapshot
{
    public static class CopyListHelper
    {
        public static List<T> CopyList<T>(this List<T> list)
        {
            if (list is null) return new List<T>();
            return list.ListFullCopy();
        }

        public static Dictionary<K, V> CopyDict<K, V>(this Dictionary<K, V> dict)
        {
            if (dict is null) return new Dictionary<K, V>();
            return dict.ToDictionary(x => x.Key, x => x.Value);
        }

        public static void CleanupList<T>(this List<T> list, Predicate<T> predicate = null)
        {
            if (list is null) return;

            if (predicate is null)
            {
                predicate = (x => x.IsNullValue());
            }

            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (predicate(list[i]))
                {
                    list.RemoveAt(i);
                }
            }
        }

        public static void CleanupDict<K, V>(this Dictionary<K, V> dict, Predicate<KeyValuePair<K, V>> predicate = null)
        {
            if (dict is null) return;
            if (predicate is null)
            {
                predicate = (x => x.Key.IsNullValue() || x.Value.IsNullValue());
            }
            dict.RemoveAll(predicate);
        }

        public static bool IsNullValue<T>(this T obj)
        {
            var isNull = obj is null;
            if (!isNull)
            {
                var field = typeof(T).GetField("def");
                if (field != null)
                {
                    if (field.GetValue(obj) is null)
                    {
                        isNull = true;
                    }
                }
            }
            return isNull;
        }

        public static T Clone<T>(this T obj)
        {
            var inst = obj.GetType().GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic);
            return (T)inst?.Invoke(obj, null);
        }

        // Clone() would share the DefMap's internal list of values, so records gained by one pawn would also be
        // added to every other pawn or snapshot with the same map.
        public static DefMap<D, V> CopyDefMap<D, V>(this DefMap<D, V> map) where D : Def, new() where V : new()
        {
            if (map is null) return null;

            var copy = new DefMap<D, V>();
            foreach (var pair in map)
            {
                copy[pair.Key] = pair.Value;
            }
            return copy;
        }

        // Entries are copied too, since changing a pawn's setting changes its entry in place.
        public static Dictionary<InventoryStockGroupDef, InventoryStockEntry> CopyStockEntries(this Dictionary<InventoryStockGroupDef, InventoryStockEntry> dict)
        {
            return dict?.ToDictionary(static x => x.Key, static x => new InventoryStockEntry { thingDef = x.Value.thingDef, count = x.Value.count });
        }

        // The relations are copied, while the relationship records they refer to are shared, as on pawns.
        public static List<VirtualPawnRelation> CopyVirtualRelations(this List<VirtualPawnRelation> list)
        {
            return list?.Where(static x => x?.record != null).Select(static x => new VirtualPawnRelation(x.def, x.record, x.startTicks)).ToList();
        }

        // Entries are copied too, since a baby's exposure is increased in place.
        public static List<Pawn_IdeoTracker.IdeoExposureWeight> CopyIdeoExposure(this List<Pawn_IdeoTracker.IdeoExposureWeight> list)
        {
            return list?.Where(static x => x?.ideo != null).Select(static x => new Pawn_IdeoTracker.IdeoExposureWeight(x.ideo, x.exposure)).ToList();
        }

        public static JoyToleranceSet CopyTolerances(this JoyToleranceSet set)
        {
            if (set is null) return null;

            return new JoyToleranceSet
            {
                tolerances = set.tolerances.CopyDefMap(),
                bored = set.bored.CopyDefMap()
            };
        }

        // Copied without its pawn and genes, which belong to the body.
        public static Trait CopyTrait(this Trait trait)
        {
            return new Trait(trait.def, trait.degree, trait.scenForced) { suppressedByTrait = trait.suppressedByTrait };
        }

        // Copied without its pawn, which is set once it's given to one.
        public static Inspiration CopyInspiration(this Inspiration inspiration)
        {
            if (inspiration?.def is null) return null;

            var copy = inspiration.Clone();
            copy.pawn = null;
            return copy;
        }

        public static void CopyFrom(this OutfitForcedHandler dest, OutfitForcedHandler src)
        {
            dest.ForcedApparel.Clear();
            if (src != null)
            {
                foreach (var apparel in src.ForcedApparel)
                {
                    dest.ForcedApparel.Add(apparel);
                }
            }
        }
    }
}
