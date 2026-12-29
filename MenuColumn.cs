using System;
using EFT;
using EFT.UI;
using UnityEngine;

namespace ImageGallery
{
    // The menu buttons use different anchors and get repositioned after Show, so this places them
    // by on-screen centre every frame. No game objects are cached (be.94 liveness crash).
    public class MenuColumn : MonoBehaviour
    {
        private bool _shifted;

        public MenuColumn(IntPtr ptr) : base(ptr) { }

        // leaving the menu for any reason (raid loading included) frees the gallery
        private void OnDisable()
        {
            if (Gallery.Instance != null) Gallery.Instance.Close();
        }

        private void LateUpdate()
        {
            var screen = GetComponent<MenuScreen>();
            var hideout = screen._hideoutButton;
            var found = hideout.transform.parent.Find(MenuButton.Name);
            if (found == null) return;

            bool visible = !InGameStatus.InRaid && screen._playButton.gameObject.activeSelf;
            if (found.gameObject.activeSelf != visible) found.gameObject.SetActive(visible);

            float y = CentreY(hideout.transform);
            float step = y - CentreY(screen._tradeButton.transform);
            var exit = screen._exitButton.transform;

            if (visible)
            {
                MoveTo(found, y + step);
                MoveTo(exit, y + step * 2f);
                _shifted = true;
            }
            else if (_shifted)
            {
                MoveTo(exit, y + step);
                _shifted = false;
            }
        }

        private static float CentreY(Transform button)
        {
            var centre = button.GetComponent<RectTransform>().rect.center;
            return button.TransformPoint(new Vector3(centre.x, centre.y, 0f)).y;
        }

        private static void MoveTo(Transform button, float y)
        {
            float off = y - CentreY(button);
            if (Mathf.Abs(off) > 0.1f) button.position += new Vector3(0f, off, 0f);
        }
    }
}
