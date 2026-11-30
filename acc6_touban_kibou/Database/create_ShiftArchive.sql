-- シフト表を保存するためのテーブル（UntenTouban データベース）
-- 2026-11-05 に claude_narita で作成。まず ID 列だけで作り、列はあとで ALTER TABLE で追加する。
-- 既存のテーブル（Staff・ShiftRequest・Announcements）は変更しない。

CREATE TABLE `ShiftArchive` (
  `ID` int(10) unsigned NOT NULL AUTO_INCREMENT COMMENT 'シフトID',
  PRIMARY KEY (`ID`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci
  COMMENT='シフト';

-- ※ 2026-11-05 には最初 Shift という名前で作り、同日に次の文で ShiftArchive に変更した
-- RENAME TABLE `Shift` TO `ShiftArchive`;
