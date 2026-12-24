-- 個人条件（Staff.PersonalCondition）の「休日なし」を「土日なし, 祝日なし」に書き換える（2026-12-22）
--   個人条件の「休日なし」（土日祝は入らない）を、「土日なし」（土曜・日曜）と「祝日なし」（祝日。振替休日・国民の休日を含む）に分けた。
--   アプリは書き換える前の「休日なし」も両方として読むので、書き換えなくても動きは同じ（名簿管理の表の表示だけが古い書き方になる）。
--   列の形は変えない（データの書き換えだけ）。

UPDATE `Staff`
   SET `PersonalCondition` = REPLACE(`PersonalCondition`, '休日なし', '土日なし, 祝日なし')
 WHERE `PersonalCondition` LIKE '%休日なし%';

-- 曜日別（Staff.WeekdayNg）の「休」は、土日祝から土日（土曜・日曜）に変えた。土日以外の祝日は「祝」で指定する。
-- 今まで「休」を使っていた人（2026-12-22 時点で ID 10 だけ）は、同じ動きになるよう、同じシフトで「祝」を足す。
UPDATE `Staff`
   SET `WeekdayNg` = '平C,休C,祝C,土AB,日AB'
 WHERE `ID` = 10 AND `WeekdayNg` = '平C,休C,土AB,日AB';
