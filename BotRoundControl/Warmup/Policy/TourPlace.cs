#nullable enable
using System.Collections.Generic;

namespace SCPSLBot.Warmup;

internal enum Activity { Visit, Fox, Guard, Controls }

// The active visitor collection owns reservations. A disconnect releases both
// reservations by removing one visitor, even in the middle of a transition.
internal sealed class TourPlace
{
    internal const int Visitors = 30;
    internal const int PoolSize = 5;
    internal const int ControlLanes = 4;
    internal int Seat { get; private set; } = -1;
    internal Activity Activity { get; private set; }
    internal int Slot { get; private set; } = -1;
    internal int Room => Activity == Activity.Controls ? Slot : Slot / PoolSize;
    internal int Station => Slot % PoolSize;

    internal bool Reserve(IEnumerable<TourPlace> active, Activity activity)
    {
        int limit = activity == Activity.Controls ? ControlLanes : Visitors;
        var taken = new bool[limit];
        foreach (var other in active)
        {
            if (ReferenceEquals(other, this)) continue;
            if (activity == Activity.Visit) taken[other.Seat] = true;
            else if (activity == other.Activity) taken[other.Slot] = true;
        }
        // Fill an existing room before opening another. Never move the
        // remaining occupants when a visitor leaves or switches sides.
        int free = System.Array.IndexOf(taken, false);
        if (free < 0) return false;
        if (activity is Activity.Fox or Activity.Guard)
        {
            // Earlier rooms may have emptied completely. Reuse a partially
            // filled room first so newcomers still see other players.
            for (int start = 0; start < limit; start += PoolSize)
            {
                if (System.Array.IndexOf(taken, true, start, PoolSize) < 0) continue;
                int available = System.Array.IndexOf(taken, false, start, PoolSize);
                if (available < 0) continue;
                free = available;
                break;
            }
        }
        Activity = activity;
        if (activity == Activity.Visit) Seat = free;
        else Slot = free;
        return true;
    }

    internal void LeavePractice()
    {
        Activity = Activity.Visit;
        Slot = -1;
    }
}
