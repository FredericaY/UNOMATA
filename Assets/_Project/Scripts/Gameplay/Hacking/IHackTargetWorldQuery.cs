using QFramework;
using UnityEngine;

namespace Unomata.Gameplay
{
    public interface IHackTargetWorldQuery : IUtility
    {
        void SetIgnoredColliders(int[] ids);
        bool IsInsideObstacle(Vector3 origin, float radius, int mask);
        ShotHit Raycast(Vector3 origin, Vector3 direction, float range, int mask);
        void Clear();
    }
}
