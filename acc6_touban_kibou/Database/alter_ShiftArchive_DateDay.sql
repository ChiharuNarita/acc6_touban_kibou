-- ShiftArchive テーブルの term と Ashift の間に Date・Day 列を追加する（UntenTouban データベース）
-- 2026-11-05 に claude_narita で実行。実行前は 0 行。ほかの列・テーブルは変更しない。
--
--   Date … 日付
--   Day  … 曜日（文字列）

ALTER TABLE `ShiftArchive`
  ADD COLUMN `Date` date        NOT NULL COMMENT '日付' AFTER `term`,
  ADD COLUMN `Day`  varchar(20) NOT NULL COMMENT '曜日' AFTER `Date`;

-- ※ 同日に、次の文で列名を小文字（date・day）に変更した
-- ALTER TABLE `ShiftArchive` RENAME COLUMN `Date` TO `date`, RENAME COLUMN `Day` TO `day`;
