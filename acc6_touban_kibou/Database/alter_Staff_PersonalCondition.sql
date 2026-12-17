-- データベース管理の「個人条件」を保存する列を Staff テーブルに追加する（Acc6UntenTouban データベース）
-- 既存の行は NULL（条件なし）のまま。ほかの列・行は変更しない。
--
--   PersonalCondition … 個人条件。「シニア」「休日なし」のうち当てはまるものを「, 」区切りで入れる
--                       （例「シニア」「休日なし」「シニア, 休日なし」）。どちらもなければ NULL
-- 列名に CONDITION（MariaDB の予約語）を使わないよう PersonalCondition にする。

ALTER TABLE `Staff`
  ADD COLUMN `PersonalCondition` varchar(255) DEFAULT NULL COMMENT '個人条件（シニア / 休日なし。「, 」区切り）' AFTER `Role`;
