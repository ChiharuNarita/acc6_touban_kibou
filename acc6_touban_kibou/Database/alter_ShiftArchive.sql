-- 確定版シフト表を保存する ShiftArchive テーブルに列を追加する（UntenTouban データベース）
-- 2026-11-05 に claude_narita で実行。実行前は ID 列だけ・0 行だった。ほかのテーブルは変更しない。
--
--   term       … 対象の運転期（運転期ごとのデータを区別するため INDEX を付ける。同じ期の複数行は禁止していない）
--   Ashift     … Aシフトの配分結果（文字列）
--   Bshift     … Bシフトの配分結果（文字列）
--   submittime … 登録日時（新規登録時に現在日時が自動で入る）
--   updatetime … 最終更新日時（新規登録時に現在日時が入り、行を更新すると自動で更新される）

ALTER TABLE `ShiftArchive`
  ADD COLUMN `term`       varchar(255) NOT NULL COMMENT '対象の運転期',
  ADD COLUMN `Ashift`     text         DEFAULT NULL COMMENT 'Aシフトの配分結果',
  ADD COLUMN `Bshift`     text         DEFAULT NULL COMMENT 'Bシフトの配分結果',
  ADD COLUMN `submittime` datetime     NOT NULL DEFAULT current_timestamp() COMMENT '登録日時',
  ADD COLUMN `updatetime` datetime     NOT NULL DEFAULT current_timestamp() ON UPDATE current_timestamp() COMMENT '最終更新日時',
  ADD KEY `IX_ShiftArchive_term` (`term`);
