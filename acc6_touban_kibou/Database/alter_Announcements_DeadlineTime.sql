-- 提出締切に時刻も持たせる（UntenTouban データベース）。2026-11-18 に claude_narita で実行。
-- date → datetime の変更なので、今までの行の締切はその日の 0:00:00 になる（今までの「締切日の 0:00 で受付終了」と同じ意味）。
-- 日時は日本時間で入れる。

ALTER TABLE `Announcements`
  MODIFY COLUMN `Deadline` datetime DEFAULT NULL COMMENT '提出締切（日本時間。この日時以降は提出・修正できない）';
