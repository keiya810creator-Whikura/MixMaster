'use strict';
(() => {
  const root = document.querySelector('#checklist');
  if (!root) return;
  const boxes = Array.from(root.querySelectorAll('input[data-task]'));
  const bar = root.querySelector('#checklist-bar');
  const count = root.querySelector('#checklist-count');
  const next = root.querySelector('#checklist-next');
  const reset = root.querySelector('#checklist-reset');
  const progress = root.querySelector('#checklist-progress');
  const hint = root.querySelector('.checklist-progress .muted');
  const key = 'mixtamer-guide-checklist-v1';
  let completed = new Set();
  try {
    const saved = JSON.parse(localStorage.getItem(key) || '[]');
    if (Array.isArray(saved)) completed = new Set(saved.filter(id => boxes.some(box => box.dataset.task === id)));
  } catch (_) { /* Storage unavailable or data malformed: start unchecked. */ }
  for (const box of boxes) box.checked = completed.has(box.dataset.task);
  function render() {
    const first = boxes.find(box => !box.checked);
    const n = boxes.filter(box => box.checked).length;
    bar.max = boxes.length;
    bar.value = n;
    count.textContent = n + ' / ' + boxes.length + ' 完了';
    next.textContent = first ? '次のおすすめ：' + first.closest('.task-item').querySelector('strong').textContent : 'すべて達成！ 次は自分だけの最強パーティを育てよう。';
    for (const box of boxes) {
      const item = box.closest('.task-item');
      item.classList.toggle('task-done', box.checked);
      item.classList.toggle('task-next', box === first);
    }
    reset.disabled = n === 0;
    progress.hidden = false;
  }
  function save() {
    try { localStorage.setItem(key, JSON.stringify(boxes.filter(box => box.checked).map(box => box.dataset.task))); }
    catch (_) { hint.textContent = 'このブラウザではチェックの保存ができません。ゲーム内のセーブとは連動しません。'; }
    render();
  }
  for (const box of boxes) box.addEventListener('change', save);
  reset.addEventListener('click', () => {
    if (!window.confirm('やることリストのチェックをすべて外しますか？')) return;
    for (const box of boxes) box.checked = false;
    save();
  });
  render();
})();
