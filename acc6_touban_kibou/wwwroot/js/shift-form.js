// 希望調査フォーム：昼（A）・準夜（B）・深夜（C）ボタンの切り替えと、送信用の hidden 項目の作成
(function () {
  const form = document.getElementById('shift-form');
  if (!form) return;

  const checks = form.querySelectorAll('input[name="shifts"]');
  const shiftsError = document.getElementById('shifts-error');

  const noHoliday = document.getElementById('no-holiday');

  function setOff(btn, off) {
    btn.classList.toggle('is-off', off);
    btn.setAttribute('aria-pressed', off ? 'true' : 'false');
  }

  function buttonsOf(code) {
    return Array.from(form.querySelectorAll('.shift-btn[data-shift="' + code + '"]'));
  }

  // 「入れるシフト」でチェックしているシフトのボタン（チェックしていないシフトのボタンは、いつもグレー）
  function activeButtons() {
    return Array.from(checks).filter(function (c) { return c.checked; })
      .flatMap(function (c) { return buttonsOf(c.value); });
  }

  function isHoliday(btn) { return btn.dataset.holiday === 'true'; }
  // 毎週決まって入れない曜日・シフトとして登録されている日（データベース管理の詳細設定）
  function isWeekdayNg(btn) { return btn.dataset.weekdayNg === 'true'; }

  // 休日を 1 つでも ON に戻したら「休日なし」のチェックを外す（自動でチェックを入れることはしない）
  function syncNoHoliday() {
    if (activeButtons().some(function (b) { return isHoliday(b) && !b.classList.contains('is-off'); })) {
      noHoliday.checked = false;
    }
  }

  // 「入れるシフト」のチェックを外すと、そのシフトのボタンは残したまま全部グレーにする。
  // チェックすると全部 ON にする（「休日なし」がチェックなら休日、登録されている曜日の条件の日はグレー）。外す前の状態は復元しない
  function applyShift(check) {
    buttonsOf(check.value).forEach(function (b) {
      setOff(b, !check.checked || isWeekdayNg(b) || (noHoliday.checked && isHoliday(b)));
    });
    if (check.checked) shiftsError.hidden = true;
  }
  checks.forEach(function (c) {
    c.addEventListener('change', function () { applyShift(c); });
    // ブラウザの「戻る」などでチェックだけが復元されたときは、ボタンをチェックに合わせる
    if (c.checked !== c.defaultChecked) applyShift(c);
  });
  syncNoHoliday();

  // 押すと点線のグレー（入れない）、もう一度押すと元に戻す。
  // チェックしていないシフトのボタンを押したら、そのシフトにチェックを入れて、押した日だけ ON にする
  form.addEventListener('click', function (e) {
    const btn = e.target.closest('.shift-btn');
    if (!btn || btn.disabled) return;
    setOff(btn, !btn.classList.contains('is-off'));
    const check = Array.from(checks).find(function (c) { return c.value === btn.dataset.shift; });
    if (!check.checked) {
      check.checked = true;
      shiftsError.hidden = true;
    }
    syncNoHoliday();
  });

  // 「休日なし」：チェックすると休日（土日祝）をすべてグレーに、外すと休日を元に戻す（曜日の条件の日はグレーのまま）
  noHoliday.addEventListener('change', function () {
    activeButtons().filter(isHoliday).forEach(function (b) { setOff(b, noHoliday.checked || isWeekdayNg(b)); });
  });

  // 全日程ON：すべての日を元に戻す（入れる）。全日程OFF：すべての日をグレーにする（入れる日のほうが少ない人向け）。
  // どちらも「入れるシフト」でチェックしているシフトだけが対象で、「休日なし」のチェックは外す
  function setAll(off) {
    const active = activeButtons();
    if (active.length === 0) {
      shiftsError.hidden = false;
      return;
    }
    active.forEach(function (b) { setOff(b, off); });
    noHoliday.checked = false;
  }
  document.getElementById('all-on').addEventListener('click', function () { setAll(false); });
  document.getElementById('all-off').addEventListener('click', function () { setAll(true); });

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
    activeButtons().filter(function (b) { return b.classList.contains('is-off'); }).forEach(function (b) {
      const input = document.createElement('input');
      input.type = 'hidden';
      input.name = 'unavailable' + b.dataset.shift;
      input.value = b.dataset.date;
      box.appendChild(input);
    });
  });
})();
