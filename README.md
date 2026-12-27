# Fantasia — FF14 快適化プラグイン

日本語の事故防止攻略メモ、進行・戦闘中の通知、詩学装備・風脈・クエスト・移動の補助をまとめた非公式Dalamudプラグインです。

## インストール・更新

1. Boss Mod Reborn本体は無効にする。
2. `/xlsettings` → Experimental → Custom Plugin Repositories に次のURLを追加して保存する。

```
https://github.com/yachtida/fantasia/releases/latest/download/pluginmaster.json
```

3. `/xlplugins` で Fantasia を選んでインストール・更新。
4. `/fantasia` で設定画面。

[最新リリース](https://github.com/yachtida/fantasia/releases/latest) · [詳細ガイド・変更履歴](README-Fantasia.md)

## コントローラーの重要事項

クラッシュ報告を受け、v0.10.1以降ではHidSharpによる直接読み取りとネイティブ入力フックを撤去しました。まずコントローラー拡張OFFで通常のXInput操作を確認してください。追加ボタンは外部仮想XInputアプリによるキー入力診断から確認できます。WXHB・生活パレットの直接切替は停止中です。

## マクロ

- `/fantasia` 設定
- `/fantasia moveflag` 地図の旗へ移動（vnavmesh）
- `/fantasia stop` 移動中止

FF14の標準マクロからクロスホットバーに登録できます。

Dalamudの対応APIでのビルドと自動テストを実施していますが、ゲーム内動作は引き続き確認が必要です。FF14の利用規約では外部ツールの使用は認められていません。

[詳細な使用方法](README-Fantasia.md) · [ライセンス](LICENSE)
