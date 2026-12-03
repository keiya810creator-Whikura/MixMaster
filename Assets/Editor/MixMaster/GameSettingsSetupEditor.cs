#if UNITY_EDITOR
using MixMaster.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace MixMaster.EditorTools
{
    public static class GameSettingsSetupEditor
    {
        [MenuItem("MixMaster/UI/設定画面Prefabを配置")]
        public static void Place()
        {
            var existing = Object.FindFirstObjectByType<GameSettingsMenuUI>(FindObjectsInactive.Include);
            var prefab = Resources.Load<GameObject>(GameSettingsMenuUI.ResourcePath);
            if (existing != null)
            {
                BindPurchaseButton(existing, prefab);
                Selection.activeGameObject = existing.gameObject;
                return;
            }
            Canvas canvas = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponentInParent<Canvas>() : null;
            if (canvas == null)
                foreach (Canvas candidate in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                    if (candidate.isRootCanvas && candidate.renderMode != RenderMode.WorldSpace) { canvas = candidate; break; }
            if (canvas == null || prefab == null) { Debug.LogError("[GameSettings] CanvasとGameSettingsMenu.prefabを確認してください。"); return; }
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, canvas.rootCanvas.transform);
            Undo.RegisterCreatedObjectUndo(instance, "設定画面Prefabを配置"); Selection.activeGameObject = instance;
        }

        private static void BindPurchaseButton(GameSettingsMenuUI menu, GameObject prefab)
        {
            var target = new SerializedObject(menu);
            SerializedProperty buttonProperty = target.FindProperty("purchaseButton");
            if (buttonProperty.objectReferenceValue != null) return;
            if (target.FindProperty("selectionRoot").objectReferenceValue is not GameObject selection) return;

            Button button = selection.transform.Find("Purchases")?.GetComponent<Button>();
            if (button == null)
            {
                var sourceMenu = prefab != null ? prefab.GetComponent<GameSettingsMenuUI>() : null;
                if (sourceMenu == null) return;
                var source = new SerializedObject(sourceMenu);
                if (source.FindProperty("purchaseButton").objectReferenceValue is not Button template) return;

                var instance = Object.Instantiate(template.gameObject, selection.transform, false);
                instance.name = template.name;
                Undo.RegisterCreatedObjectUndo(instance, "購入ボタンを配置");
                button = instance.GetComponent<Button>();

                if (selection.transform.Find("Information") is RectTransform information &&
                    Mathf.Approximately(information.anchoredPosition.y, -1320f) &&
                    template.transform.parent.Find("Information") is RectTransform templateInformation)
                {
                    Undo.RecordObject(information, "設定の説明欄を配置");
                    information.anchoredPosition = templateInformation.anchoredPosition;
                    information.sizeDelta = templateInformation.sizeDelta;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(information);
                }
            }

            buttonProperty.objectReferenceValue = button;
            target.ApplyModifiedProperties();
        }
    }
}
#endif
