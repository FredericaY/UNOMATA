using UnityEngine;

namespace Unomata.Gameplay
{
    /// <summary>Owns independent query buffers; never changes the shooting utility's filters.</summary>
    public sealed class UnityHackTargetWorldQuery : IHackTargetWorldQuery
    {
        private readonly UnityShotWorldQuery _world = new UnityShotWorldQuery();
        public void SetIgnoredColliders(int[] ids) => _world.SetIgnoredColliders(ids);
        public bool IsInsideObstacle(Vector3 origin, float radius, int mask) => _world.IsInsideObstacle(origin, radius, mask);
        public ShotHit Raycast(Vector3 origin, Vector3 direction, float range, int mask) => _world.Raycast(origin, direction, range, mask);
        public void Clear() => _world.Clear();
    }
}
