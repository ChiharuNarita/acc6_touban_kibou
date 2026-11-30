-- 管理者ページの「お知らせ」と「受付期間」（運転期・受付期間・提出締切）の設定を保存するテーブル（UntenTouban データベース）
-- テーブルは ID 列だけで作成済み。2026-10-28 に、空の状態で下の列を追加した（claude_narita で実行）。
--
-- 保存するたびに、そのときの設定一式を 1 行追加する（上書き・削除はしない）。一番大きい ID の行が今の設定。
-- ID は通し番号（アプリ側で一番大きい ID の次を付ける）。
--   Notice    … ホームのお知らせの文面。装飾は [b]…[/b]・[u]…[/u]・[red]…[/red] の印で入っている
--   Period    … 運転期「YYYY_N」（例 2026_3）。ShiftRequest.Period と同じ形
--   UpdatedBy … 保存した管理者のメールアドレス

ALTER TABLE `Announcements`
  ADD COLUMN `Notice`      text         NOT NULL COMMENT 'ホームのお知らせの文面（[b] [u] [red] の印付き）',
  ADD COLUMN `Period`      varchar(20)  DEFAULT NULL COMMENT '運転期（YYYY_N、例 2026_3）',
  ADD COLUMN `PeriodStart` date         DEFAULT NULL COMMENT '受付期間の開始日',
  ADD COLUMN `PeriodEnd`   date         DEFAULT NULL COMMENT '受付期間の終了日',
  ADD COLUMN `Deadline`    date         DEFAULT NULL COMMENT '提出締切',
  ADD COLUMN `UpdateTime`  datetime     NOT NULL DEFAULT current_timestamp() COMMENT '保存した日時',
  ADD COLUMN `UpdatedBy`   varchar(255) DEFAULT NULL COMMENT '保存した管理者のメールアドレス';
