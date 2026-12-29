# Fantasia 攻略エンジン比較試作 — 2026-12-29

## 前提と結論

ベース：Fantasia v0.12.41.0 `9e784b008b8b42f5537631ce0a6f55c37b66c691`。本番main・リリースは変更しない。
BMRの上流比較ピンは [5fba58d](https://github.com/FFXIV-CombatReborn/BossmodReborn/tree/5fba58d03872988513fbb9e96e6d4f7a9c628daa)。cactbotは [3b179f8](https://github.com/OverlayPlugin/cactbot/tree/3b179f895b994fdd7c40fb3643b0b7dd1778b68d)。

**推奨候補：⑤の排他ルーターに③の非描画BMRコアを補足プロバイダとして接続する。** cactbotが実行可能なIDは従来のcactbot、非対応時にだけ別配布・固定版BMRコア、両方が使用不能なときは現行簡易判定。フルBMRプラグインは必須にしない。BMRの判定コード（内部ソース依存）は再導入するため、完全BMR不使用を絶対条件とする場合には②が候補となるが、今回の未調整IDの結果では自動変換の保守負担が大きい。
これは検証からの設計推奨であり、まだ統合リリースの完成・FF14実機での性能計測を意味しない。

## 比較した方式

| 方式 | 実動証拠 | 主な制約・選択 |
|---|---|---|
| ① 現行 | Aeryの現行tracker＋statics＋mergeを17ケース実行：7 pass、2 generic、4 missing、2 untestable absence、1 no-false-alert、1 unsupported。cactbot対応エリアの実JS（騎神EX・Underkeep）回帰成功 | Aeryで線・拘束・外周の重要判定が欠落。維持は基準として必要だが単独採用は不足。 |
| ② BMR→cactbot互換JS | 指定上流ソースの有効化24コンポーネントから19件生成、Aery 33観点中31通過、Jint worker/manifest検証と既存cactbot回帰成功、本体実参照ビルド成功 | gas.cast/MapEffectは未対応。未調整holdout: ダスクヴィジル5/26、グブラ9/21（合算14/47=29.8%）のコンポーネント単位生成。完全な意味変換ではない。保守を減らす目的に不利。 |
| ③ C#非描画BMR | 上流指定SHAフルビルドと公式近接DLL、リソース削減DLLの実WorldState/Managerによる合成35スナップショットの期待出力が一致。小型C# sliceは特定3状態コンポーネント8ケース | 実BMRコードの再利用が可能。フルILのままリソースを減らした版は独立した完全最小コアではなくRebornMaterial等を参照し、Aeryに限定した資源除去試験。地図資源が必要な他ID、未観測MapEffectなど、実機イベント橋、ロード/アンロード、描画や自動操作の不使用を検証する必要。 |
| ④ 外部BMR IPC | 正確なmain API型に基づくread-onlyアダプタを実Fantasia HUD入口で模擬試験、本体Releaseビルド成功。35フレームの実BMR合成出力一致、契約41チェック | **現行公式安定版7.5.8.39にはGetPlayerHints/GetGlobalHints等の必要IPCがない**。GitHub tagと配布DLLの照合。main pinでは定義あり。標準インストールでの利用不可。 |
| ⑤ cactbot/BMR排他併用 | 108チェック、実cactbotの日本語・① fallback・実BMR合成出力35フレーム→模擬IPC→実Fantasia HUD描画命令、重複防止・接続故障・リセット確認。追加で指定SHA資源除去BMRとJintを同一.NETプロセスで実動させ1065→448→1065の切り替え、詠唱/線消失、core step回数を確認 | 外部安定BMR IPCに限ると現時点では利用不可。③非描画コアをproviderに差し替え、別プロセスなしの合成再生切替には成功。実ゲームイベント橋・資源/依存分離は未完成。 |

「35一致」は35回すべてのゲームプレイ要件合格ではない。原注記の通り、合成入力にMapEffectがない場合はグヤスクトゥスの外周警告が残ることも再現した。実DLLの挙動一致と、現在のゲーム観測での完全連携は別問題。

## 日本語と逆変換

上流BMRからRoslynで人向け `hints.Add` の直接固定文字列を調査：870種類（1,197箇所）。上流jaは1808エントリ全てキーと同値。従来のFantasia内辞書・翻訳器で863/870（99.2%）を再利用可能。明示差分7件を追加した試作で870/870。これは**固定文字列のみ**であり、別に260の補間形式（305箇所）、134分岐形式（142箇所）、38その他形式（116箇所）がある。名前・数・タイミングを壊さないテンプレートと未翻訳原文fallbackが必要。Aeryの線、対象者名付き拘束などは原文から日本語へ変換試験済み。
cactbot→C#試作では実TSから騎神EX 11/25、禁忌都市マハ17/31のイベントルールを安全に変換。タイムラインは別途7・6件除外。任意JS/getCombatantsや複雑な状態・タイムラインを完全移植できていない。cactbotをBMRに全面置き換える根拠にはならない。
 
## 性能/配布サイズ（合成再生による参考値）

以下は独立Linux .NETプロセス、Release、暖機500+反復10,000フレームの**別処理範囲**であり、ROG Allyやゲームの増分RAM/FPS測定ではない。共有環境の実行負荷や初期化時間は変動し、プロセスRSSには.NET・関連DLL・テストハーネスを含む。外部BMR模擬IPCの時間にBMR本体の解析負荷は含まない。

| 試作 | 反復時間 | RSS/成果物 |
|---|---|---|
| ① Aery現行 | 平均51µs/frame（tracker＋空statics＋merge） | RSS51.2MiB |
| 現行JS対応zone448 | 平均2.17ms/frame（実host snapshot/tick/drain） | RSS99.6MiB、初期化27.0s。その前の別smokeは4.94s、84MiB。 |
| ② Aery JS | 実worker往復平均0.714ms、p50 0.095ms、p95 2.739ms | peak98.6MiB、Aery bundle ZIP134,399B |
| ③ 指定SHAフル | 10k 890ms、p95 64.7µs | RSS150.1MiB、DLL114.9MB |
| ③ 指定SHAリソース削減 | 10k 793ms、p95 54.1µs | RSS147.2MiB、DLL25.43MB、host payload ZIP7.57MB。Aery限定資源削減。 |
| ③ 小型slice | p95 0.371µs（限定Nidhogg componentのみ） | RSS37.7MiB、DLL27,648B、汎用コアではない |
| ④ IPC adapter＋HUD | p50 6.15µs、p95 20.31µs | peak52.7MiB、Fantasia.dll追加32KiB。BMR本体は別。 |
| ⑤ routing＋HUD | BMR模擬p50 2.865µs、p95 6.46µs、既生成JS p50 2.694µs、p95 4.537µs | routingのコストのみ。追加同一プロセス試作RSS：Aery102.1MB→騎神167.6MB（単一プロセスの合成データ）。両エンジンの読み込み後、排他実行だけでは常駐メモリが自動的に半減しない。 |

公式BMR DLL 114.78MBのうち埋込資源89.45MB（ObstacleMaps62.83MB、Fonts25.25MBなど）。資源削減は配布容量には効くが、同じプロセスのRSS減少ははるかに小さい。ゲーム実行時RSS増分をこの数字から推定してはいけない。
現行Fantasia v0.12.41.0 latest.zip 1,798,095B、任意cactbot-runtime.zip 66,876,996B。旧v0.11.2.0 latest.zip 20,103,134B→独立v0.12.0.0 145,058B。
公式BMR安定版7.5.8.39 ZIP23,283,140B、展開122,343,933B。

## 次の開発ゲート

1. 現行のcactbotエンジンと日本語を維持。実コア利用は非対応IDだけ。BMRの元プラグイン起動や戦闘操作は禁止。
2. 実コアの同じ読み取りAPIをprovider境界に接続。描画/UI資源と必要な地図資源の区別をテストし、ピン・検証済みハッシュ・復旧を設計。
3. 未観測のMapEffectなど読取イベントの対応を測る。欠落を推測で埋めない。本物のクライアントのログ/リプレイでランダ・グヤ・ニーズの再現、条件付きでゲーム実機テスト。
4. 日本語固定辞書＋補間パターンのカバレッジをCIで監視。未知文は英語表示し誤訳を作らない。
5. 片方だけの初期化/連続zone切替時の実機FPS、使用メモリ、CPU、ログ欠落、JIT/GCを測定。実機の性能が許容範囲に収まらなければ採用しない。

## 再現

各パッチは上記ベースSHAに独立で適用する（**全部を同時適用しない**）。試作用のため動作エリア限定。
- `01-baseline.patch`: 基準試験プロジェクト。Aeryは `dotnet run --project tools/architecture-baseline -c Release`。既存JS smokeは、v0.12.41.0の検証済み別配布ZIPからmanifest.json・448.js・1266.jsを取り出して既存手順通りに実行。
- `02-js.patch`: JS生成・Jint bridgeの試作。実験README参照。
- `03-core-source.zip`: 実BMRヘッドレス実験のソース/再現手順（upstream・ライブラリ・ゲーム配布物は含めない）。
- `04-ipc.patch`: フル外部BMR読み取りIPC試作（安定版未対応）。
- `05-dual.patch`: 排他併用候補。
- `06-localization.patch`: 日本語化と逆変換試作。

出典：各試作の元README、指定SHAでの上流ソース、Fantasia実配布manifest、BMR公式配布manifest/tag照合。実機未検証。
