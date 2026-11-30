-- データベース管理の「シフトに含めない」チェックを保存する列を Staff テーブルに追加する（UntenTouban データベース）
-- 2026-10-30 に claude_narita で実行。既存の行は 0（含める）のまま。ほかの列・行は変更しない。
--
-- 長期出張などで、Staff から削除はしないがシフト配分には含めない職員を 1 にする。
-- 期には関係なく、管理者がチェックを外すまで 1 のまま。
--   Exclude … 0 = シフトに含める / 1 = シフトに含めない

ALTER TABLE `Staff`
  ADD COLUMN `Exclude` tinyint(1) NOT NULL DEFAULT 0 COMMENT 'シフト配分に含めない（1）／含める（0）';
