// データベース管理の編集モーダル。
// 「編集」で行の値を入れて開き、「確認」で変更前・変更後を並べ、「確定」でフォームを送信する（DB への反映はサーバー側）。
(function () {
    const dialog = document.getElementById('staff-dialog');
    if (!dialog) return;

    const form = document.getElementById('staff-form');
    const name = document.getElementById('staff-name');
    const mail = document.getElementById('staff-mail');
    const statusA = document.getElementById('staff-status-a');
    const statusB = document.getElementById('staff-status-b');
    const statusC = document.getElementById('staff-status-c');
    const role = document.getElementById('staff-role');
    const exclude = document.getElementById('staff-exclude');
    const initialPw = document.getElementById('staff-initial-pw');
    const initialPwConfirm = document.getElementById('staff-initial-pw-confirm');
    const editError = document.getElementById('staff-edit-error');
    const nameWarning = document.getElementById('staff-name-warning');
    let original = {};

    // サーバー側（StaffDirectory.NormalizeName）と同じく、全角スペース・連続した空白を半角スペース 1 つにする
    const normalizeName = s => s.replace(/　/g, ' ').trim().replace(/ {2,}/g, ' ');

    // チェックボックスから DB に入れる Status を作る（チェックした記号を「, 」区切り。例 "A"・"A, B"・"A, B, C"）
    const statusValue = () => [[statusA, 'A'], [statusB, 'B'], [statusC, 'C']]
        .filter(([c]) => c.checked).map(([, code]) => code).join(', ');
    // シフトの記号と画面の名前
    const shiftNames = { A: '昼', B: '準夜', C: '夜' };
    const roleText = value => value === 'Admin' ? '管理者' : '一般';
    // 確認画面での配分対象外の表示（DB の Exclude：1 → 対象外、0 → 対象）
    const excludeText = value => value ? '対象外（シフト配分に含めない）' : '対象';
    // 確認画面での担当シフトの表示（"A" → 昼、"A, B, C" → 昼・準夜・夜）
    const shiftText = value => value.split(',').map(s => s.trim()).filter(s => s).map(s => shiftNames[s] || s).join('・');

    // 新規登録のときだけ（管理者・一般とも）、初期パスワードの欄を出す（隠すときは値も消して送らない）
    let creating = false;
    const needsInitialPw = () => creating;
    function updateInitialPw() {
        const show = needsInitialPw();
        dialog.querySelectorAll('.initial-pw').forEach(el => { el.hidden = !show; });
        initialPw.disabled = initialPwConfirm.disabled = !show;
        initialPw.value = initialPwConfirm.value = '';
    }

    function showStep(step) {
        dialog.querySelectorAll('.dialog-step').forEach(el => { el.hidden = el.dataset.step !== step; });
    }

    // 編集（行の値を入れて開く）と新規登録（空で開く）で、見出し・送信先・確認画面の表をかえる
    const confirmHead = document.getElementById('staff-confirm-head');
    function open(values, isCreate) {
        creating = isCreate;
        original = values;
        form.action = isCreate ? form.dataset.createAction : form.dataset.updateAction;
        document.getElementById('staff-dialog-title').textContent = isCreate ? '職員の新規登録' : '職員情報の編集';
        document.getElementById('staff-confirm-title').textContent = isCreate ? '登録内容の確認' : '編集内容の確認';
        document.getElementById('staff-confirm-lead').textContent = isCreate
            ? 'この内容で登録します。よろしければ「確定」を押してください。'
            : '変更した項目は色付きで表示しています。よろしければ「確定」を押してください。';
        confirmHead.innerHTML = isCreate
            ? '<tr><th>項目</th><th>登録内容</th></tr>'
            : '<tr><th>項目</th><th>変更前</th><th>変更後</th></tr>';
        document.getElementById('staff-name-note').hidden = !isCreate;
        // 削除は編集のときだけ（新規登録では出さない）
        document.getElementById('staff-delete-open').hidden = isCreate;
        document.getElementById('staff-id').value = values.id;
        document.getElementById('staff-id-text').textContent = isCreate ? '登録時に自動で付きます' : values.id;
        name.value = values.name;
        mail.value = values.mail;
        statusA.checked = values.status.includes('A');
        statusB.checked = values.status.includes('B');
        statusC.checked = values.status.includes('C');
        role.value = values.role === 'Admin' ? 'Admin' : '';
        exclude.checked = values.exclude;
        updateInitialPw();
        editError.hidden = true;
        showStep('edit');
        dialog.showModal();
        name.focus();
    }

    document.querySelectorAll('.staff-edit').forEach(btn => {
        btn.addEventListener('click', () => open({
            id: btn.dataset.id,
            name: btn.dataset.name || '',
            mail: btn.dataset.mail || '',
            status: btn.dataset.status || '',
            role: btn.dataset.role || '',
            exclude: btn.dataset.exclude === 'true'
        }, false));
    });

    document.querySelector('.staff-create')?.addEventListener('click', () =>
        open({ id: '', name: '', mail: '', status: '', role: '', exclude: false }, true));

    dialog.addEventListener('click', e => {
        const action = e.target.closest('[data-action]')?.dataset.action;
        if (action === 'cancel') {
            dialog.close();
        } else if (action === 'back') {
            showStep('edit');
        } else if (action === 'delete') {
            // ログイン中の管理者自身は削除できない（確認画面には進まず、赤字で知らせるだけ）
            if (original.mail.toLowerCase() === (form.dataset.selfMail || '').toLowerCase()) {
                editError.textContent = 'ログイン中の管理者自身は削除できません。';
                editError.hidden = false;
                return;
            }
            // 削除するのは DB にある今の値（入力欄で書き換え途中の値ではない）
            const tbody = document.getElementById('staff-delete-rows');
            tbody.replaceChildren();
            for (const [label, value] of [
                ['ID', original.id],
                ['氏名', original.name],
                ['メールアドレス', original.mail],
                ['担当シフト', shiftText(original.status)],
                ['権限', roleText(original.role)],
                ['配分対象外', excludeText(original.exclude)]
            ]) {
                const tr = tbody.insertRow();
                tr.insertCell().textContent = label;
                tr.insertCell().textContent = value;
            }
            showStep('delete');
        } else if (action === 'confirm') {
            name.value = normalizeName(name.value);
            mail.value = mail.value.trim();

            let error = '';
            if (!name.value) error = '氏名を入力してください。';
            else if (!/^[^@\s]+@[^@\s]+$/.test(mail.value)) error = 'メールアドレスを正しく入力してください。';
            else if (!statusValue()) error = '担当シフトを選んでください。';
            else if (needsInitialPw() && !initialPw.value) error = '初期パスワードを入力してください。';
            else if (needsInitialPw() && initialPw.value !== initialPwConfirm.value) error = '初期パスワードと確認用のパスワードが一致しません。';
            editError.textContent = error;
            editError.hidden = !error;
            if (error) return;

            const rows = [
                ['ID', original.id, creating ? '登録時に自動で付きます' : original.id],
                ['氏名', original.name, name.value],
                ['メールアドレス', original.mail, mail.value],
                ['担当シフト', shiftText(original.status), shiftText(statusValue())],
                ['権限', roleText(original.role), roleText(role.value)],
                ['配分対象外', excludeText(original.exclude), excludeText(exclude.checked)]
            ];
            if (needsInitialPw()) rows.push(['初期パスワード', '', '●'.repeat(initialPw.value.length)]);
            const tbody = document.getElementById('staff-confirm-rows');
            tbody.replaceChildren();
            for (const [label, before, after] of rows) {
                const tr = tbody.insertRow();
                tr.insertCell().textContent = label;
                // 新規登録は登録内容だけを並べる。編集は変更前・変更後を並べ、変更した行に色を付ける
                if (!creating) {
                    if (before !== after) tr.className = 'is-changed';
                    tr.insertCell().textContent = before;
                }
                tr.insertCell().textContent = after;
            }
            nameWarning.hidden = name.value.includes(' ');
            showStep('confirm');
        }
    });

    // 送信中に二重に押されないようにする
    form.addEventListener('submit', () => {
        form.querySelectorAll('button').forEach(b => { b.disabled = true; });
    });
})();
