-- パトロールシフトの担当者を保存するテーブル（Acc6UntenTouban データベース）
-- 2026-12-17 に claude_narita（テーブル作成権限あり）で実行した。既存のテーブルは変更しない。
--
-- 1 日・1 人につき 1 行。同じ日に何人でも追加できる（同じ人を同じ日に 2 回は追加できない）。
--   Date … パトロールの日付
--   Name … 担当者の氏名（Staff.Name と文字列で対応。ShiftRequest と同じ考え方で、外部キーはない）

CREATE TABLE `PatrolShift` (
  `ID`         int(10) unsigned NOT NULL AUTO_INCREMENT COMMENT 'パトロールシフトID',
  `Date`       date             NOT NULL COMMENT '日付',
  `Name`       varchar(255)     NOT NULL COMMENT '担当者の氏名（Staff.Name）',
  `CreateTime` datetime         NOT NULL DEFAULT current_timestamp() COMMENT '追加した日時',
  `CreatedBy`  varchar(255)     DEFAULT NULL COMMENT '追加した管理者のメールアドレス',
  PRIMARY KEY (`ID`),
  UNIQUE KEY `UQ_PatrolShift_Date_Name` (`Date`, `Name`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci
  COMMENT='パトロールシフト（日付ごとの担当者）';