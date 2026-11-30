-- 運転当番シフト希望調査フォームの提出データを保存するテーブル（UntenTouban データベース）
-- 2026-10-23 作成。claude_narita（テーブル作成権限あり）で実行する。既存の Staff テーブルは変更しない。
--
-- 1 人・1 期につき 1 行（提出単位）。過去の期の行は残し、同じ人が同じ期に再提出したときだけ同じ行を更新する。
-- 値の形はアプリ（acc6_touban_kibou の ShiftRequestStore）側でそろえてから保存する：
--   Name        … Staff.Name と同じ氏名
--   Period      … 運転期「YYYY_N」（例 2026_1）。過去の配分結果ファイル toubanYYYY-N.txt の YYYY と N
--   Pattern     … 「A」（Aシフトのみ）または「A,B」（A,Bシフト）。2026-10-29 までの行は「AB」と書いていた（アプリはどちらも読める）
--   Unavailable … A・B の入れない日を 1 つにまとめたカンマ区切り。各日は「YYYY/M/D」に A（Aシフト不可）か B（Bシフト不可）を付け、
--                 日付順・同じ日は A → B。両方不可の日は A と B を 2 つ並べる（配分アプリ touban_allocation の list.txt としても読める）
--                 例）2026/10/7A,2026/10/8B,2026/10/20A,2026/10/20B
--                 （2026-10-29 までの行は、両方不可の日を末尾なし「2026/10/20」で書いていた。アプリはどちらも読める）
--                 入れない日がない（いつでも入れる）場合は「AllOK」

CREATE TABLE `ShiftRequest` (
  `ID`          int(10) unsigned NOT NULL AUTO_INCREMENT COMMENT 'シフト希望ID',
  `Name`        varchar(255)     NOT NULL COMMENT '氏名（Staff.Name）',
  `Period`      varchar(20)      NOT NULL COMMENT '運転期（YYYY_N、例 2026_1）',
  `Pattern`     varchar(10)      NOT NULL COMMENT '入れるシフト（A: Aシフトのみ / AB: A,Bシフト）',
  `Unavailable` text             NOT NULL COMMENT '入れない日（カンマ区切り。なければ AllOK）',
  `SubmitTime`  datetime         NOT NULL DEFAULT current_timestamp() COMMENT '最初の提出日時',
  `UpdateTime`  datetime         NOT NULL DEFAULT current_timestamp() ON UPDATE current_timestamp() COMMENT '最終更新日時（再提出で更新）',
  PRIMARY KEY (`ID`),
  UNIQUE KEY `UQ_ShiftRequest_Name_Period` (`Name`, `Period`),
  KEY `IX_ShiftRequest_Period` (`Period`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci
  COMMENT='シフト希望（氏名ごと・運転期ごとの提出単位）';
