using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ecliptic.UI
{
    [CreateAssetMenu(menuName = "Ecliptic/Settings Actions", fileName = "Settings Actions")]
    public sealed class SettingsActionCatalog : ScriptableObject
    {
        public enum ActionKind { ExternalLink, Page }

        [Serializable]
        public sealed class Entry
        {
            public string actionId;
            public ActionKind kind;
            public string url;
            public SettingsPage page;
            public string title;
            public TextAsset document;
        }

        [SerializeField] private Entry[] actions = Array.Empty<Entry>();

        public Entry Find(string actionId) => Array.Find(actions, entry => entry != null && entry.actionId == actionId);

        private void OnValidate()
        {
            var ids = new HashSet<string>();
            foreach (var entry in actions)
                if (entry == null || string.IsNullOrWhiteSpace(entry.actionId) ||
                    entry.actionId == SettingsScreen.BackAction || !ids.Add(entry.actionId))
                    Debug.LogWarning("Settings actions need unique, nonempty IDs. navigation.back is reserved.", this);
        }
    }
}
