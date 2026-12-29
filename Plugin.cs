using System;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;

namespace ImageGallery
{
    [BepInPlugin("com.20fpsguy.imagegallery", "Image Gallery", "1.0.0")]
    public class Plugin : BasePlugin
    {
        internal static ManualLogSource Logger;
        internal static ConfigEntry<string> Folder;

        public override void Load()
        {
            Logger = Log;
            Folder = Config.Bind("General", "Screenshot Folder", "",
                "Leave empty to use Documents\\Escape from Tarkov\\Screenshots.");

            ThumbCache.Folder = Path.Combine(BepInEx.Paths.CachePath, "ImageGallery");

            ClassInjector.RegisterTypeInIl2Cpp<Gallery>();
            AddComponent<Gallery>();
            ClassInjector.RegisterTypeInIl2Cpp<MenuColumn>();
            new Harmony("com.20fpsguy.imagegallery").PatchAll(typeof(MenuButton));
        }

        internal static string ScreenshotFolder =>
            string.IsNullOrWhiteSpace(Folder.Value)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Escape from Tarkov", "Screenshots")
                : Folder.Value;
    }
}
