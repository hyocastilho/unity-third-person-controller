using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace PrototipoMove.UI
{
    /// <summary>
    /// Classe base para todas as telas e modais gerenciados pela pilha da UIManager.
    /// </summary>
    [RequireComponent(typeof(UIPanel))]
    public abstract class UIScreen : MonoBehaviour
    {
        public UIPanel Panel { get; private set; }
        protected UIManager OwnerManager { get; private set; }

        public GameObject PreviousSelectedObject { get; set; }
        public virtual bool CanCloseOnCancel => true;
        public virtual bool PauseUnderlyingScreen => true;

        protected virtual void Awake()
        {
            EnsurePanel();
        }

        public virtual void OnScreenInitialized(UIManager manager)
        {
            OwnerManager = manager;
            EnsurePanel();
        }

        public virtual void OnPush()
        {
            EnsurePanel();
            Panel.Show();
        }

        public virtual void OnPause()
        {
            EnsurePanel();
            Panel.SetInteractable(false);
        }

        public virtual void OnResume(GameObject restoreFocusTarget)
        {
            EnsurePanel();
            Panel.SetInteractable(true);

            if (restoreFocusTarget != null && restoreFocusTarget.activeInHierarchy)
            {
                if (EventSystem.current != null)
                {
                    EventSystem.current.SetSelectedGameObject(null);
                    EventSystem.current.SetSelectedGameObject(restoreFocusTarget);
                }
            }
            else
            {
                Panel.FocusDefault();
            }
        }

        public virtual void OnPop(Action onHidden = null)
        {
            EnsurePanel();
            Panel.Hide(onHidden);
        }

        public virtual void OnPopImmediate()
        {
            EnsurePanel();
            Panel.SetVisibleImmediate(false, false);
        }

        public virtual void OnCancelRequested()
        {
            OwnerManager?.Pop();
        }

        protected void EnsurePanel()
        {
            if (Panel == null)
                Panel = GetComponent<UIPanel>();
        }
    }
}
