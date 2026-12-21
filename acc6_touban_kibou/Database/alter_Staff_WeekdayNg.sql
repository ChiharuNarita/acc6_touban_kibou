-- データベース管理の「詳細設定」の曜日別の登録（毎週決まって入れない曜日とシフト）を保存する列を Staff テーブルに追加する
-- （Acc6UntenTouban データベース）。2026-12-17 に claude_narita で実行した。既存の行は NULL（登録なし）のまま。ほかの列・行は変更しない。
--
--   WeekdayNg … 曜日 1 文字に、その曜日に入れないシフトの記号（A＝昼、B＝準夜、C＝深夜）を付けたもののカンマ区切り。月曜から順に並べる
--               曜日のほかに、平＝平日（土日祝以外）、休＝土日祝 も使う（列の形は同じ）
--               例）「土C」＝土曜の深夜は入れない、「水AB,日ABC」＝水曜の昼・準夜と、日曜の終日は入れない

ALTER TABLE `Staff`
  ADD COLUMN `WeekdayNg` varchar(255) DEFAULT NULL COMMENT '曜日別の入れないシフト（例 土C,日ABC）' AFTER `MonthlyMax`;