-- 職員の「表示名」の列を追加する（Acc6UntenTouban データベース）。2026-12-22 に実行した。
-- 既存の行は NULL（表示名なし）で入る。ほかの列・行は変更しない。管理用のアカウントで実行する。
--
--   DisplayName … 氏名（Name）とは別の表示用の名前。任意で、データベース管理の編集モーダルで入力する。空欄は NULL。

ALTER TABLE `Staff`
  ADD COLUMN `DisplayName` varchar(255) DEFAULT NULL COMMENT '表示名（任意。なしは NULL）' AFTER `Name`;
