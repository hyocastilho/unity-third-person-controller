using System;
using UnityEngine;

namespace PrototipoMove.Camera
{
    /// <summary>
    /// Aplica culling esférico por Layer na câmera (Camera.layerCullDistances + layerCullSpherical),
    /// evitando pop-in lateral ao girar a câmera e descartando camadas pequenas antes do horizonte de névoa.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(UnityEngine.Camera))]
    public class CameraLayerCullDistances : MonoBehaviour
    {
        [Serializable]
        public struct LayerCullRule
        {
            public string layerName;
            [Min(0f)] public float cullDistance;
        }

        [Header("Culling Esférico (evita pop-in nas bordas ao girar a câmera)")]
        [SerializeField] private bool useSphericalCulling = true;

        [Header("Distâncias por Layer (0 = usa Far Clip Plane da Câmera)")]
        [SerializeField] private LayerCullRule[] rules =
        {
            new LayerCullRule { layerName = "Interactable", cullDistance = 75f },
            new LayerCullRule { layerName = "Enemy", cullDistance = 120f }
        };

        private UnityEngine.Camera _camera;

        private void Awake()
        {
            Apply();
        }

        private void OnEnable()
        {
            Apply();
        }

        private void OnValidate()
        {
            Apply();
        }

        public void Apply()
        {
            if (_camera == null)
                _camera = GetComponent<UnityEngine.Camera>();

            if (_camera == null)
                return;

            float[] distances = new float[32];
            if (rules != null)
            {
                for (int i = 0; i < rules.Length; i++)
                {
                    if (string.IsNullOrEmpty(rules[i].layerName))
                        continue;

                    int layer = LayerMask.NameToLayer(rules[i].layerName);
                    if (layer >= 0 && layer < 32)
                    {
                        distances[layer] = Mathf.Max(0f, rules[i].cullDistance);
                    }
                }
            }

            _camera.layerCullDistances = distances;
            _camera.layerCullSpherical = useSphericalCulling;
        }
    }
}
