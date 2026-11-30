-- 募集中かどうかを持たせる（UntenTouban データベース）。2026-11-18 に claude_narita で実行。
-- 管理者ページの「募集を開始」で 1、「募集を停止」で 0 の行を追加する。1 のときだけ、職員のフォームにカレンダーを出す。
-- 今までの行は 0（停止中）になる。新しいアプリを本番に入れたら、管理者ページで「募集を開始」を押す。

ALTER TABLE `Announcements`
  ADD COLUMN `IsOpen` tinyint(1) NOT NULL DEFAULT 0 COMMENT '募集中なら 1（職員のフォームにカレンダーを出す）' AFTER `Deadline`;
