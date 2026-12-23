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
                BindCommunityButtons(existing, prefab);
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
            if (target.FindProperty("otherSettingsRoot").objectReferenceValue is not GameObject other)
                return;
            var selection = target.FindProperty("selectionRoot").objectReferenceValue as GameObject;

            Button Bind(string propertyName, string objectName)
            {
                var property = target.FindProperty(propertyName);
                var assigned = property.objectReferenceValue as Button;
                var authored = other.transform.Find(objectName)?.GetComponent<Button>();
                var legacy = selection != null ? selection.transform.Find(objectName)?.GetComponent<Button>() : null;
                var button = authored != null ? authored : assigned != null ? assigned : legacy;
                void HideDuplicate(Button duplicate)
                {
                    if (duplicate == null || duplicate == button) return;
                    Undo.RecordObject(duplicate.gameObject, "旧通知ボタンを非表示");
                    duplicate.gameObject.SetActive(false);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(duplicate.gameObject);
                }
                HideDuplicate(legacy);
                HideDuplicate(assigned);
                if (button == null)
                {
                    var template = source.FindProperty(propertyName).objectReferenceValue as Button;
                    if (template == null) return null;
                    var instance = Object.Instantiate(template.gameObject, other.transform, false);
                    instance.name = objectName;
                    Undo.RegisterCreatedObjectUndo(instance, "通知ボタンを配置");
                    button = instance.GetComponent<Button>();
                }
                if (button.transform.parent != other.transform)
                    Undo.SetTransformParent(button.transform, other.transform, "通知ボタンをその他設定へ移動");
                if (!button.gameObject.activeSelf)
                {
                    Undo.RecordObject(button.gameObject, "通知ボタンを表示");
                    button.gameObject.SetActive(true);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(button.gameObject);
                }
                property.objectReferenceValue = button;
                return button;
            }

            var notification = Bind("offlineNotificationButton", "OfflineNotification");
            // Older unpacked settings instances may still have the removed
            // temporary test button. Hide it without deleting scene objects.
            foreach (Transform page in new[] { other.transform, selection != null ? selection.transform : null })
            {
                if (page == null) continue;
                for (int i = 0; i < page.childCount; i++)
                {
                    Transform child = page.GetChild(i);
                    if (child.name != "OfflineNotificationTest" || !child.gameObject.activeSelf) continue;
                    Undo.RecordObject(child.gameObject, "通知テストボタンを非表示");
                    child.gameObject.SetActive(false);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(child.gameObject);
                }
            }
            var statusProperty = target.FindProperty("offlineNotificationStatus");
            var status = statusProperty.objectReferenceValue as TMP_Text ??
                other.transform.Find("NotificationStatus")?.GetComponent<TMP_Text>();
            if (status == null && source.FindProperty("offlineNotificationStatus").objectReferenceValue is TMP_Text templateStatus)
            {
                var instance = Object.Instantiate(templateStatus.gameObject, other.transform, false);
                instance.name = "NotificationStatus";
                Undo.RegisterCreatedObjectUndo(instance, "通知状態の表示を配置");
                status = instance.GetComponent<TMP_Text>();
            }
            statusProperty.objectReferenceValue = status;
            var shop = target.FindProperty("purchaseButton").objectReferenceValue as Button;
            var normal = target.FindProperty("otherButton").objectReferenceValue as Button;

            // Record the layout and styling changes as one undoable editor operation.
            var affected = new System.Collections.Generic.List<Object>();
            affected.AddRange(other.GetComponentsInChildren<Component>(true));
            if (shop != null) affected.AddRange(shop.GetComponentsInChildren<Component>(true));
            affected.RemoveAll(obj => obj == null);
            Undo.RecordObjects(affected.ToArray(), "その他設定に通知設定を配置");
            GameSettingsMenuUI.ConfigureOfflineNotificationLayout(other.transform, shop, normal, notification, status);
            foreach (Object obj in affected)
                if (obj != null && PrefabUtility.IsPartOfPrefabInstance(obj))
                    PrefabUtility.RecordPrefabInstancePropertyModifications(obj);
            target.ApplyModifiedProperties();
        }

        private static void BindCommunityButtons(GameSettingsMenuUI menu, GameObject prefab)
        {
            var sourceMenu = prefab != null ? prefab.GetComponent<GameSettingsMenuUI>() : null;
            if (sourceMenu == null) return;
            var target = new SerializedObject(menu);
            var source = new SerializedObject(sourceMenu);
            if (target.FindProperty("selectionRoot").objectReferenceValue is not GameObject selection)
                return;
            var other = target.FindProperty("otherSettingsRoot").objectReferenceValue as GameObject;

            void Bind(string propertyName, string objectName)
            {
                var property = target.FindProperty(propertyName);
                var assigned = property.objectReferenceValue as Button;
                var authored = selection.transform.Find(objectName)?.GetComponent<Button>();
                var legacy = other != null ? other.transform.Find(objectName)?.GetComponent<Button>() : null;
                var button = authored != null ? authored : assigned != null ? assigned : legacy;
                foreach (Button duplicate in new[] { assigned, legacy })
                {
                    if (duplicate == null || duplicate == button || !duplicate.gameObject.activeSelf) continue;
                    Undo.RecordObject(duplicate.gameObject, "旧コミュニティボタンを非表示");
                    duplicate.gameObject.SetActive(false);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(duplicate.gameObject);
                }
                if (button == null)
                {
                    if (source.FindProperty(propertyName).objectReferenceValue is not Button template) return;
                    var instance = Object.Instantiate(template.gameObject, selection.transform, false);
                    instance.name = objectName;
                    Undo.RegisterCreatedObjectUndo(instance, "コミュニティボタンを配置");
                    button = instance.GetComponent<Button>();
                }
                if (button.transform.parent != selection.transform)
                    Undo.SetTransformParent(button.transform, selection.transform, "コミュニティボタンを設定トップへ移動");
                Undo.RecordObject(button.gameObject, "コミュニティボタンを表示");
                button.gameObject.SetActive(true);
                PrefabUtility.RecordPrefabInstancePropertyModifications(button.gameObject);
                property.objectReferenceValue = button;
            }

            Bind("discordCommunityButton", "DiscordCommunity");
            Bind("strategyWikiButton", "StrategyWiki");
            var affected = new System.Collections.Generic.List<Object>();
            affected.AddRange(selection.GetComponentsInChildren<Component>(true));
            affected.RemoveAll(obj => obj == null);
            Undo.RecordObjects(affected.ToArray(), "設定トップを整列");
            GameSettingsMenuUI.ConfigureSelectionLayout(selection.transform);
            foreach (Object obj in affected)
                if (obj != null && PrefabUtility.IsPartOfPrefabInstance(obj))
                    PrefabUtility.RecordPrefabInstancePropertyModifications(obj);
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
