// 管理者ページの「過去の記録を見る」モーダル。年と期を選んで「表示」で、その期の提出状況を開く（GET で送るだけ）。
(function () {
    const dialog = document.getElementById('history-dialog');
    if (!dialog) return;

    document.querySelector('.history-open').addEventListener('click', () => dialog.showModal());

    dialog.addEventListener('click', e => {
        if (e.target.closest('[data-action]')?.dataset.action === 'cancel') dialog.close();
    });
})();
