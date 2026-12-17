using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace DungeonDice.EditorTools
{
    /// <summary>
    /// VARCO 3D로 만든 납골당 던전 키트(Crypt_*.glb)를 게임용 프리팹으로 만든다.
    /// glb의 메시를 복사해 Mesh LOD를 넣은 Crypt_*_Mesh.asset으로 저장하고 (화면에 작게 보이는 벽 수천 개를 가볍게),
    /// 그 메시 + glb 재질로 Crypt_*.prefab을 만든다. ArtCatalog는 이 프리팹을 가리킨다.
    /// 이미 있으면 건너뛴다. 메뉴로 강제로 다시 만들 수 있다.
    /// </summary>
    [InitializeOnLoad]
    static class VarcoDungeonKit
    {
        public const string Folder = "Assets/VARCO3DImports/Dungeon Kit";
        static readonly string[] Parts = { "FloorA", "FloorB", "WallA", "WallB", "WallC", "Pillar", "Door" };
        static readonly string[] Props = { "Assets/VARCO3DImports/BlessingStone/BlessingStone", "Assets/VARCO3DImports/Spiderling/Spiderling", "Assets/VARCO3DImports/Boss Centipede/BossCentipede" };   // 확장자 없이

        static VarcoDungeonKit()
        {
            EditorApplication.delayCall += () => Build(false);
            // 컴파일 직후 바로 플레이하면 delayCall이 건너뛰므로 플레이 직전에도 확인
            EditorApplication.playModeStateChanged += s =>
            {
                if (s == PlayModeStateChange.ExitingEditMode) Build(false);
            };
        }

        [MenuItem("DungeonDice/Rebuild VARCO Dungeon Kit")]
        static void Menu() => Build(true);

        static void Build(bool force)
        {
            if (EditorApplication.isPlaying) return;
            bool changed = false;
            foreach (var part in Parts)
            {
                string glb = $"{Folder}/Crypt_{part}.glb";
                string meshPath = $"{Folder}/Crypt_{part}_Mesh.asset";
                string prefabPath = $"{Folder}/Crypt_{part}.prefab";
                if (!force && File.Exists(meshPath) && File.Exists(prefabPath)) continue;

                var all = AssetDatabase.LoadAllAssetsAtPath(glb);
                var src = all.OfType<Mesh>().FirstOrDefault();
                var mat = all.OfType<Material>().FirstOrDefault();
                if (src == null) continue;   // 아직 임포트 전

                var mesh = Object.Instantiate(src);
                mesh.name = $"Crypt_{part}";
                MeshLodUtility.GenerateMeshLods(mesh, default(MeshLodUtility.LodGenerationFlags), 6);
                AssetDatabase.DeleteAsset(meshPath);
                AssetDatabase.CreateAsset(mesh, meshPath);

                var go = new GameObject($"Crypt_{part}");
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = mat;
                PrefabUtility.SaveAsPrefabAsset(go, prefabPath);
                Object.DestroyImmediate(go);
                changed = true;
                Debug.Log($"[DungeonDice] 던전 키트: {prefabPath} ({mesh.triangles.Length / 3} 삼각형, LOD {mesh.lodCount}단계)");
            }
            // 따로 쓰는 VARCO 소품 (glb 하나 → 메시 LOD + 프리팹). VARCO 모델은 -Z를 보므로 메시를 180도 돌려 둔다
            foreach (var path in Props)
            {
                string meshPath = path + "_Mesh.asset", prefabPath = path + ".prefab";
                if (!force && File.Exists(meshPath) && File.Exists(prefabPath)) continue;
                var all = AssetDatabase.LoadAllAssetsAtPath(path + ".glb");
                var src = all.OfType<Mesh>().FirstOrDefault();
                var mat = all.OfType<Material>().FirstOrDefault();
                if (src == null) continue;
                var mesh = Object.Instantiate(src);
                mesh.name = Path.GetFileName(path);
                MeshLodUtility.GenerateMeshLods(mesh, default(MeshLodUtility.LodGenerationFlags), 6);
                AssetDatabase.DeleteAsset(meshPath);
                AssetDatabase.CreateAsset(mesh, meshPath);
                var go = new GameObject(mesh.name);
                var child = new GameObject("Mesh");
                child.transform.SetParent(go.transform, false);
                child.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                child.AddComponent<MeshFilter>().sharedMesh = mesh;
                child.AddComponent<MeshRenderer>().sharedMaterial = mat;
                PrefabUtility.SaveAsPrefabAsset(go, prefabPath);
                Object.DestroyImmediate(go);
                changed = true;
                Debug.Log($"[DungeonDice] VARCO 소품: {prefabPath} ({mesh.triangles.Length / 3} 삼각형, LOD {mesh.lodCount}단계)");
            }
            if (!changed) return;
            AssetDatabase.SaveAssets();
            ArtRegistryBuilder.Build(true);
        }
    }
}
