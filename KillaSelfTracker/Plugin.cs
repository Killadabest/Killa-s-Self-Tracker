using BepInEx;
using UnityEngine;

namespace KillaSelfTracker
{
    [BepInPlugin(PluginInfo.Guid, PluginInfo.Name, PluginInfo.Version)]
    public sealed class Plugin : BaseUnityPlugin
    {
        private GameObject? _root;

        private void Awake()
        {
            _root = new GameObject("KillaSelfTracker Root");
            DontDestroyOnLoad(_root);
            _root.AddComponent<TrackerController>();
        }

        private void OnDestroy()
        {
            if (_root != null)
                Destroy(_root);
        }
    }
}
