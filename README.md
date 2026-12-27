# Fantasia — FF14 快適化プラグイン

日本語の攻略メモ、進行・詠唱通知、詩学装備、風脈、クエスト、移動、挨拶をまとめた非公式Dalamudプラグインです。
**v0.12.0以降はBMRの実行エンジンやライブラリを使用しません。** BMR由来の攻略定義はオフラインの参考データとして保持しています。

## インストール・更新

1. `/xlsettings` → Experimental → Custom Plugin Repositories に次のURLを追加して保存。
   ```
   https://github.com/yachtida/fantasia/releases/latest/download/pluginmaster.json
   ```
2. `/xlplugins` で Fantasia を選んでインストール・更新。
3. `/fantasia` で設定画面。BMRの導入は不要です。重複通知を避けるならBMR側のヒントはOFFにしてください。

## できること

- CFと進行中の日本語攻略。実際のボス認識・撃破・詠唱に連動する独自の軽量版。
- 風脈クエストの現在の目的・次の予定。地図に旗を立てることができます。
- vnavmeshとの任意連携。旗への徒歩・飛行・時短テレポを比較。明示的な最寄りテレポも可能。
- 指定の遅延で挨拶。開始時はムービー後の最初の移動を待ちます。
- コントローラーの入力拡張は外部ソフト側へ。Fantasiaはゲーム入力フック・HID読み取りを使用しません。

## 開発

`FantasiaStandalone/Fantasia.csproj` のみが配布対象です。
旧BMRソースおよび翻訳は `BossMod/Modules/` 等に参考として残していますが、実行時にはコンパイル・リンク・ロードしません。
`tools/duty-guide/generate_catalog.py` が許可されたBSDソースから静的な日本語攻略データを生成します。

[最新リリース](https://github.com/yachtida/fantasia/releases/latest) · [詳しい使用方法](README-Fantasia.md) · [ライセンス](LICENSE)

FF14では外部ツールの利用は認められていません。アカウントへの影響があり得ます。
独立版の自動テストとビルドを行いますが、全ギミックのBMR相当性・FF14実機動作は未確認です。
