using MixMaster.Core;
using UnityEditor;
using UnityEngine;

namespace MixMaster.EditorTools
{
    [CustomEditor(typeof(TestModeManager))]
    public sealed class TestModeManagerEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EditorGUILayout.LabelField("オフライン報酬テスト（既存）", EditorStyles.boldLabel);
            Field("testMode", "テストモード");
            Field("offlineRewardMinutes", "報酬時間（分）");

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("開発者チート", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Play中に各項目をON。新しいチートを一つでもONにすると、そのPlay中は通常セーブに保存しません。OFFにしても一度上げた値は戻りません。Playを停止すると通常セーブへ戻ります。", MessageType.Info);
            Field("maxAltars", "祭壇レベル全て MAX");
            Field("maxLevelOnKill", "敵1体撃破で Lv9999", "主人公・編成中の仲間・稼働ファーム");
            Field("maxDungeons", "ダンジョン全強化 MAX");
            Field("guaranteedDrops", "敵確定ドロップ", "モンスター本体・素材・ダンジョン雑魚の対象装備");
            Field("unlockEncyclopedia", "図鑑全解放");
            Field("maxMaterials", "全素材 MAX（999,999個）");
            EditorGUILayout.HelpBox("祭壇・ダンジョン・図鑑・素材はON時に一度反映。再補充はOFF→ON。ドロップ・撃破時LvMAXはONの間だけ有効です。ダンジョン強化は次の入場から反映されます。製品版では動作しません。", MessageType.None);
            serializedObject.ApplyModifiedProperties();
        }

        private void Field(string property, string caption, string tooltip = "")
        {
            var value = serializedObject.FindProperty(property);
            if (value != null) EditorGUILayout.PropertyField(value, new GUIContent(caption, tooltip));
        }
    }
}
