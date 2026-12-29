using System;
using EFT.Expansions;
using EFT.UI;
using EFT.UI.Matchmaker;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Events;

namespace ImageGallery
{
    internal static class MenuButton
    {
        internal const string Name = "ImageGalleryButton";

        private static Sprite _icon;

        [HarmonyPatch(typeof(MenuScreen), nameof(MenuScreen.Show),
            typeof(MatchmakerPlayersController), typeof(ExpansionsPlayerInfo), typeof(EFT.GameModeDescriptor),
            typeof(EFT.Profile), typeof(EFT.SeasonalRewards.SeasonalRewardController))]
        [HarmonyPostfix]
        private static void AfterShow(MenuScreen __instance)
        {
            try { Ensure(__instance); }
            catch (Exception e) { Plugin.Logger.LogError(e); }
        }

        private static void Ensure(MenuScreen screen)
        {
            var hideout = screen._hideoutButton;
            if (hideout.transform.parent.Find(Name) == null) Create(hideout);
            if (screen.gameObject.GetComponent<MenuColumn>() == null) screen.gameObject.AddComponent<MenuColumn>();
        }

        private static DefaultUIButton Create(DefaultUIButton template)
        {
            var button = UnityEngine.Object.Instantiate(template.gameObject, template.transform.parent, false)
                .GetComponent<DefaultUIButton>();
            button.gameObject.name = Name;
            button.transform.SetSiblingIndex(template.transform.GetSiblingIndex() + 1);

            button.SetRawText("SCREENSHOTS", template.HeaderSize);
            if (_icon == null) _icon = CameraIcon();
            button.SetIcon(_icon, _icon);

            var click = new UnityEvent();
            click.AddListener((UnityAction)(Action)(() => Gallery.Instance.Open()));
            button.OnClick = click;
            return button;
        }

        private static Sprite CameraIcon()
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var clear = new Color(1f, 1f, 1f, 0f);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                bool body = x >= 6 && x <= 57 && y >= 14 && y <= 46;
                bool hump = x >= 20 && x <= 43 && y > 46 && y <= 53;
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(31.5f, 30f));
                bool lensHole = d < 13f && d > 8f;
                tex.SetPixel(x, y, (body || hump) && !lensHole ? Color.white : clear);
            }
            tex.Apply();
            tex.hideFlags = HideFlags.HideAndDontSave;
            var sprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }
    }
}
