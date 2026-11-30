-- Staff テーブルにログイン用の 2 列を追加する（UntenTouban データベース）
-- 2026-10-26。claude_narita（テーブル変更権限あり）で実行する。
-- テーブルの作り直しはせず ALTER TABLE で追加するだけ。既存の行は変更せず、追加した 2 列は NULL になる。
-- 列名は既存の列（ID・Name・Mail・Status）に合わせて頭文字を大文字にする。
--
-- Password … ログイン用パスワード。今は管理者だけが設定し、一般スタッフは NULL のまま。
--             ハッシュ化は後でアプリ側で実装する（この時点では平文を入れる想定はしていない）
-- Role     … 管理者は 'Admin'、一般スタッフは NULL。管理者ページへのアクセス権の判定に使う予定

ALTER TABLE `Staff`
  ADD COLUMN `Password` varchar(255) NULL DEFAULT NULL COMMENT 'ログイン用パスワード（管理者のみ。ハッシュ化は後でアプリ側で実装）',
  ADD COLUMN `Role`     varchar(20)  NULL DEFAULT NULL COMMENT '権限（管理者は Admin、一般スタッフは NULL）';

-- ※ 2026-10-26 には最初 password・role（小文字）で追加し、同日に次の文で頭文字を大文字に変更した
-- ALTER TABLE `Staff` RENAME COLUMN `password` TO `Password`, RENAME COLUMN `role` TO `Role`;
