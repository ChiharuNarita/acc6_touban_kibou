// パトロールシフト：「シフトを追加」でメンバーのプルダウンを出し、選ぶとその日に追加して保存する。× で削除する。
(function () {
    const form = document.getElementById('patrol-form');
    if (!form) return;
    const template = document.getElementById('patrol-select');

    async function post(url, values) {
        const body = new FormData(form); // 偽造防止トークン
        Object.entries(values).forEach(([k, v]) => body.append(k, v));
        let response;
        try {
            response = await fetch(url, { method: 'POST', body });
        } catch {
            throw new Error('サーバーに接続できませんでした。もう一度お試しください。');
        }
        const result = await response.json().catch(() => null);
        if (!response.ok || !result) throw new Error(result?.message ?? '保存できませんでした。ページを再読み込みしてください。');
        return result;
    }

    function showError(row, message) {
        const p = row.querySelector('.patrol-error');
        p.textContent = message;
        p.hidden = !message;
    }

    function memberElement(id, name) {
        const span = document.createElement('span');
        span.className = 'patrol-member';
        span.dataset.id = id;
        span.dataset.name = name;
        span.textContent = name;
        const remove = document.createElement('button');
        remove.type = 'button';
        remove.className = 'patrol-remove';
        remove.title = '削除';
        remove.setAttribute('aria-label', `${name}を削除`);
        remove.textContent = '×';
        span.appendChild(remove);
        return span;
    }

    // プルダウンを閉じて「シフトを追加」に戻す
    function closeSelect(select) {
        const add = select.closest('tr').querySelector('.patrol-add');
        add.hidden = false;
        select.remove();
        return add;
    }

    function openSelect(add) {
        const row = add.closest('tr');
        showError(row, '');
        const select = template.content.firstElementChild.cloneNode(true);
        // その日にもういる人は選べないようにする
        const names = new Set(Array.from(row.querySelectorAll('.patrol-member'), m => m.dataset.name));
        Array.from(select.options).forEach(o => { if (names.has(o.value)) o.remove(); });

        let saving = false;
        select.addEventListener('change', async () => {
            const name = select.value;
            if (!name || saving) return;
            saving = true;
            select.disabled = true;
            try {
                const { id } = await post(form.dataset.addUrl, { date: row.dataset.date, name });
                select.before(memberElement(id, name));
            } catch (err) {
                showError(row, err.message);
            }
            closeSelect(select).focus();
        });
        // 選ばずに離れたとき・Esc では何も追加しない
        select.addEventListener('blur', () => { if (!saving && select.isConnected) closeSelect(select); });
        select.addEventListener('keydown', e => { if (e.key === 'Escape' && !saving) closeSelect(select).focus(); });

        add.hidden = true;
        add.before(select);
        select.focus();
        // 1 回のクリックで選択肢まで開く（対応していないブラウザでは、プルダウンを出すだけ）
        try { select.showPicker(); } catch { /* 何もしない */ }
    }

    document.addEventListener('click', async e => {
        const add = e.target.closest('.patrol-add');
        if (add) {
            openSelect(add);
            return;
        }
        const remove = e.target.closest('.patrol-remove');
        if (!remove) return;
        const row = remove.closest('tr');
        const member = remove.closest('.patrol-member');
        showError(row, '');
        remove.disabled = true;
        try {
            await post(form.dataset.deleteUrl, { id: member.dataset.id });
            member.remove();
        } catch (err) {
            remove.disabled = false;
            showError(row, err.message);
        }
    });
})();