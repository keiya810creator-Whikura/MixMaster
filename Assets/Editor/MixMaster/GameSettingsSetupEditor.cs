#if UNITY_EDITOR
using MixMaster.UI;
using TMPro;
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
                BindNotificationButtons(existing, prefab);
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

        private static void BindNotificationButtons(GameSettingsMenuUI menu, GameObject prefab)
        {
            var sourceMenu = prefab != null ? prefab.GetComponent<GameSettingsMenuUI>() : null;
            if (sourceMenu == null) return;
            var target = new SerializedObject(menu);
            var source = new SerializedObject(sourceMenu);
            if (target.FindProperty("selectionRoot").objectReferenceValue is not GameObject selection)
                return;

            var shop = target.FindProperty("purchaseButton").objectReferenceValue as Button;
            float top = shop != null ? ((RectTransform)shop.transform).anchoredPosition.y : -1262f;
            float height = shop != null ? ((RectTransform)shop.transform).sizeDelta.y : 120f;

            void SetRect(Button button, float x, float width)
            {
                var rect = (RectTransform)button.transform;
                Undo.RecordObject(rect, "通知ボタンの配置");
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
                rect.anchoredPosition = new Vector2(x, top);
                rect.sizeDelta = new Vector2(width, height);
                PrefabUtility.RecordPrefabInstancePropertyModifications(rect);
                var label = button.GetComponentInChildren<TMP_Text>(true);
                if (label == null) return;
                Undo.RecordObject(label.rectTransform, "通知ボタンの文字配置");
                label.rectTransform.anchorMin = Vector2.zero;
                label.rectTransform.anchorMax = Vector2.one;
                label.rectTransform.offsetMin = new Vector2(10f, 12f);
                label.rectTransform.offsetMax = new Vector2(-10f, -12f);
                PrefabUtility.RecordPrefabInstancePropertyModifications(label.rectTransform);
            }

            Button Bind(string propertyName, string objectName)
            {
                var property = target.FindProperty(propertyName);
                var button = property.objectReferenceValue as Button ??
                    selection.transform.Find(objectName)?.GetComponent<Button>();
                if (button == null)
                {
                    var template = source.FindProperty(propertyName).objectReferenceValue as Button;
                    if (template == null) return null;
                    var instance = Object.Instantiate(template.gameObject, selection.transform, false);
                    instance.name = objectName;
                    Undo.RegisterCreatedObjectUndo(instance, "通知ボタンを配置");
                    button = instance.GetComponent<Button>();
                }
                property.objectReferenceValue = button;
                return button;
            }

            var notification = Bind("offlineNotificationButton", "OfflineNotification");
            var test = Bind("offlineNotificationTestButton", "OfflineNotificationTest");
            if (shop != null) SetRect(shop, 28f, 340f);
            if (notification != null) SetRect(notification, shop != null ? 380f : 28f, shop != null ? 432f : 784f);
            if (test != null) SetRect(test, 824f, 148f);
            target.ApplyModifiedProperties();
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
