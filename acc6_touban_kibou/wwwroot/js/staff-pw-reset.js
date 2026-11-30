// データベース管理のパスワードリセットのモーダル。
// 表の「パスワードリセット」で職員の情報を入れて開き、「確認」で確認画面、「確定」でフォームを送信する（DB への反映はサーバー側）。
(function () {
    const dialog = document.getElementById('pw-reset-dialog');
    if (!dialog) return;

    const form = document.getElementById('pw-reset-form');
    const pw = document.getElementById('pw-reset-new');
    const pwConfirm = document.getElementById('pw-reset-confirm');
    const error = document.getElementById('pw-reset-error');
    let target = {};

    function showStep(step) {
        dialog.querySelectorAll('.dialog-step').forEach(el => { el.hidden = el.dataset.step !== step; });
    }

    document.querySelectorAll('.staff-pw-reset').forEach(btn => {
        btn.addEventListener('click', () => {
            target = { id: btn.dataset.id, name: btn.dataset.name || '', mail: btn.dataset.mail || '' };
            document.getElementById('pw-reset-id').value = target.id;
            document.getElementById('pw-reset-id-text').textContent = target.id;
            document.getElementById('pw-reset-name').textContent = target.name;
            document.getElementById('pw-reset-mail').textContent = target.mail;
            pw.value = '';
            pwConfirm.value = '';
            error.hidden = true;
            showStep('edit');
            dialog.showModal();
            pw.focus();
        });
    });

    dialog.addEventListener('click', e => {
        const action = e.target.closest('[data-action]')?.dataset.action;
        if (action === 'cancel') {
            dialog.close();
        } else if (action === 'back') {
            showStep('edit');
        } else if (action === 'confirm') {
            let message = '';
            if (!pw.value) message = '初期パスワードを入力してください。';
            else if (pw.value !== pwConfirm.value) message = '初期パスワードと確認用のパスワードが一致しません。';
            error.textContent = message;
            error.hidden = !message;
            if (message) return;

            const tbody = document.getElementById('pw-reset-rows');
            tbody.replaceChildren();
            for (const [label, value] of [
                ['ID', target.id],
                ['氏名', target.name],
                ['メールアドレス', target.mail],
                ['初期パスワード', '●'.repeat(pw.value.length)]
            ]) {
                const tr = tbody.insertRow();
                tr.insertCell().textContent = label;
                tr.insertCell().textContent = value;
            }
            showStep('confirm');
        }
    });

    // 送信中に二重に押されないようにする
    form.addEventListener('submit', () => {
        form.querySelectorAll('button').forEach(b => { b.disabled = true; });
    });
})();
