using System;
using System.Globalization;
using System.Collections.Generic;
using MixMaster.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MixMaster.UI
{
    // Presentation-only; never changes ordinary acquisition auto-sell rules.
    internal struct InventoryNumericCondition
    {
        internal int Metric;
        internal bool AtMost;
        internal decimal Value;
        internal bool Active => Metric > 0;
        internal bool Matches(decimal actual) => !Active || (AtMost ? actual <= Value : actual >= Value);
        internal string Caption(string[] labels) => Active && Metric < labels.Length
            ? labels[Metric] + " " + Value.ToString("0.##", CultureInfo.InvariantCulture) +
                (AtMost ? " 以下" : " 以上") : "数値条件なし";
    }

    internal static class InventoryNumericMetrics
    {
        internal static readonly string[] MonsterLabels = BuildMonsterLabels();
        internal static readonly string[] EquipmentLabels =
            { "指定なし", "モンスター素材獲得量 (%)", "ダンジョン固有素材獲得量 (%)" };

        private static string[] BuildMonsterLabels()
        {
            var labels = new List<string> { "指定なし", "レベル" };
            for (int i = 1; i < InventoryStatFilter.Labels.Length; i++)
                labels.Add(InventoryStatFilter.Labels[i] + (IsPercent((InventoryStat)i) ? " (%)" : ""));
            labels.Add("個体値合計");
            return labels.ToArray();
        }

        private static bool IsPercent(InventoryStat stat) =>
            stat == InventoryStat.CriticalRate || stat >= InventoryStat.FireResistance && stat <= InventoryStat.DropRate;

        internal static int TotalIv(MonsterIndividualValues iv)
        {
            if (iv == null) return 0;
            int sum = 0;
            for (int i = (int)InventoryStat.MaxHp; i <= (int)InventoryStat.AttackRange; i++)
                sum += MonsterIndividualValues.Clamp((int)InventoryStatFilter.GetIndividualValue(iv, (InventoryStat)i));
            return sum;
        }

        internal static bool MatchesMonster(InventoryNumericCondition condition, OwnedMonsterRecord record,
            Func<OwnedMonsterRecord, CharacterStats> getStats)
        {
            if (!condition.Active) return true;
            if (record == null) return false;
            if (condition.Metric == 1) return condition.Matches(record.level);
            if (condition.Metric == MonsterLabels.Length - 1)
                return record.individualValues != null && condition.Matches(TotalIv(record.individualValues));
            if (condition.Metric >= MonsterLabels.Length - 1) return false;
            CharacterStats stats = getStats(record);
            if (stats == null) return false;
            InventoryStat stat = (InventoryStat)(condition.Metric - 1);
            // Keep long stat comparisons exact even above the double integer range.
            switch (stat)
            {
                case InventoryStat.MaxHp: return condition.Matches(stats.maxHp);
                case InventoryStat.MaxMp: return condition.Matches(stats.maxMp);
                case InventoryStat.Attack: return condition.Matches(stats.attack);
                case InventoryStat.Magic: return condition.Matches(stats.magic);
                case InventoryStat.Defense: return condition.Matches(stats.defense);
                case InventoryStat.MagicDefense: return condition.Matches(stats.magicDefense);
                default:
                    double raw = InventoryStatFilter.GetValue(stats, stat);
                    if (double.IsNaN(raw) || double.IsInfinity(raw)) return false;
                    double displayed = Math.Round(raw * (IsPercent(stat) ? 100d : 1d), 2);
                    if (displayed >= (double)decimal.MaxValue || displayed <= (double)decimal.MinValue) return false;
                    return condition.Matches((decimal)displayed);
            }
        }

        internal static long EquipmentOptionTotal(EquipmentRecord record, EquipmentOptionKind kind)
        {
            long total = 0;
            if (record?.dropOptions != null)
                foreach (var option in record.dropOptions)
                    if (option.kind == kind) total += option.percent;
            return total;
        }

        internal static bool MatchesEquipment(InventoryNumericCondition condition, EquipmentRecord record)
        {
            if (!condition.Active) return true;
            if (record == null || condition.Metric > 2) return false;
            return condition.Matches(EquipmentOptionTotal(record, condition.Metric == 1
                ? EquipmentOptionKind.Material : EquipmentOptionKind.DungeonMaterial));
        }
    }

    // Numeric keypad avoids native keyboard occlusion on a small phone. Draft
    // changes are committed only by Apply; Cancel/backdrop/swipe leave state alone.
    internal sealed class InventoryNumericPicker
    {
        private readonly RectTransform host;
        private readonly InventoryBottomSheet sheet;
        private readonly TMP_Dropdown metric, relation;
        private readonly TMP_Text note, value;
        private readonly Button[] keys;
        private readonly Button apply, cancel, clear;
        private Action<InventoryNumericCondition> onCondition;
        private Action<int> onPercent;
        private string draft;
        private bool percentMode;
        private static readonly string[] KeyNames = { "7", "8", "9", "4", "5", "6", "1", "2", "3", "−", "0", ".", "一文字消す", "クリア" };

        internal InventoryNumericPicker(Transform parent, string id, string[] metrics)
        {
            host = parent as RectTransform;
            sheet = InventoryBottomSheet.Create(parent, id + "NumericPicker", () =>
            { onCondition = null; onPercent = null; }, () => !metric.IsExpanded && !relation.IsExpanded);
            note = InventoryUiFactory.Text(sheet.Content, "Hint", "", Vector2.zero, Vector2.zero, 32f);
            metric = InventoryUiFactory.Dropdown(sheet.Content, "Metric", Vector2.zero, new Vector2(300f, 72f), metrics);
            relation = InventoryUiFactory.Dropdown(sheet.Content, "Relation", Vector2.zero, new Vector2(300f, 72f),
                new[] { "以下（≦）", "以上（≧）" });
            value = InventoryUiFactory.Text(sheet.Content, "Value", "", Vector2.zero, Vector2.zero, 36f);
            keys = new Button[KeyNames.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                string key = KeyNames[i];
                keys[i] = Button("Key" + i, key, () => Press(key));
            }
            apply = Button("Apply", "適用する", Apply);
            cancel = Button("Cancel", "キャンセル", sheet.RequestClose);
            clear = Button("Remove", "数値条件を解除", () =>
            {
                if (percentMode) return;
                var callback = onCondition;
                onCondition = null;
                sheet.RequestClose();
                callback?.Invoke(default);
            });
            metric.onValueChanged.AddListener(_ => Paint());
        }

        private Button Button(string name, string label, Action action)
        {
            Button button = InventoryUiFactory.Button(sheet.Content, name, label, Vector2.zero, new Vector2(144f, 72f));
            button.onClick.AddListener(() => action());
            return button;
        }

        internal void ShowCondition(InventoryNumericCondition condition, string explanation, Action<InventoryNumericCondition> callback)
        {
            onPercent = null; onCondition = callback; percentMode = false;
            sheet.Title.text = "数値で絞り込む";
            note.text = explanation;
            metric.gameObject.SetActive(true); relation.gameObject.SetActive(true); clear.gameObject.SetActive(true);
            metric.SetValueWithoutNotify(Mathf.Clamp(condition.Metric, 0, metric.options.Count - 1));
            relation.SetValueWithoutNotify(condition.Active && !condition.AtMost ? 1 : 0);
            draft = condition.Active ? condition.Value.ToString("0.##", CultureInfo.InvariantCulture) : "0";
            Paint(); sheet.Show(Layout());
        }

        internal void ShowPercent(int percent, Action<int> callback)
        {
            onCondition = null; onPercent = callback; percentMode = true;
            sheet.Title.text = "上位・下位の割合";
            note.text = "1〜100%を入力します。最初の上位・下位の条件に反映します（50%・75%はそのまま）。";
            metric.gameObject.SetActive(false); relation.gameObject.SetActive(false); clear.gameObject.SetActive(false);
            draft = Mathf.Clamp(percent, 1, 100).ToString(CultureInfo.InvariantCulture);
            Paint(); sheet.Show(Layout());
        }

        internal void Hide()
        {
            if (metric.IsExpanded) metric.Hide();
            if (relation.IsExpanded) relation.Hide();
            onCondition = null; onPercent = null; sheet.HideImmediate();
        }

        private void Press(string key)
        {
            if (key == "クリア") draft = "";
            else if (key == "一文字消す") { if (draft.Length > 0) draft = draft.Substring(0, draft.Length - 1); }
            else if (key == "−")
            {
                if (percentMode) return;
                draft = draft.StartsWith("-", StringComparison.Ordinal) ? draft.Substring(1) : "-" + draft;
            }
            else if (key == ".")
            {
                if (percentMode || draft.Contains(".")) return;
                draft += draft.Length == 0 || draft == "-" ? "0." : ".";
            }
            else
            {
                if (draft.Length >= (percentMode ? 3 : 23)) return;
                int dot = draft.IndexOf('.');
                if (dot >= 0 && draft.Length - dot > 2) return;
                if (draft == "0") draft = "";
                if (draft == "-0") draft = "-";
                draft += key;
            }
            Paint();
        }

        private bool TryValue(out decimal number)
        {
            if (!decimal.TryParse(draft, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out number)) return false;
            return !percentMode || number >= 1m && number <= 100m && number == decimal.Truncate(number);
        }

        private void Paint()
        {
            bool valid = TryValue(out _);
            value.text = (percentMode ? "割合: " : "指定値: ") +
                (string.IsNullOrEmpty(draft) ? "—" : draft) + (percentMode ? "%" : "") +
                (!valid ? "（入力を確認）" : "");
            apply.interactable = valid && (percentMode || metric.value > 0);
            keys[9].interactable = keys[11].interactable = !percentMode;
        }

        private void Apply()
        {
            if (!TryValue(out decimal number)) return;
            if (percentMode)
            {
                var callback = onPercent; onPercent = null;
                sheet.RequestClose(); callback?.Invoke((int)number);
            }
            else if (metric.value > 0)
            {
                var callback = onCondition; onCondition = null;
                sheet.RequestClose(); callback?.Invoke(new InventoryNumericCondition
                { Metric = metric.value, AtMost = relation.value == 0, Value = number });
            }
        }

        private float Layout()
        {
            float width = Mathf.Max(200f, MonsterInventoryLayout.Width(host) - 48f);
            const float pad = 16f, gap = 8f;
            float inner = width - 2f * pad, y = pad;
            y += MonsterInventoryLayout.Text(note, pad, y, inner, 32f) + gap;
            if (!percentMode)
            {
                y += MonsterInventoryLayout.Dropdown(metric, pad, y, inner) + gap;
                y += MonsterInventoryLayout.Dropdown(relation, pad, y, inner) + gap;
            }
            // Reserve two lines for the largest legal entry and validation text.
            MonsterInventoryLayout.Style(value, 34f, TextAlignmentOptions.Center);
            MonsterInventoryLayout.Place(value.rectTransform, pad, y, inner, 110f);
            y += 110f + gap;
            float column = (inner - 2f * gap) / 3f;
            for (int i = 0; i < 12; i++)
            {
                MonsterInventoryLayout.Button(keys[i], pad + (i % 3) * (column + gap), y + (i / 3) * 84f, column);
                ((RectTransform)keys[i].transform).SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 76f);
            }
            y += 4f * 84f;
            float half = (inner - gap) / 2f;
            y += Mathf.Max(MonsterInventoryLayout.Button(keys[12], pad, y, half),
                MonsterInventoryLayout.Button(keys[13], pad + half + gap, y, half)) + gap;
            if (!percentMode) y += MonsterInventoryLayout.Button(clear, pad, y, inner) + gap;
            y += Mathf.Max(MonsterInventoryLayout.Button(cancel, pad, y, half),
                MonsterInventoryLayout.Button(apply, pad + half + gap, y, half)) + pad;
            return y;
        }
    }
}
