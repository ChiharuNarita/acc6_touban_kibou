-- 曜日別の条件（WeekdayNg）を最後に変えた日時の列を Staff テーブルに追加する（Acc6UntenTouban データベース）。2026-12-21 に claude_narita で実行した。
-- シフト希望の提出（ShiftRequest.UpdateTime）より後に条件が変わっていたら、カレンダーを開いたときに条件の日をグレーにするのに使う。
-- 列を追加したあと、すでに条件を登録してある職員の行には実行した日時を入れる（提出済みの人にも一度反映するため）。ほかの列は変更しない。

ALTER TABLE `Staff`
  ADD COLUMN `WeekdayNgTime` datetime DEFAULT NULL COMMENT '曜日別の条件を最後に変えた日時' AFTER `WeekdayNg`;

UPDATE `Staff` SET `WeekdayNgTime` = NOW() WHERE `WeekdayNg` IS NOT NULL;