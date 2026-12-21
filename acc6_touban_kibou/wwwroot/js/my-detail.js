// シフト希望の画面の「詳細設定」：職員が自分の回数の上限と曜日別の NG を編集する。
// 保存すると画面を読み込み直すので、カレンダーに入力中の内容も一緒に送り、サーバーに下書きとして預かってもらう
(function () {
    const dialog = document.getElementById('my-detail-dialog');
    if (!dialog || !window.staffDetail) return;
    const detail = window.staffDetail;
    const form = document.getElementById('my-detail-form');
    const error = document.getElementById('my-detail-error');
    const shiftForm = document.getElementById('shift-form');

    document.getElementById('my-detail-open').addEventListener('click', () => {
        detail.load({
            weekly: form.dataset.weekly || '', monthly: form.dataset.monthly || '',
            shiftMax: form.dataset.shiftMax || '', weekdayNg: form.dataset.weekdayNg || ''
        });
        error.hidden = true;
        dialog.showModal();
        detail.focus();
    });
    dialog.addEventListener('click', e => {
        if (e.target.closest('[data-action]')?.dataset.action === 'cancel') dialog.close();
    });

    // カレンダーの今の状態（入れるシフトと、グレーにした日）を hidden 項目にする
    function addCalendar() {
        const box = document.getElementById('my-detail-calendar');
        box.replaceChildren();
        const add = (name, value) => {
            const input = document.createElement('input');
            input.type = 'hidden';
            input.name = name;
            input.value = value;
            box.appendChild(input);
        };
        const shifts = Array.from(shiftForm.querySelectorAll('input[name="shifts"]')).filter(c => c.checked).map(c => c.value);
        shifts.forEach(code => add('shifts', code));
        shiftForm.querySelectorAll('.shift-btn.is-off').forEach(b => {
            if (shifts.includes(b.dataset.shift)) add('unavailable' + b.dataset.shift, b.dataset.date);
        });
    }

    form.addEventListener('submit', e => {
        const message = detail.validate();
        error.textContent = message;
        error.hidden = !message;
        if (message) {
            e.preventDefault();
            return;
        }
        addCalendar();
        form.querySelectorAll('button').forEach(b => { b.disabled = true; });
    });
})();
