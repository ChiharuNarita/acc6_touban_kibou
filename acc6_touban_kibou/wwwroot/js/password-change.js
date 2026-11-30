// パスワード変更モーダル（_PasswordDialog.cshtml）。ヘッダーの「パスワード変更」とログイン欄の下のリンク（.pw-open）から開く。
// 「確認」でメールアドレスと（伏せ字の）新しいパスワードを見せ、「確定」でフォームを送信する（DB への反映はサーバー側）。
(function () {
    const dialog = document.getElementById('pw-dialog');
    if (!dialog) return;

    const form = document.getElementById('pw-form');
    const email = document.getElementById('pw-email');
    const current = document.getElementById('pw-current');
    const pw = document.getElementById('pw-new');
    const pwConfirm = document.getElementById('pw-new-confirm');
    const error = document.getElementById('pw-error');

    function showStep(step) {
        dialog.querySelectorAll('.dialog-step').forEach(el => { el.hidden = el.dataset.step !== step; });
    }

    document.querySelectorAll('.pw-open').forEach(btn => btn.addEventListener('click', () => {
        // ログイン中ならその人の、ログイン前ならログイン欄に入っているメールアドレスを最初から入れておく
        email.value = dialog.dataset.userEmail || (document.getElementById('email')?.value ?? '').trim();
        current.value = '';
        pw.value = '';
        pwConfirm.value = '';
        error.hidden = true;
        showStep('edit');
        dialog.showModal();
        (email.value ? current : email).focus();
    }));

    dialog.addEventListener('click', e => {
        const action = e.target.closest('[data-action]')?.dataset.action;
        if (action === 'cancel') {
            dialog.close();
        } else if (action === 'back') {
            showStep('edit');
        } else if (action === 'confirm') {
            email.value = email.value.trim();
            let message = '';
            if (!/^[^@\s]+@[^@\s]+$/.test(email.value)) message = 'メールアドレスを正しく入力してください。';
            else if (!current.value) message = '現在のパスワードを入力してください。';
            else if (!pw.value) message = '新しいパスワードを入力してください。';
            else if (pw.value !== pwConfirm.value) message = '新しいパスワードと確認用のパスワードが一致しません。';
            error.textContent = message;
            error.hidden = !message;
            if (message) return;

            document.getElementById('pw-confirm-email').textContent = email.value;
            document.getElementById('pw-confirm-mask').textContent = '●'.repeat(pw.value.length);
            showStep('confirm');
        }
    });

    // 送信中に二重に押されないようにする
    form.addEventListener('submit', () => {
        form.querySelectorAll('button').forEach(b => { b.disabled = true; });
    });
})();
