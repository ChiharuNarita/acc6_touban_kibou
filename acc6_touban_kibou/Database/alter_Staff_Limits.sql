-- データベース管理の「詳細設定」（週・月の回数の上限）と、配分対象外の免除理由を保存する列を Staff テーブルに追加する
-- （Acc6UntenTouban データベース）。2026-12-17 に claude_narita で実行した。既存の行は NULL（上限なし・理由なし）のまま。ほかの列・行は変更しない。
--
--   WeeklyMax     … 週何回まで（1～7）。上限なしは NULL
--   MonthlyMax    … 月何回まで（1～31）。上限なしは NULL
--   ExcludeReason … 配分対象外（Exclude = 1）の免除理由。任意。対象のとき・空欄のときは NULL

ALTER TABLE `Staff`
  ADD COLUMN `WeeklyMax`     tinyint(3) unsigned DEFAULT NULL COMMENT '週何回まで（上限なしは NULL）' AFTER `PersonalCondition`,
  ADD COLUMN `MonthlyMax`    tinyint(3) unsigned DEFAULT NULL COMMENT '月何回まで（上限なしは NULL）' AFTER `WeeklyMax`,
  ADD COLUMN `ExcludeReason` varchar(255) DEFAULT NULL COMMENT '配分対象外の免除理由（任意）' AFTER `Exclude`;