using System.IO;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NorthAdventures.Content
{
    internal static class WinterAssets
    {
        private static AssetBundle? bundle;
        private static bool tried;

        internal static T? Load<T>(string name) where T : Object
        {
            if (!tried)
            {
                tried = true;
                string path = Path.Combine(Path.GetDirectoryName(typeof(Plugin).Assembly.Location)!, "northadventures_winter");
                if (File.Exists(path)) bundle = AssetBundle.LoadFromFile(path);
                if (!bundle) Plugin.Log.LogWarning("Winter bundle unavailable. Snow shaders and Santa assets disabled.");
            }
            return bundle ? bundle!.LoadAsset<T>(name) : null;
        }
    }
}
