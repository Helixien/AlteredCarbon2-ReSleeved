using System.Runtime.CompilerServices;
using Verse;

namespace AlteredCarbon;

// RJW takes Hero from a dead pawn as soon as its permissions are next updated, which can happen while the pawn
// is still being killed. A stack outlives its body, so the status the mind had is kept on the stack's hediff and
// used in place of the corpse's when the stack's data is copied from the dead body.
public class RJWHeroStatus : IExposable
{
    public bool hero;
    public string heroOwner;
    public bool ironman;

    // Records the pawn's current status on its stack hediffs. Called before RJW can clear it: when the pawn is
    // being killed, and when a mind is restored onto a body that's already dead.
    public static void Record(Pawn pawn)
    {
        if (!ModCompatibility.RimJobWorldIsActive)
            return;

        var hasNeuralStack = pawn.HasNeuralStack(out var neuralStack);
        var hasRemoteStack = pawn.HasRemoteStack(out var remoteStack);
        if (!hasNeuralStack && !hasRemoteStack)
            return;

        var status = FromRJW(pawn);
        if (hasNeuralStack)
            neuralStack.rjwHeroStatus = status;
        if (hasRemoteStack)
            remoteStack.rjwHeroStatus = status;
    }

    public static RJWHeroStatus GetRecorded(Pawn pawn)
    {
        if (pawn.HasNeuralStack(out var neuralStack) && neuralStack.rjwHeroStatus != null)
            return neuralStack.rjwHeroStatus;
        if (pawn.HasRemoteStack(out var remoteStack))
            return remoteStack.rjwHeroStatus;
        return null;
    }

    // Kept separate and not inlined, so RJW's types are only resolved when RJW is active.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static RJWHeroStatus FromRJW(Pawn pawn)
    {
        rjw.PawnData pawnData = rjw.PawnExtensions.GetRJWPawnData(pawn);
        if (pawnData == null)
        {
            return null;
        }
        return new RJWHeroStatus
        {
            hero = pawnData.Hero,
            heroOwner = pawnData.HeroOwner,
            ironman = pawnData.Ironman
        };
    }

    public void ExposeData()
    {
        Scribe_Values.Look(ref hero, "hero");
        Scribe_Values.Look(ref heroOwner, "heroOwner");
        Scribe_Values.Look(ref ironman, "ironman");
    }
}