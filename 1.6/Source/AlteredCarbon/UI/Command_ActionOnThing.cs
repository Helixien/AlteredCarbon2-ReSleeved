using RimWorld;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;

namespace AlteredCarbon
{
    [HotSwappable]
    public abstract class Command_ActionOnThing : Command_Action
    {
        protected Thing source;
        protected CommandInfo info;

        public Command_ActionOnThing(Thing source, CommandInfo info)
        {
            this.info = info;
            this.source = source;
            this.icon = ContentFinder<Texture2D>.Get(info.icon);
            this.activateSound = SoundDefOf.Tick_Tiny;
            this.action = delegate ()
            {
                if (this.Things.Any())
                {
                    this.BeginTargeting();
                }
            };
            this.TryDisableCommand(info);
        }

        public abstract HashSet<Thing> Things { get; }

        // The thing the action is used on when the given thing is clicked.
        protected virtual Thing GetTarget(Thing clicked) => clicked;

        public virtual IEnumerable<FloatMenuOption> FloatMenuOptions
        {
            get
            {
                var things = Things;
                foreach (var thing in Things)
                {
                    yield return new FloatMenuOption(thing.LabelCap, delegate ()
                    {
                        info.action(thing);
                        Find.Targeter.StopTargeting();
                    }, iconThing: thing, iconColor: Color.white);
                }
            }
        }

        public void BeginTargeting()
        {
            Find.Targeter.BeginTargeting(new TargetingParameters
            {
                canTargetPawns = true,
                canTargetItems = true,
                mapObjectTargetsMustBeAutoAttackable = false,
                validator = (TargetInfo x) => Things.Contains(GetTarget(x.Thing)),
            }, delegate (LocalTargetInfo x)
            {
                info.action(GetTarget(x.Thing));
                if (Event.current.shift)
                {
                    BeginTargeting();
                }
            });
        }

        public override void ProcessInput(Event ev)
        {
            if (ev.button == 0)
            {
                var list = FloatMenuOptions.ToList();
                if (list.Any() is false)
                {
                    list.Add(new FloatMenuOption("None".Translate(), null));
                }
                Find.WindowStack.Add(new FloatMenu(list));
            }
            base.ProcessInput(ev);
        }
    }
}