using UnityEditor;
using UnityEngine;

namespace DungeonDice.EditorTools
{
    /// <summary>
    /// VARCO 3D로 만든 모델은 메시 하나가 50만 삼각형이라, 화면에서 작게 보일 때 쓸 Mesh LOD를 메시 에셋 안에 만들어 둔다.
    /// 컴파일 후 한 번 확인해서 LOD가 없는 메시에만 만든다 (이미 있으면 건너뜀).
    /// </summary>
    [InitializeOnLoad]
    static class VarcoMeshLods
    {
        static readonly string[] Meshes =
        {
            "Assets/VARCO3DImports/Orch Clan Chief/OrcChief_Mesh.asset",
            "Assets/VARCO3DImports/Tracer of the Abyss/84761e8f_Mesh.asset",
            "Assets/VARCO3DImports/Monster Nest/d2c8c894_Mesh.asset",
        };

        static VarcoMeshLods()
        {
            EditorApplication.delayCall += () => Generate(false);
        }

        [MenuItem("DungeonDice/Generate VARCO Mesh LODs")]
        static void Menu() => Generate(true);

        static void Generate(bool force)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            bool changed = false;
            foreach (var path in Meshes)
            {
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (mesh == null || (!force && mesh.lodCount > 1)) continue;
                MeshLodUtility.GenerateMeshLods(mesh, default(MeshLodUtility.LodGenerationFlags), 6);
                EditorUtility.SetDirty(mesh);
                changed = true;
                Debug.Log($"[DungeonDice] Mesh LOD 생성: {path} → {mesh.lodCount}단계");
            }
            if (changed) AssetDatabase.SaveAssets();
        }
    }
}
