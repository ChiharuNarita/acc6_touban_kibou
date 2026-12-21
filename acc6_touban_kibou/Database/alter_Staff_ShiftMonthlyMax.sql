-- データベース管理の「詳細設定」のシフト別の月の上限（例：昼は月 1 回まで、深夜は月 2 回まで）を保存する列を Staff テーブルに追加する
-- （Acc6UntenTouban データベース）。2026-12-21 に実行した。既存の行は NULL（上限なし）のまま。ほかの列・行は変更しない。
-- アプリ用アカウントでは実行できない（DDL の権限がない）ので、管理用のアカウントで実行する。
--
--   ShiftMonthlyMax … シフトの記号（A＝昼、B＝準夜、C＝深夜）に月の上限の回数（1～31）を付けたもののカンマ区切り。上限のないシフトは書かない
--                     例）「A1,C2」＝昼は月 1 回まで、深夜は月 2 回まで

ALTER TABLE `Staff`
  ADD COLUMN `ShiftMonthlyMax` varchar(50) DEFAULT NULL COMMENT 'シフト別の月の上限（例 A1,C2。上限なしは NULL）' AFTER `MonthlyMax`;
