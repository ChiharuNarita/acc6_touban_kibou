// 管理者ページのお知らせ編集：入力欄の中で太字・下線・赤字をそのまま確認しながら編集する
// 保存するときは、見た目の装飾を [b]…[/b]・[u]…[/u]・[red]…[/red] の印に直して送る（Services/NoticeFormatter.cs と同じ規則）
(function () {
  const editor = document.getElementById('notice-editor');
  const hidden = document.getElementById('notice');
  if (!editor || !hidden) return;

  const RED = '#b23b3b'; // site.css の --deadline と同じ色
  const redRgb = (function () {
    const probe = document.createElement('span');
    probe.style.color = RED;
    document.body.appendChild(probe);
    const rgb = getComputedStyle(probe).color;
    probe.remove();
    return rgb;
  })();

  document.execCommand('styleWithCSS', false, true);

  const buttons = document.querySelectorAll('[data-format]');

  // カーソル位置の装飾に合わせて、ボタンを押された見た目にする
  function updateButtons() {
    const sel = getSelection();
    if (!sel.rangeCount || !editor.contains(sel.anchorNode)) return;
    const state = {
      bold: document.queryCommandState('bold'),
      underline: document.queryCommandState('underline'),
      red: document.queryCommandValue('foreColor') === redRgb
    };
    buttons.forEach(function (btn) {
      btn.setAttribute('aria-pressed', state[btn.dataset.format] ? 'true' : 'false');
    });
  }

  // ボタンを押しても選択範囲が外れないようにする
  buttons.forEach(function (btn) {
    btn.addEventListener('mousedown', function (e) { e.preventDefault(); });
    btn.addEventListener('click', function () {
      editor.focus();
      const format = btn.dataset.format;
      if (format === 'red') {
        // すでに赤字なら元の文字色に戻す
        const isRed = document.queryCommandValue('foreColor') === redRgb;
        document.execCommand('foreColor', false, isRed ? getComputedStyle(editor).color : RED);
      } else {
        document.execCommand(format);
      }
      updateButtons();
    });
  });

  document.addEventListener('selectionchange', updateButtons);

  // 斜体は保存できないので、Ctrl+I は効かないようにする（Ctrl+B・Ctrl+U はそのまま使える）
  editor.addEventListener('keydown', function (e) {
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'i') e.preventDefault();
  });

  // 下線は子要素に引き継がれないため、編集欄までさかのぼって調べる
  function isUnderlined(el) {
    for (let node = el; node && node !== editor; node = node.parentElement) {
      if (node.nodeName === 'U' || getComputedStyle(node).textDecorationLine.indexOf('underline') >= 0) return true;
    }
    return false;
  }

  // 表示されている文字ごとに太字・下線・赤字かを調べて、印付きの文字列にする
  function serialize() {
    const runs = [];
    function push(text, bold, underline, red) {
      const last = runs[runs.length - 1];
      if (last && last.bold === bold && last.underline === underline && last.red === red) last.text += text;
      else runs.push({ text: text, bold: bold, underline: underline, red: red });
    }
    function endsWithNewline() {
      const last = runs[runs.length - 1];
      return !last || last.text.endsWith('\n');
    }
    function walk(node) {
      node.childNodes.forEach(function (child) {
        if (child.nodeType === Node.TEXT_NODE) {
          const parent = child.parentElement;
          const style = getComputedStyle(parent);
          push(child.nodeValue, parseInt(style.fontWeight, 10) >= 600, isUnderlined(parent), style.color === redRgb);
        } else if (child.nodeName === 'BR') {
          push('\n', false, false, false);
        } else if (child.nodeType === Node.ELEMENT_NODE) {
          // 改行で作られた段落（div・p）は前で改行する
          const block = child.nodeName === 'DIV' || child.nodeName === 'P';
          if (block && !endsWithNewline()) push('\n', false, false, false);
          walk(child);
        }
      });
    }
    walk(editor);

    return runs.map(function (r) {
      if (!r.text.trim()) return r.text;
      // 前後の空白や改行は印の外に出す
      const m = r.text.match(/^(\s*)([\s\S]*?)(\s*)$/);
      let t = m[2];
      if (r.underline) t = '[u]' + t + '[/u]';
      if (r.red) t = '[red]' + t + '[/red]';
      if (r.bold) t = '[b]' + t + '[/b]';
      return m[1] + t + m[3];
    }).join('').replace(/\n+$/, '');
  }

  editor.closest('form').addEventListener('submit', function () {
    hidden.value = serialize();
  });
})();
