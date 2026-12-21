// 管理者ページの「配分する」。設定を入れて送ると、サーバーが裏で計算を始めるので、終わるまで 1 秒ごとに進み具合を確かめ、
// 終わったら配分結果の画面へ移る。失敗したら理由をモーダルに出し、前の結果はそのまま残る。
(function () {
    const dialog = document.getElementById('allocate-dialog');
    if (!dialog) return;
    const form = document.getElementById('allocate-form');
    const errorBox = dialog.querySelector('.allocate-error');
    const progress = dialog.querySelector('.allocate-progress');
    const controls = Array.from(form.querySelectorAll('button, input:not([type="hidden"])'));
    let running = false;

    // 提出状況を読めなかったときは、ボタンが出ていない
    document.querySelector('.allocate-open')?.addEventListener('click', () => {
        if (!running) showError('');
        dialog.showModal();
    });
    dialog.addEventListener('click', e => {
        if (e.target.closest('[data-action]')?.dataset.action === 'cancel') dialog.close();
    });
    // 配分中は Esc でも閉じない
    dialog.addEventListener('cancel', e => { if (running) e.preventDefault(); });

    function showError(message) {
        errorBox.textContent = message;
        errorBox.hidden = !message;
    }

    function setRunning(value) {
        running = value;
        progress.hidden = !value;
        controls.forEach(c => { c.disabled = value; });
    }

    // 通信の失敗は network を付けて投げ、サーバーが返した誤りと区別する
    async function requestJson(url, options) {
        let response;
        try {
            response = await fetch(url, options);
        } catch {
            throw Object.assign(new Error('サーバーに接続できませんでした。もう一度お試しください。'), { network: true });
        }
        const result = await response.json().catch(() => null);
        if (!response.ok || !result) throw new Error(result?.message ?? '配分できませんでした。ページを再読み込みしてください。');
        return result;
    }

    const wait = ms => new Promise(resolve => setTimeout(resolve, ms));

    async function waitForResult(id) {
        let failures = 0;
        for (;;) {
            await wait(1000);
            let status;
            try {
                status = await requestJson(`${form.dataset.statusUrl}?id=${encodeURIComponent(id)}`, { cache: 'no-store' });
                failures = 0;
            } catch (err) {
                // 計算は続いているので、一時的な通信の切れでは止めない
                if (err.network && ++failures < 10) continue;
                throw err;
            }
            if (status.state === 'done') return status.url;
            if (status.state === 'failed') throw new Error(status.message);
        }
    }

    form.addEventListener('submit', async e => {
        e.preventDefault();
        if (running) return;
        const body = new FormData(form); // 入力欄を押せなくする前に集める
        showError('');
        setRunning(true);
        try {
            const { id } = await requestJson(form.action, { method: 'POST', body });
            location.href = await waitForResult(id);
        } catch (err) {
            setRunning(false);
            showError(err.message);
        }
    });
})();
