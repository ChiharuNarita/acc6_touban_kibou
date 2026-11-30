// 連絡先のモーダル（_ContactDialog.cshtml）。ヘッダーの「連絡先」（.contact-open）で開き、「閉じる」・Esc・枠の外のクリックで閉じる
(function () {
    const dialog = document.getElementById('contact-dialog');
    if (!dialog) return;

    document.querySelectorAll('.contact-open').forEach(btn => btn.addEventListener('click', () => dialog.showModal()));

    dialog.addEventListener('click', e => {
        // 枠の外（背景）をクリックしたときは、dialog 自身がクリックされる
        if (e.target === dialog || e.target.closest('[data-action="close"]')) dialog.close();
    });
})();
