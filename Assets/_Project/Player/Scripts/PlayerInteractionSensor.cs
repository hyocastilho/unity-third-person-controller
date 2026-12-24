using PrototipoMove.Core;
using UnityEngine;

namespace PrototipoMove.Player
{
    /// <summary>
    /// Sensor espacial zero-GC que detecta o IInteractable mais próximo na layer Interactable
    /// e publica o foco no InteractionPromptRegistry para a UI.
    /// </summary>
    public sealed class PlayerInteractionSensor
    {
        private const int MaxDetectedColliders = 12;
        private const float ScanInterval = 0.10f;
        private const float DefaultInteractRadius = 1.75f;

        private readonly Transform _owner;
        private readonly Collider[] _overlapBuffer = new Collider[MaxDetectedColliders];
        private readonly LayerMask _interactableMask;
        private readonly float _radius;

        private float _scanTimer;

        public IInteractable CurrentTarget { get; private set; }

        public PlayerInteractionSensor(Transform owner, float radius = DefaultInteractRadius)
        {
            _owner = owner;
            _radius = Mathf.Max(0.8f, radius);
            int layer = LayerMask.NameToLayer("Interactable");
            _interactableMask = layer >= 0 ? (1 << layer) : ~0;
        }

        public void Tick(float deltaTime, bool publishPrompt)
        {
            if (_owner == null || deltaTime <= 0f)
                return;

            _scanTimer -= deltaTime;
            if (_scanTimer <= 0f)
            {
                _scanTimer = ScanInterval;
                Scan();
            }

            if (publishPrompt)
            {
                if (CurrentTarget != null && CurrentTarget.CanInteract)
                    InteractionPromptRegistry.Show(CurrentTarget.InteractionKeyLabel, CurrentTarget.PromptText);
                else
                    InteractionPromptRegistry.Clear();
            }
        }

        public void RefreshNow()
        {
            _scanTimer = ScanInterval;
            Scan();
        }

        private void Scan()
        {
            CurrentTarget = null;
            if (_owner == null)
                return;

            Vector3 origin = _owner.position;
            int hitCount = Physics.OverlapSphereNonAlloc(
                origin,
                _radius,
                _overlapBuffer,
                _interactableMask,
                QueryTriggerInteraction.Collide);

            IInteractable best = null;
            float bestDistSq = float.PositiveInfinity;

            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _overlapBuffer[i];
                if (col == null)
                    continue;

                IInteractable candidate = col.GetComponentInParent<IInteractable>();
                if (candidate == null || !candidate.CanInteract || candidate.InteractionTransform == null)
                    continue;

                Vector3 diff = candidate.InteractionTransform.position - origin;
                diff.y = 0f;
                float distSq = diff.sqrMagnitude;
                if (distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    best = candidate;
                }
            }

            CurrentTarget = best;
        }
    }
}
