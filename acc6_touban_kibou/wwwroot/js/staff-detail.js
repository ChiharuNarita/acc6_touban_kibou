// 詳細設定（週・月・シフト別の回数の上限と、曜日別の NG）の入力欄（_StaffDetailFields）。
// データベース管理の編集モーダル（staff-edit.js）と、職員の画面の詳細設定（my-detail.js）で共通に使う。
window.staffDetail = (function () {
    const weekly = document.getElementById('staff-weekly');
    if (!weekly) return null;
    const monthly = document.getElementById('staff-monthly');
    const shiftMax = { A: document.getElementById('staff-shift-max-a'), B: document.getElementById('staff-shift-max-b'), C: document.getElementById('staff-shift-max-c') };
    const weekdayNg = document.getElementById('staff-weekday-ng');
    const weekdayRows = document.getElementById('weekday-rows');
    const weekdayTemplate = document.getElementById('weekday-row');

    // シフトの記号と画面の名前
    const shiftNames = { A: '昼', B: '準夜', C: '深夜' };

    // 確認画面での表示
    const limitText = value => value ? `${value} 回まで` : '上限なし';
    // シフト別の期全体の上限：入力欄 → 「A1,C2」の形（DB の ShiftPeriodMax）、確認画面では「昼 1 回・深夜 2 回まで」
    const shiftMaxValue = () => Object.entries(shiftMax).filter(([, el]) => el.value).map(([code, el]) => code + Number(el.value)).join(',');
    const shiftMaxText = value => value ? value.split(',').map(t => `${shiftNames[t[0]]} ${t.slice(1)} 回`).join('・') + 'まで' : '上限なし';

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

    return {
        shiftNames,
        focus: () => weekly.focus({ preventScroll: true }),
        // 入力欄に値を入れる（DB の書き方。設定がなければ空文字）
        load(values) {
            weekly.value = values.weekly;
            monthly.value = values.monthly;
            Object.values(shiftMax).forEach(el => { el.value = ''; });
            values.shiftMax.split(',').filter(t => t).forEach(t => { shiftMax[t[0]].value = t.slice(1); });
            weekdayRows.replaceChildren();
            values.weekdayNg.split(',').filter(t => t).forEach(t => addWeekdayRow(t[0], t.slice(1)));
        },
        // 入力欄を確かめて、送信用の hidden（曜日別）を作る。誤りがあれば、その文を返す（なければ空文字）
        validate() {
            const weekdays = readWeekdays();
            weekdayNg.value = weekdays.value || '';
            if (!weekly.validity.valid) return '週の回数は 1～7 で入力してください。';
            if (!monthly.validity.valid) return '月の回数は 1～31 で入力してください。';
            if (Object.values(shiftMax).some(el => !el.validity.valid)) return 'シフト別の回数は 1～31 で入力してください。';
            return weekdays.error;
        },
        // 今の入力欄の値（validate のあとに使う）
        values: () => ({ weekly: weekly.value, monthly: monthly.value, shiftMax: shiftMaxValue(), weekdayNg: weekdayNg.value }),
        // 確認画面の行：[項目, 表示]
        rows: values => [
            ['週の上限', limitText(values.weekly)],
            ['月の上限', limitText(values.monthly)],
            ['シフト別の期全体の上限', shiftMaxText(values.shiftMax)],
            ['曜日別', weekdayText(values.weekdayNg)]
        ]
    };
})();
