using System.Linq;
using UnityEditor;
using UnityEngine;

namespace DungeonDice.EditorTools
{
    /// <summary>
    /// ArtCatalog의 경로로 Assets/Resources/DungeonDice/ArtRegistry.asset을 만든다.
    /// 스크립트 컴파일 후와 플레이 직전에 카탈로그가 바뀌었으면 자동으로 다시 만든다.
    /// </summary>
    [InitializeOnLoad]
    public static class ArtRegistryBuilder
    {
        const string Folder = "Assets/Resources/DungeonDice";
        const string AssetPath = Folder + "/ArtRegistry.asset";

        static ArtRegistryBuilder()
        {
            EditorApplication.delayCall += () => Build(false);
            EditorApplication.playModeStateChanged += s =>
            {
                if (s == PlayModeStateChange.ExitingEditMode) Build(false);
            };
        }

        [MenuItem("DungeonDice/Rebuild Art Registry")]
        public static void RebuildMenu() => Build(true);

        public static void Build(bool force)
        {
            if (EditorApplication.isPlaying) return;   // 플레이 중에는 에셋을 만들지 않음

            var reg = AssetDatabase.LoadAssetAtPath<ArtRegistry>(AssetPath);
            string hash = ArtRegistry.ComputeCatalogHash();
            if (!force && reg != null && reg.catalogHash == hash && reg.entries.All(e => e.asset != null || !AssetExists(e.path)))
                return;

            if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Resources", "DungeonDice");

            bool create = reg == null;
            if (create) reg = ScriptableObject.CreateInstance<ArtRegistry>();
            reg.entries.Clear();

            int missing = 0;
            foreach (var item in ArtCatalog.Items)
            {
                Object asset = null;
                if (item.Kind == ArtCatalog.Kind.Clip)
                {
                    // "파일#클립 이름": glTF처럼 한 파일에 클립이 여러 개면 이름으로 고른다
                    int sharp = item.Path.IndexOf('#');
                    string file = sharp >= 0 ? item.Path.Substring(0, sharp) : item.Path;
                    string clip = sharp >= 0 ? item.Path.Substring(sharp + 1) : null;
                    asset = AssetDatabase.LoadAllAssetsAtPath(file)
                        .OfType<AnimationClip>()
                        .FirstOrDefault(c => !c.name.StartsWith("__preview__") && (clip == null || c.name == clip));
                }
                else
                {
                    asset = AssetDatabase.LoadMainAssetAtPath(item.Path);
                }

                if (asset == null)
                {
                    missing++;
                    Debug.LogWarning($"[DungeonDice] 에셋을 찾을 수 없음: {item.Key} → {item.Path}");
                }
                reg.entries.Add(new ArtRegistry.Entry { key = item.Key, path = item.Path, asset = asset });
            }

            reg.catalogHash = hash;
            if (create) AssetDatabase.CreateAsset(reg, AssetPath);
            else EditorUtility.SetDirty(reg);
            AssetDatabase.SaveAssets();
            Debug.Log($"[DungeonDice] ArtRegistry 갱신: {ArtCatalog.Items.Length - missing}/{ArtCatalog.Items.Length}개 연결 ({AssetPath})");
        }

        static bool AssetExists(string path)
        {
            int hash = path.IndexOf('#');
            return System.IO.File.Exists(hash >= 0 ? path.Substring(0, hash) : path);
        }
    }
}
