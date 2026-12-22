// 希望調査フォーム：昼（A）・準夜（B）・深夜（C）ボタンの切り替えと、送信用の hidden 項目の作成
(function () {
  const form = document.getElementById('shift-form');
  if (!form) return;

  // 入れるシフト（名簿の担当シフト）。本人は変えられないので、送信用の hidden の値だけを見る
  const shifts = Array.from(form.querySelectorAll('input[name="shifts"]')).map(function (i) { return i.value; });
  const shiftsError = document.getElementById('shifts-error');

  function setOff(btn, off) {
    btn.classList.toggle('is-off', off);
    btn.setAttribute('aria-pressed', off ? 'true' : 'false');
  }

  function buttonsOf(code) {
    return Array.from(form.querySelectorAll('.shift-btn[data-shift="' + code + '"]'));
  }

  // 入れるシフトのボタン（入れるシフトでないシフトのボタンは、いつもグレーで押せない）
  function activeButtons() {
    return shifts.flatMap(buttonsOf);
  }


  // 押すと点線のグレー（入れない）、もう一度押すと元に戻す（入れるシフトでないシフトのボタンは押せない）
  form.addEventListener('click', function (e) {
    const btn = e.target.closest('.shift-btn');
    if (!btn || btn.disabled) return;
    setOff(btn, !btn.classList.contains('is-off'));
  });

  // グレーアウトしたボタンを hidden 項目にして送る（入れるシフトが 1 つもなければ送らない）
  form.addEventListener('submit', function (e) {
    if (shifts.length === 0) {
      e.preventDefault();
      shiftsError.hidden = false;
      shiftsError.scrollIntoView({ block: 'center' });
      return;
    }
    const box = document.getElementById('hidden-fields');
    box.replaceChildren();
    activeButtons().filter(function (b) { return b.classList.contains('is-off'); }).forEach(function (b) {
      const input = document.createElement('input');
      input.type = 'hidden';
      input.name = 'unavailable' + b.dataset.shift;
      input.value = b.dataset.date;
      box.appendChild(input);
    });
  });
})();
