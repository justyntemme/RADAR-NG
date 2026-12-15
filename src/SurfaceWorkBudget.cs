using System;

namespace RDA
{
    // Cooperative: an individual physics call cannot be preempted. Once it returns,
    // no further expensive operation starts if it exhausted the elapsed-time budget.
    internal sealed class SurfaceWorkBudget
    {
        private double _milliseconds;
        private int _queryLimit;
        internal int Entries { get; private set; }
        internal int Queries { get; private set; }
        internal bool Yielded { get; private set; }
        internal void Begin(double milliseconds,int queryLimit)
        {
            _milliseconds=SurfaceSearchMath.Finite(milliseconds)?Math.Max(0,milliseconds):0;
            _queryLimit=Math.Max(0,Math.Min(32,queryLimit)); Entries=Queries=0; Yielded=false;
        }
        private bool Within(double elapsed) => SurfaceSearchMath.Finite(elapsed) && elapsed>=0 && elapsed<_milliseconds;
        internal bool TryEntry(double elapsed)
        {
            if (!Within(elapsed) || Entries>=64 || Queries+4>_queryLimit) { Yielded=true; return false; }
            Entries++; return true;
        }
        internal bool TryQuery(double elapsed)
        {
            if (!Within(elapsed) || Queries>=_queryLimit) { Yielded=true; return false; }
            Queries++; return true;
        }
    }
}
