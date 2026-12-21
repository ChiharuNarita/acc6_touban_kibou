-- 職員が自分のシフト希望の画面で詳細設定（週・月・シフト別の回数の上限と曜日別の NG）を変えた日時を保存する列を Staff テーブルに追加する
-- （Acc6UntenTouban データベース）。2026-12-21 に実行した。既存の行は NULL のまま。ほかの列・行は変更しない。
-- アプリ用アカウントでは実行できない（DDL の権限がない）ので、管理用のアカウントで実行する。
--
--   DetailUserTime … 本人が最後に詳細設定を変えた日時。データベース管理に「ユーザーによって変更されました」と出すのに使う。
--                    本人が変えていない、またはそのあと管理者が詳細設定を変えたときは NULL

ALTER TABLE `Staff`
  ADD COLUMN `DetailUserTime` datetime DEFAULT NULL COMMENT '本人が詳細設定を最後に変えた日時（管理者が変えたら NULL）' AFTER `WeekdayNgTime`;
