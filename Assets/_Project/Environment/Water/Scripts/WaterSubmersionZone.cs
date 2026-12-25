using UnityEngine;

namespace PrototipoMove.Environment.Water
{
    /// <summary>
    /// Flat-surface water body zone (lakes, ponds, pools, straight canals).
    /// Top face of the BoxCollider defines the exact Water Surface Y.
    /// Executes AFTER ThirdPersonCamera (DefaultExecutionOrder 500) so per-pixel underwater
    /// waterline and shader-driven ripples stay 100% locked with zero 1-frame lag.
    /// </summary>
    [DefaultExecutionOrder(500)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoxCollider))]
    public sealed class WaterSubmersionZone : MonoBehaviour, IWaterSurfaceBody
    {
        [Header("Shared Global Configuration")]
        [SerializeField] private WaterGlobalConfig globalConfig;

        private BoxCollider _zoneCollider;

        public WaterGlobalConfig GlobalConfig => globalConfig;
        public float WaterSurfaceY => _zoneCollider != null ? _zoneCollider.bounds.max.y : transform.position.y;

        private void Awake()
        {
            CacheCollider();
        }

        private void OnEnable()
        {
            CacheCollider();
            WaterGlobalController.Register(this);
        }

        private void OnDisable()
        {
            WaterGlobalController.Unregister(this);
        }

        private void LateUpdate()
        {
            WaterGlobalController.TickFrame();
        }

        public void ConfigureGlobalConfig(WaterGlobalConfig config)
        {
            globalConfig = config;
            CacheCollider();
        }

        public bool TrySampleWaterSurface(Vector3 worldPos, float lateralPadding, out float surfaceY, out float bottomY)
        {
            if (_zoneCollider == null) _zoneCollider = GetComponent<BoxCollider>();
            if (_zoneCollider == null)
            {
                surfaceY = 0f;
                bottomY = 0f;
                return false;
            }

            Bounds b = _zoneCollider.bounds;
            if (worldPos.x >= b.min.x - lateralPadding && worldPos.x <= b.max.x + lateralPadding &&
                worldPos.z >= b.min.z - lateralPadding && worldPos.z <= b.max.z + lateralPadding)
            {
                surfaceY = b.max.y;
                bottomY = b.min.y;
                return true;
            }

            surfaceY = 0f;
            bottomY = 0f;
            return false;
        }

        private void CacheCollider()
        {
            if (_zoneCollider == null) _zoneCollider = GetComponent<BoxCollider>();
            if (_zoneCollider != null) _zoneCollider.isTrigger = true;
        }
    }
}
