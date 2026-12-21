-- シフト別の上限を「月ごと」から「期全体」に変えたので、列の名前と説明を合わせる（Acc6UntenTouban データベース）。2026-12-21 に実行した。
-- 登録済みの値（例 A1,C2）はそのまま残り、「期全体で昼 1 回・深夜 2 回まで」の意味になる。ほかの列・行は変更しない。
-- alter_Staff_ShiftMonthlyMax.sql を実行したあとに、管理用のアカウントで実行する。
--
--   ShiftPeriodMax … シフトの記号（A＝昼、B＝準夜、C＝深夜）に、1 つの運転期を通した上限の回数（1～31）を付けたもののカンマ区切り。
--                    上限のないシフトは書かず、1 つもなければ NULL。例）「A1,C2」＝期全体で昼は 1 回まで、深夜は 2 回まで

ALTER TABLE `Staff`
  CHANGE COLUMN `ShiftMonthlyMax` `ShiftPeriodMax` varchar(50) DEFAULT NULL COMMENT 'シフト別の期全体の上限（例 A1,C2。上限なしは NULL）';
