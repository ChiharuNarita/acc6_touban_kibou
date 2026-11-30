// 希望調査フォーム：昼（A）・準夜（B）・夜（C）ボタンの切り替えと、送信用の hidden 項目の作成
(function () {
  const form = document.getElementById('shift-form');
  if (!form) return;

  const checks = form.querySelectorAll('input[name="shifts"]');
  const shiftsError = document.getElementById('shifts-error');

  // 押すと点線のグレー（入れない）、もう一度押すと元に戻す
  form.addEventListener('click', function (e) {
    const btn = e.target.closest('.shift-btn');
    if (!btn || btn.disabled) return;
    const off = btn.classList.toggle('is-off');
    btn.setAttribute('aria-pressed', off ? 'true' : 'false');
  });

  // 「入れるシフト」でチェックしていないシフトのボタンは表示しない（押した状態は残し、チェックし直したときに復元する）
  function applyShifts() {
    checks.forEach(function (c) {
      form.querySelectorAll('.shift-btn[data-shift="' + c.value + '"]').forEach(function (b) {
        b.hidden = !c.checked;
        b.disabled = !c.checked;
      });
    });
    if (Array.prototype.some.call(checks, function (c) { return c.checked; })) shiftsError.hidden = true;
  }
  checks.forEach(function (c) {
    c.addEventListener('change', applyShifts);
  });
  applyShifts();

  // グレーアウトしたボタンを hidden 項目にして送る（入れるシフトが 1 つもなければ送らない）
  form.addEventListener('submit', function (e) {
    if (!Array.prototype.some.call(checks, function (c) { return c.checked; })) {
      e.preventDefault();
      shiftsError.hidden = false;
      shiftsError.scrollIntoView({ block: 'center' });
      return;
    }
    const box = document.getElementById('hidden-fields');
    box.replaceChildren();
    form.querySelectorAll('.shift-btn.is-off:not(:disabled)').forEach(function (b) {
      const input = document.createElement('input');
      input.type = 'hidden';
      input.name = 'unavailable' + b.dataset.shift;
      input.value = b.dataset.date;
      box.appendChild(input);
    });
  });
})();
