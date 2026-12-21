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
    const condSenior = document.getElementById('staff-cond-senior');
    const condNoHoliday = document.getElementById('staff-cond-noholiday');
    const detailToggle = document.getElementById('staff-detail-toggle');
    const detail = document.getElementById('staff-detail');
    const weekly = document.getElementById('staff-weekly');
    const monthly = document.getElementById('staff-monthly');
    const weekdayNg = document.getElementById('staff-weekday-ng');
    const weekdayRows = document.getElementById('weekday-rows');
    const weekdayTemplate = document.getElementById('weekday-row');
    const exclude = document.getElementById('staff-exclude');
    const excludeReason = document.getElementById('staff-exclude-reason');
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
    const shiftNames = { A: '昼', B: '準夜', C: '深夜' };
    const roleText = value => value === 'Admin' ? '管理者' : '一般';
    // 個人条件（任意）：チェックしたものを「, 」区切りにする（サーバー側の ConditionValue と同じ）。確認画面では、なしは「なし」と出す
    const conditionValue = () => [[condSenior, 'シニア'], [condNoHoliday, '休日なし']]
        .filter(([c]) => c.checked).map(([, label]) => label).join(', ');
    const conditionText = value => value ? value.split(',').map(s => s.trim()).filter(s => s).join('・') : 'なし';
    // 確認画面での配分対象外の表示（DB の Exclude：1 → 対象外、0 → 対象）
    const excludeText = value => value ? '対象外（シフト配分に含めない）' : '対象';
    // 確認画面での回数の上限・免除理由の表示
    const limitText = value => value ? `${value} 回まで` : '上限なし';
    const reasonText = (excluded, reason) => !excluded ? '－' : reason || '（記入なし）';

    // 曜日別：1 行が 1 つの曜日（または平日・土日祝）。✓ のないシフトを NG として「平C,土ABC」の形（DB の WeekdayNg）にする。
    // 選べるもの・並び・名前は、プルダウンの選択肢（サーバー側の WeekdayNg.Days）から取る
    const dayLabels = new Map(Array.from(weekdayTemplate.content.querySelectorAll('option'))
        .filter(o => o.value).map(o => [o.value, o.textContent.trim()]));
    function addWeekdayRow(day, ngCodes) {
        const row = weekdayTemplate.content.firstElementChild.cloneNode(true);
        row.querySelector('select').value = day;
        row.querySelectorAll('input').forEach(c => { c.checked = !ngCodes.includes(c.value); });
        weekdayRows.appendChild(row);
        return row;
    }
    document.getElementById('weekday-add').addEventListener('click', () => addWeekdayRow('', '').querySelector('select').focus());
    weekdayRows.addEventListener('click', e => {
        if (!e.target.closest('.weekday-remove')) return;
        e.target.closest('.weekday-row').remove();
        document.getElementById('weekday-add').focus();
    });
    // 入力された行を読む。誤りがあれば error に文を入れる
    function readWeekdays() {
        const ng = new Map();
        for (const row of weekdayRows.children) {
            const day = row.querySelector('select').value;
            const codes = Array.from(row.querySelectorAll('input')).filter(c => !c.checked).map(c => c.value).join('');
            if (!day) return { error: '曜日別の曜日を選んでください。使わない行は「削除」で消してください。' };
            if (ng.has(day)) return { error: `曜日別に${dayLabels.get(day)}が 2 つあります。1 つにまとめてください。` };
            if (!codes) return { error: `曜日別の${dayLabels.get(day)}は、すべてのシフトに ✓ が入っています。入れないシフトの ✓ を外してください。` };
            ng.set(day, codes);
        }
        return { error: '', value: Array.from(dayLabels.keys()).filter(d => ng.has(d)).map(d => d + ng.get(d)).join(',') };
    }
    // 確認画面での表示（"平C,土ABC" → 平日は深夜NG、土曜は終日NG。1 条件ずつ改行する）
    const weekdayText = value => value ? value.split(',').map(t =>
        `${dayLabels.get(t[0]) || t[0]}は${t.length === 4 ? '終日' : Array.from(t.slice(1), c => shiftNames[c]).join('・')}NG`).join('\n') : 'なし';

    function showDetail(show) {
        detail.hidden = !show;
        detailToggle.setAttribute('aria-expanded', show ? 'true' : 'false');
    }
    detailToggle.addEventListener('click', () => {
        showDetail(detail.hidden);
        if (detail.hidden) return;
        weekly.focus({ preventScroll: true });
        detail.parentElement.scrollIntoView({ block: 'nearest' });
    });

    // 入力欄の高さを、詳細設定と免除理由を閉じたときの高さに決める（開いてもモーダルの大きさが変わらず、中でスクロールする）
    const fields = form.querySelector('.staff-fields');
    function fixFieldsHeight() {
        const shown = [detail, excludeReason].filter(el => !el.hidden);
        shown.forEach(el => { el.hidden = true; });
        fields.style.height = '';
        fields.style.height = `${fields.offsetHeight}px`;
        shown.forEach(el => { el.hidden = false; });
        fields.scrollTop = 0;
    }

    // 免除理由は、配分対象外にチェックがあるときだけ出す（外しても書いた文は残し、送信時にサーバー側で捨てる）
    function updateReason() { excludeReason.hidden = !exclude.checked; }
    exclude.addEventListener('change', () => {
        updateReason();
        if (exclude.checked) excludeReason.focus();
    });

    // 確認画面での担当シフトの表示（"A" → 昼、"A, B, C" → 昼・準夜・深夜）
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

    // 画面を切り替え、エンターキーで押されるボタンにフォーカスを移す
    // （確認画面は「確定」、削除の確認画面は誤って消さないよう「戻る」）
    function showStep(step) {
        dialog.querySelectorAll('.dialog-step').forEach(el => { el.hidden = el.dataset.step !== step; });
        if (step === 'confirm') document.getElementById('staff-submit').focus();
        else if (step === 'delete') dialog.querySelector('[data-step="delete"] [data-action="back"]').focus();
        else if (step === 'edit') name.focus();
    }

    // エンターキー：入力画面では「確認」を押したのと同じにする。
    // ブラウザ任せにすると、フォームの最初の送信ボタン（隠れている削除画面の「削除」）が押されてしまうため、必ず止める。
    // ボタンにフォーカスがあるときは、そのボタンが押される（確認画面の「確定」など）。日本語の変換を確定するエンターは無視する
    dialog.addEventListener('keydown', e => {
        if (e.key !== 'Enter' || e.isComposing || e.keyCode === 229) return;
        if (e.target.closest('button')) return;
        e.preventDefault();
        if (!dialog.querySelector('[data-step="edit"]').hidden) {
            dialog.querySelector('[data-step="edit"] [data-action="confirm"]').click();
        } else if (!dialog.querySelector('[data-step="confirm"]').hidden) {
            document.getElementById('staff-submit').click();
        }
    });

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
        condSenior.checked = values.condition.includes('シニア');
        condNoHoliday.checked = values.condition.includes('休日なし');
        weekly.value = values.weekly;
        monthly.value = values.monthly;
        weekdayRows.replaceChildren();
        values.weekdayNg.split(',').filter(t => t).forEach(t => addWeekdayRow(t[0], t.slice(1)));
        showDetail(!!(values.weekly || values.monthly || values.weekdayNg));
        exclude.checked = values.exclude;
        excludeReason.value = values.reason;
        updateReason();
        updateInitialPw();
        editError.hidden = true;
        dialog.showModal();
        showStep('edit');
        fixFieldsHeight();
    }

    document.querySelectorAll('.staff-edit').forEach(btn => {
        btn.addEventListener('click', () => open({
            id: btn.dataset.id,
            name: btn.dataset.name || '',
            mail: btn.dataset.mail || '',
            status: btn.dataset.status || '',
            role: btn.dataset.role || '',
            condition: btn.dataset.condition || '',
            weekly: btn.dataset.weekly || '',
            monthly: btn.dataset.monthly || '',
            weekdayNg: btn.dataset.weekdayNg || '',
            reason: btn.dataset.reason || '',
            exclude: btn.dataset.exclude === 'true'
        }, false));
    });

    document.querySelector('.staff-create')?.addEventListener('click', () =>
        open({ id: '', name: '', mail: '', status: '', role: '', condition: '', weekly: '', monthly: '', weekdayNg: '', reason: '', exclude: false }, true));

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
                ['個人条件', conditionText(original.condition)],
                ['週の上限', limitText(original.weekly)],
                ['月の上限', limitText(original.monthly)],
                ['曜日別', weekdayText(original.weekdayNg)],
                ['配分対象外', excludeText(original.exclude)],
                ['免除理由', reasonText(original.exclude, original.reason)]
            ]) {
                const tr = tbody.insertRow();
                tr.insertCell().textContent = label;
                tr.insertCell().textContent = value;
            }
            showStep('delete');
        } else if (action === 'confirm') {
            name.value = normalizeName(name.value);
            mail.value = mail.value.trim();
            excludeReason.value = excludeReason.value.trim();

            const weekdays = readWeekdays();
            weekdayNg.value = weekdays.value || '';
            let error = '';
            if (!name.value) error = '氏名を入力してください。';
            else if (!/^[^@\s]+@[^@\s]+$/.test(mail.value)) error = 'メールアドレスを正しく入力してください。';
            else if (!statusValue()) error = '担当シフトを選んでください。';
            else if (!weekly.validity.valid) error = '週の回数は 1～7 で入力してください。';
            else if (!monthly.validity.valid) error = '月の回数は 1～31 で入力してください。';
            else if (weekdays.error) error = weekdays.error;
            else if (needsInitialPw() && !initialPw.value) error = '初期パスワードを入力してください。';
            else if (needsInitialPw() && initialPw.value !== initialPwConfirm.value) error = '初期パスワードと確認用のパスワードが一致しません。';
            editError.textContent = error;
            editError.hidden = !error;
            // 詳細設定の入力の誤りが、閉じた詳細設定の中にあって見えないことのないようにする
            if (!weekly.validity.valid || !monthly.validity.valid || weekdays.error) showDetail(true);
            if (error) return;

            const rows = [
                ['ID', original.id, creating ? '登録時に自動で付きます' : original.id],
                ['氏名', original.name, name.value],
                ['メールアドレス', original.mail, mail.value],
                ['担当シフト', shiftText(original.status), shiftText(statusValue())],
                ['権限', roleText(original.role), roleText(role.value)],
                ['個人条件', conditionText(original.condition), conditionText(conditionValue())],
                ['週の上限', limitText(original.weekly), limitText(weekly.value)],
                ['月の上限', limitText(original.monthly), limitText(monthly.value)],
                ['曜日別', weekdayText(original.weekdayNg), weekdayText(weekdayNg.value)],
                ['配分対象外', excludeText(original.exclude), excludeText(exclude.checked)],
                ['免除理由', reasonText(original.exclude, original.reason), reasonText(exclude.checked, excludeReason.value)]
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
