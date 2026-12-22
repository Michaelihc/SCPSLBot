using Unity.Jobs;
using UnityEngine;

namespace SCPSLBot.AI.FirstPersonControl.Perception
{
    internal interface ISense
    {
        void ProcessSensedItems();
    }

    internal interface IColliderSense : ISense
    {
        int CandidateLayers { get; }
        void ProcessEnter(Collider other);
        void ProcessExit(Collider other);
        void ClearCandidates();
        JobHandle? ScheduleSight();
        void ReadSightResults();
    }
}
