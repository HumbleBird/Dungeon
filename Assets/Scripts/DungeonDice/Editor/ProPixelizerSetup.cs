using System.Collections.Generic;
using System.Reflection;
using ProPixelizer;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DungeonDice.EditorTools
{
    /// <summary>
    /// 프로젝트의 URP 렌더러(Assets/Settings)에 ProPixelizer Render Feature가 없으면 추가한다.
    /// 에디터 로드 시 자동 실행, 메뉴로 수동 실행 가능.
    /// </summary>
    [InitializeOnLoad]
    static class ProPixelizerSetup
    {
        static ProPixelizerSetup()
        {
            EditorApplication.delayCall += () => Ensure(false);
        }

        [MenuItem("DungeonDice/Setup ProPixelizer Renderer")]
        static void Menu() => Ensure(true);

        static void Ensure(bool verbose)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;

            int added = 0;
            foreach (var data in FindRendererData())
            {
                bool has = false;
                foreach (var f in data.rendererFeatures)
                    if (f is ProPixelizerRenderFeature) { has = true; break; }
                if (has) continue;

                var feature = ScriptableObject.CreateInstance<ProPixelizerRenderFeature>();
                feature.name = "ProPixelizerRenderFeature";
                AssetDatabase.AddObjectToAsset(feature, data);
                data.rendererFeatures.Add(feature);

                // URP가 내부적으로 쓰는 feature 맵도 갱신 (없으면 인스펙터에서 누락으로 표시됨)
                var mapField = typeof(ScriptableRendererData).GetField("m_RendererFeatureMap", BindingFlags.NonPublic | BindingFlags.Instance);
                if (mapField?.GetValue(data) is List<long> map &&
                    AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out string _, out long localId))
                    map.Add(localId);

                data.SetDirty();
                EditorUtility.SetDirty(data);
                added++;
                Debug.Log($"[DungeonDice] ProPixelizer Render Feature 추가: {AssetDatabase.GetAssetPath(data)}");
            }

            if (added > 0) AssetDatabase.SaveAssets();
            else if (verbose) Debug.Log("[DungeonDice] 모든 URP 렌더러에 ProPixelizer Render Feature가 이미 있습니다.");
        }

        static IEnumerable<UniversalRendererData> FindRendererData()
        {
            var result = new List<UniversalRendererData>();
            foreach (var guid in AssetDatabase.FindAssets("t:UniversalRendererData", new[] { "Assets/Settings" }))
            {
                var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(AssetDatabase.GUIDToAssetPath(guid));
                if (data != null) result.Add(data);
            }
            return result;
        }
    }
}
