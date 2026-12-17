// 管理者ページの「募集を開始」：期間に保存していない変更があれば、そのまま始めずに確認のポップを出す。
// ポップの「保存して募集を開始」は、期間のフォーム（period-form）を open=true で送る。
(function () {
    const openForm = document.getElementById('open-form');
    const periodForm = document.getElementById('period-form');
    const dialog = document.getElementById('open-dialog');
    if (!openForm || !periodForm || !dialog) return;

    const field = name => periodForm.elements.namedItem(name);

    // ページを開いたとき（＝保存済みの設定）の値から変わっているか
    function isChanged(el) {
        if (el.tagName !== 'SELECT') return el.value !== el.defaultValue;
        const saved = Array.from(el.options).find(o => o.defaultSelected);
        return el.value !== (saved ? saved.value : '');
    }

    function hasUnsaved() {
        return openForm.dataset.hasPeriod !== 'true' ||
            ['periodYear', 'periodNo', 'deadline', 'deadlineTime', 'start', 'end'].some(n => isChanged(field(n)));
    }

    // 2026-11-03 → 2026年11月3日
    function dateText(iso) {
        const [y, m, d] = iso.split('-').map(Number);
        return `${y}年${m}月${d}日`;
    }

    function selectedText(name) {
        const el = field(name);
        return el.options[el.selectedIndex].text;
    }

    openForm.addEventListener('submit', e => {
        if (!hasUnsaved()) return;
        e.preventDefault();
        // 未入力の欄があれば、ポップを出さずにその欄を知らせる
        if (!periodForm.reportValidity()) return;

        const deadline = field('deadline').value;
        document.getElementById('open-period').textContent = `${selectedText('periodYear')} ${selectedText('periodNo')}`;
        document.getElementById('open-deadline').textContent =
            deadline ? `${dateText(deadline)} ${field('deadlineTime').value || '00:00'}` : 'なし';
        document.getElementById('open-range').textContent =
            `${dateText(field('start').value)} ～ ${dateText(field('end').value)}`;
        dialog.showModal();
    });

    dialog.addEventListener('click', e => {
        if (e.target.closest('[data-action]')?.dataset.action === 'cancel') dialog.close();
    });
})();