using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace DungeonDice.EditorTools
{
    /// <summary>RewardTable.asset이 없으면 기본값으로 만든다.</summary>
    [InitializeOnLoad]
    public static class RewardTableBuilder
    {
        const string Folder = "Assets/Resources/DungeonDice";
        const string AssetPath = Folder + "/RewardTable.asset";

        static RewardTableBuilder()
        {
            EditorApplication.delayCall += () =>
            {
                if (!EditorApplication.isPlayingOrWillChangePlaymode && AssetDatabase.LoadAssetAtPath<RewardTable>(AssetPath) == null)
                    Create();
            };
        }

        [MenuItem("DungeonDice/Reset Reward Table")]
        static void ResetMenu()
        {
            if (AssetDatabase.LoadAssetAtPath<RewardTable>(AssetPath) != null &&
                !EditorUtility.DisplayDialog("보상표 초기화", "보상표를 기본값으로 되돌릴까요? 편집한 내용은 사라집니다.", "초기화", "취소"))
                return;
            Create();
        }

        [MenuItem("DungeonDice/Open Reward Table")]
        static void OpenMenu()
        {
            var t = AssetDatabase.LoadAssetAtPath<RewardTable>(AssetPath);
            if (t == null) t = Create();
            Selection.activeObject = t;
            EditorGUIUtility.PingObject(t);
        }

        static RewardTable Create()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Resources", "DungeonDice");
            AssetDatabase.DeleteAsset(AssetPath);
            var t = RewardTable.CreateDefault();
            AssetDatabase.CreateAsset(t, AssetPath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[DungeonDice] 보상표 생성: {AssetPath}");
            return t;
        }
    }

    /// <summary>유닛 Id 드롭다운 (적 유닛 이름 표시).</summary>
    [CustomPropertyDrawer(typeof(UnitIdAttribute))]
    public class UnitIdDrawer : PropertyDrawer
    {
        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            var ids = Database.Units.Values.Where(u => !u.IsBuilding).Select(u => u.Id).ToList();
            var names = Database.Units.Values.Where(u => !u.IsBuilding).Select(u => $"{u.Name} ({u.Id})").ToList();
            IdPopup(position, property, label, ids, names);
        }

        internal static void IdPopup(Rect position, SerializedProperty property, GUIContent label, List<string> ids, List<string> names)
        {
            if (property.propertyType != SerializedPropertyType.String) { EditorGUI.PropertyField(position, property, label); return; }
            int idx = ids.IndexOf(property.stringValue);
            if (idx < 0 && !string.IsNullOrEmpty(property.stringValue))
            {
                ids.Insert(0, property.stringValue);
                names.Insert(0, $"(알 수 없음) {property.stringValue}");
                idx = 0;
            }
            int next = EditorGUI.Popup(position, label.text, Mathf.Max(0, idx), names.ToArray());
            if (next != idx && next >= 0 && next < ids.Count) property.stringValue = ids[next];
        }
    }

    /// <summary>카드 Id 드롭다운.</summary>
    [CustomPropertyDrawer(typeof(CardIdAttribute))]
    public class CardIdDrawer : PropertyDrawer
    {
        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            var ids = Database.Cards.Values.Select(c => c.Id).ToList();
            var names = Database.Cards.Values.Select(c => $"{c.Name} ({c.Id})").ToList();
            UnitIdDrawer.IdPopup(position, property, label, ids, names);
        }
    }
}
