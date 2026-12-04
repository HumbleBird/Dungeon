using System;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// ArtCatalog의 경로를 실제 에셋 참조로 저장한 테이블.
    /// 에디터에서 자동 생성되며(Assets/Resources/DungeonDice/ArtRegistry.asset) 빌드에도 포함된다.
    /// </summary>
    public class ArtRegistry : ScriptableObject
    {
        [Serializable]
        public class Entry
        {
            public string key;
            public string path;
            public UnityEngine.Object asset;
        }

        public string catalogHash;
        public List<Entry> entries = new List<Entry>();

        Dictionary<string, UnityEngine.Object> lookup;

        public UnityEngine.Object Get(string key)
        {
            if (lookup == null)
            {
                lookup = new Dictionary<string, UnityEngine.Object>();
                foreach (var e in entries)
                    if (e != null && !string.IsNullOrEmpty(e.key) && e.asset != null) lookup[e.key] = e.asset;
            }
            return key != null && lookup.TryGetValue(key, out var o) ? o : null;
        }

        public static string ComputeCatalogHash()
        {
            // 런타임과 무관하게 항상 같은 값이 나오는 FNV-1a 해시
            unchecked
            {
                uint h = 2166136261;
                foreach (var i in ArtCatalog.Items)
                    foreach (char c in i.Key + "|" + i.Path + ";")
                    {
                        h ^= c;
                        h *= 16777619;
                    }
                return h.ToString("X8") + "_" + ArtCatalog.Items.Length;
            }
        }
    }
}
