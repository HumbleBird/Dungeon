using System.Linq;
using UnityEditor;
using UnityEngine;

namespace DungeonDice.EditorTools
{
    /// <summary>MonsterTable.asset이 없으면 지금 코드의 몬스터 능력치로 만든다.</summary>
    [InitializeOnLoad]
    public static class MonsterTableBuilder
    {
        const string Folder = "Assets/Resources/DungeonDice";
        const string AssetPath = Folder + "/MonsterTable.asset";

        static MonsterTableBuilder()
        {
            EditorApplication.delayCall += () =>
            {
                if (!EditorApplication.isPlayingOrWillChangePlaymode && AssetDatabase.LoadAssetAtPath<MonsterTable>(AssetPath) == null)
                    Create();
            };
        }

        [MenuItem("DungeonDice/Open Monster Table")]
        static void OpenMenu()
        {
            var t = AssetDatabase.LoadAssetAtPath<MonsterTable>(AssetPath);
            if (t == null) t = Create();
            Selection.activeObject = t;
            EditorGUIUtility.PingObject(t);
        }

        [MenuItem("DungeonDice/Reset Monster Table")]
        static void ResetMenu()
        {
            if (AssetDatabase.LoadAssetAtPath<MonsterTable>(AssetPath) != null &&
                !EditorUtility.DisplayDialog("몬스터 표 초기화", "몬스터 능력치 표를 코드 기본값으로 되돌릴까요? 편집한 내용은 사라집니다.", "초기화", "취소"))
                return;
            Create();
        }

        [MenuItem("DungeonDice/Add Missing Monsters To Table")]
        static void AddMissing()
        {
            var t = AssetDatabase.LoadAssetAtPath<MonsterTable>(AssetPath);
            if (t == null) { Create(); return; }
            int n = 0;
            foreach (var d in MonsterTable.MonsterDefs())
                if (t.For(d.Id) == null) { t.entries.Add(MonsterTable.OriginalOf(d.Id) ?? MonsterTable.FromDef(d)); n++; }
            EditorUtility.SetDirty(t);
            AssetDatabase.SaveAssets();
            Debug.Log($"[DungeonDice] 몬스터 표에 {n}종 추가");
        }

        static MonsterTable Create()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Resources", "DungeonDice");
            AssetDatabase.DeleteAsset(AssetPath);
            var t = MonsterTable.CreateDefault();
            AssetDatabase.CreateAsset(t, AssetPath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[DungeonDice] 몬스터 표 생성: {AssetPath} ({t.entries.Count}종)");
            return t;
        }
    }

    /// <summary>스킬 Id 드롭다운 (몬스터 사본 스킬은 숨김).</summary>
    [CustomPropertyDrawer(typeof(AbilityIdAttribute))]
    public class AbilityIdDrawer : PropertyDrawer
    {
        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            var list = Database.Abilities.Values.Where(a => a.Id != null && !a.Id.Contains("#m.")).ToList();
            var ids = list.Select(a => a.Id).ToList();
            var names = list.Select(a => $"{a.Name} ({a.Id}) · AP {a.ApCost} · 사거리 {a.Range}").ToList();
            UnitIdDrawer.IdPopup(position, property, label, ids, names);
        }
    }

    /// <summary>몬스터 표 인스펙터: 위에 안내와 버튼.</summary>
    [CustomEditor(typeof(MonsterTable))]
    public class MonsterTableInspector : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            EditorGUILayout.HelpBox(
                "몬스터마다 체력·공격·방어·확률·주사위(AP)·태세·스킬을 정합니다. 새 판 시작 / 불러오기 때 적용됩니다.\n" +
                "스킬: 첫 번째가 일반 공격. '직접 조정'을 켜면 그 몬스터만의 사본으로 AP·사거리·범위·효과를 바꿉니다.\n" +
                "게임 중에는 개발자 창(F1) → 몬스터 탭에서 바로 바꿀 수 있습니다.", MessageType.Info);
            var t = (MonsterTable)target;
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("모두 사용")) { Undo.RecordObject(t, "몬스터 표"); foreach (var e in t.entries) e.use = true; EditorUtility.SetDirty(t); }
                if (GUILayout.Button("모두 기본값(끄기)")) { Undo.RecordObject(t, "몬스터 표"); foreach (var e in t.entries) e.use = false; EditorUtility.SetDirty(t); }
                if (Application.isPlaying && GUILayout.Button("지금 적용 (게임 중)")) t.ApplyAll();
            }
            EditorGUILayout.Space();
            DrawDefaultInspector();
        }
    }
}
