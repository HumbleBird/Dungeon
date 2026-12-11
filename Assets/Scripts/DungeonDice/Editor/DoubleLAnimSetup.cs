using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DungeonDice.EditorTools
{
    /// <summary>
    /// DoubleL RPG 애니메이션(Assets/Plugins/Animation_DoubleL) 중 게임에서 쓰는 파일을 Humanoid로 다시 임포트한다.
    /// 원래 Generic이라 다른 모델(성기사 · 궁수 · 해골 …)에 리타겟되지 않기 때문.
    /// - 쓰는 파일 목록 = ArtCatalog.AbilityAnims. 컴파일 뒤 한 번 확인해서 바뀐 것이 있으면 아트 레지스트리도 다시 만든다.
    /// - 메뉴: DungeonDice/Setup DoubleL Animations (강제로 다시).
    /// </summary>
    [InitializeOnLoad]
    static class DoubleLAnimSetup
    {
        static DoubleLAnimSetup()
        {
            EditorApplication.delayCall += () => Run(false);
        }

        [MenuItem("DungeonDice/Setup DoubleL Animations")]
        static void RunMenu() => Run(true);

        static void Run(bool force)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            var changed = new List<string>();
            foreach (var rel in ArtCatalog.DoubleLFiles)
            {
                string path = ArtCatalog.DL + rel;
                var imp = AssetImporter.GetAtPath(path) as ModelImporter;
                if (imp == null) { if (force) Debug.LogWarning("[DoubleL] 파일 없음: " + path); continue; }
                if (!force && imp.animationType == ModelImporterAnimationType.Human && imp.avatarSetup == ModelImporterAvatarSetup.CreateFromThisModel) continue;

                imp.animationType = ModelImporterAnimationType.Human;
                imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                imp.importAnimation = true;
                // 한 번 재생하는 동작: 반복 끔, 제자리(InPlace 파일) · 루트 회전/높이는 몸에 고정
                var clips = imp.clipAnimations;
                if (clips == null || clips.Length == 0) clips = imp.defaultClipAnimations;
                foreach (var c in clips)
                {
                    c.loopTime = false;
                    c.lockRootRotation = true;
                    c.lockRootHeightY = true;
                    c.lockRootPositionXZ = true;
                    c.keepOriginalOrientation = true;
                    c.keepOriginalPositionY = true;
                    c.keepOriginalPositionXZ = true;
                }
                imp.clipAnimations = clips;
                imp.SaveAndReimport();
                changed.Add(rel);
            }
            if (changed.Count == 0) return;

            int bad = 0;
            foreach (var rel in changed)
            {
                var avatar = AssetDatabase.LoadAssetAtPath<Avatar>(ArtCatalog.DL + rel);
                if (avatar == null || !avatar.isHuman || !avatar.isValid) { bad++; Debug.LogWarning("[DoubleL] 휴머노이드 뼈대 자동 매핑 실패: " + rel); }
            }
            Debug.Log($"[DoubleL] {changed.Count}개 애니메이션을 Humanoid로 임포트" + (bad > 0 ? $" ({bad}개 매핑 실패 — 그 스킬은 기본 동작 사용)" : ""));
            ArtRegistryBuilder.Build(true);
        }
    }
}
