'use strict';

// The examples and full reading path are static; no game or account data is used.
try {
  if (localStorage.getItem('mixwiki-theme') === 'light') {
    document.documentElement.classList.add('light');
  }
} catch { /* Reading the guides does not require storage. */ }

function enhance(id, calculate) {
  const panel = document.getElementById(id);
  if (!panel) return;
  const result = panel.querySelector('output');
  const controls = Array.from(panel.querySelectorAll('input, select'));
  const refresh = () => {
    const invalid = controls.find(el => el.value === '' || !el.validity.valid);
    if (invalid) {
      result.textContent = invalid.id === 'base' ? '成功率は80〜100％で入力してください。'
        : invalid.id === 'cost' ? '素材数は1〜10,000の整数で入力してください。'
        : '個体値合計と上限は0〜1,100の整数で入力してください。';
      return;
    }
    const values = Object.fromEntries(controls.map(el => [el.id, Number(el.value)]));
    result.textContent = calculate(values);
  };
  panel.addEventListener('input', refresh);
  panel.addEventListener('change', refresh);
  window.addEventListener('pageshow', refresh);
  refresh();
  panel.hidden = false;
}

enhance('breeding-tool', ({base, cost, a, b}) => {
  const percent = Math.min(100, base + 2 * (a + b));
  const boosted = Math.min(100, percent + 15);
  const needed = bonus => Math.max(0, Math.ceil((100 - percent - bonus) / 2));
  const count = n => (n * cost).toLocaleString('ja-JP');
  const line = (label, rate, extra) => label + '：' + rate + '％' +
    (extra ? '（あと' + extra + '回で100％）' : '');
  return [
    '蒼澄の粘晶 ' + count(a) + '個 ／ 小鬼の欠け牙 ' + count(b) + '個',
    line('通常', percent, needed(0)),
    line('＋15補正後', boosted, needed(15))
  ].join('\n');
});

enhance('selection-tool', ({total, limit}) => {
  if (limit === 1100) return '上限が1,100なので、保護対象を除くすべての新規対象が売却されます。';
  return total <= limit
    ? '合計' + total + 'は' + limit + '以下なので売却対象です。'
    : '合計' + total + 'は' + limit + 'を超えています。合計条件だけでは売却されません。';
});
