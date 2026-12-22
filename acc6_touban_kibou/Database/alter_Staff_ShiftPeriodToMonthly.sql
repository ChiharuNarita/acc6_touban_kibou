-- シフト別の上限を「期全体」から「月あたり」に戻したので、列の名前と説明を合わせる（Acc6UntenTouban データベース）。2026-12-22 に実行した。
-- 作成時点で値の入っている行は 0 件。値が入っていれば、そのまま「毎月、昼 1 回・深夜 2 回まで」の意味になる。ほかの列・行は変更しない。
-- alter_Staff_ShiftPeriodMax.sql を実行したあとに、管理用のアカウントで実行する。
--
--   ShiftMonthlyMax … シフトの記号（A＝昼、B＝準夜、C＝深夜）に、月（暦の月）あたりの上限の回数（1～31）を付けたもののカンマ区切り。
--                     上限のないシフトは書かず、1 つもなければ NULL。例）「A1,C2」＝毎月、昼は 1 回まで、深夜は 2 回まで

ALTER TABLE `Staff`
  CHANGE COLUMN `ShiftPeriodMax` `ShiftMonthlyMax` varchar(50) DEFAULT NULL COMMENT 'シフト別の月あたりの上限（例 A1,C2。上限なしは NULL）';
