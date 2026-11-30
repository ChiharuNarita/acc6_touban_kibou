// 管理者ページの「CSVで出力」。表示している期の提出状況を CSV で保存する。
// Edge・Chrome では「名前を付けて保存」の画面を出し、ファイル名（期と出力した日付）を最初から入れておく。
// その画面が使えないブラウザでは、同じファイル名で通常のダウンロードにする。
(function () {
    const button = document.querySelector('.csv-export');
    if (!button) return;

    async function fetchCsv() {
        const res = await fetch(button.dataset.url);
        if (!res.ok) throw new Error(await res.text() || 'CSV を出力できませんでした。');
        return res.blob();
    }

    // ファイル名は「シフト希望_2026Ⅲ_202610271629.csv」（期と、ボタンを押した日時を分まで）
    function fileName() {
        const now = new Date();
        const p = n => String(n).padStart(2, '0');
        return `${button.dataset.filenameBase}_${now.getFullYear()}${p(now.getMonth() + 1)}${p(now.getDate())}${p(now.getHours())}${p(now.getMinutes())}.csv`;
    }

    button.addEventListener('click', async () => {
        const name = fileName();
        button.disabled = true;
        try {
            if (window.showSaveFilePicker) {
                // 保存先の画面はクリック直後に開く必要があるので、CSV の取得より先に開く
                let handle;
                try {
                    handle = await window.showSaveFilePicker({
                        suggestedName: name,
                        types: [{ description: 'CSV ファイル', accept: { 'text/csv': ['.csv'] } }]
                    });
                } catch (e) {
                    if (e.name === 'AbortError') return; // 「キャンセル」を押したとき
                    throw e;
                }
                const blob = await fetchCsv();
                const writable = await handle.createWritable();
                await writable.write(blob);
                await writable.close();
            } else {
                const url = URL.createObjectURL(await fetchCsv());
                const a = document.createElement('a');
                a.href = url;
                a.download = name;
                document.body.appendChild(a);
                a.click();
                a.remove();
                URL.revokeObjectURL(url);
            }
        } catch (e) {
            alert(e.message);
        } finally {
            button.disabled = false;
        }
    });
})();
