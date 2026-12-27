---
paths:
  - "Assets/Scripts/**/*.cs"
  - "Assets/Editor/**/*.cs"
  - "Assets/Tests/**/*.cs"
  - "Assets/**/*.asmdef"
  - "Assets/**/*.uss"
  - "Assets/**/*.uxml"
---

# C#・Unity のコーディング規約

## どこに実装するか

| 変更内容 | 配置先 | 責務 |
| --- | --- | --- |
| なかまの能力・工数・つかれ | [Company](../../Assets/Scripts/Company) | `Employee` が自分の状態と制約を管理する |
| プロダクトの品質・技術的負債・顧客 | [Product](../../Assets/Scripts/Product) | 状態と計算規則を管理する |
| 割当・週送り・保存と復元 | [Simulation](../../Assets/Scripts/Simulation) | `GameSimulation` が各オブジェクトの操作を組み合わせる |
| 画面操作・表示・演出 | [UI](../../Assets/Scripts/UI) | `PrototypeSession` が画面の進行を管理し、`HamwareUI` が入力と描画を担う |
| エディタ専用の作業 | [Editor](../../Assets/Editor) | シーンのセットアップなどを扱う |

- [Hamware.Game](../../Assets/Scripts/Hamware.Game.asmdef) は純粋な C# で保つ。`UnityEngine`、`UnityEditor`、UI への参照を追加しない。
- [Hamware.UI](../../Assets/Scripts/UI/Hamware.UI.asmdef) はゲームの公開 API を呼ぶ。UI が工数や進捗を直接書き換えたり、倍率や上限を独自に計算したりしない。
- たとえば工数を変更するときは、仮入力の表示には [WorkForecast](../../Assets/Scripts/Simulation/WorkForecast.cs) を使い、決定時に `TrySetAllocatedHours` で再検証する。取消時は仮入力だけを破棄する。

## 名前と書き方

- [EditorConfig](../../.editorconfig) に合わせ、インデントは空白4つ。型・メソッド・制御文のブロックは開始波括弧を次の行に置く。変更範囲外の一括整形は避ける。
- 型・メソッド・プロパティ・定数は PascalCase、引数・ローカル変数は camelCase、非公開のインスタンスフィールドは `_camelCase`。インターフェースは `I` で始める。
- ファイル名は主な型に合わせる。大きな画面を `partial` で分ける場合は `HamwareUI.Schedule.cs` のように機能名を添える。
- 単位と意味を名前で区別する。例として、残りの勤務時間は `AvailableHours`、補正後の累積進捗は `CompletedProgressHours`。計算途中の丸めで結果を変えない。
- 公開 API の制約・単位・副作用は日本語の XML コメントで補う。処理順や互換性に理由があれば該当箇所に残す。

## 状態と再現性

- 状態を変更できる範囲を絞る。更新は所有者のメソッドに集約し、呼び出し元に変更可能な内部コレクションを渡さない。
- プレイヤーの操作で起こり得る失敗は `Try...` で扱う。`false` を返すときは、既存の割当や残り時間を含めて状態を変えない。コンストラクタの不正な引数は対応する引数例外で拒否する。
- 予測と確定で同じ計算規則を使う。予測、画面の再描画、演出でゲーム進行用の乱数を消費しない。
- 係数・抽選順・週次処理・保存項目を変えるときは、同じシードと操作での再現性と、旧セーブの確定週を復元できるかを調べる。必要な移行処理とテストを加え、[保存仕様](../../Assets/Docs/Domains/GameSave.md) に対象バージョンと再開後の挙動を記す。

## Unity の変更

- アセットやフォルダの追加・移動・削除は対応する `.meta` と一緒に行う。移動時は GUID を維持する。シーンや ProjectSettings に意図しない差分がないか確認する。
- イベントの登録と解除を対にし、パネルを開き直しても入力が重複しないようにする。UI Toolkit の要素名や USS クラスを変える場合はスタイルとテストの参照も検索する。
- 日常の操作は「おしごと」「なかま」「つかれ」のようにやさしく書く。「API」「技術的負債」「レビュー」など開発現場の用語は意味を保つ。画面の呼び方だけを理由にドメインの識別子を変更しない。

## テストの書き方

- NUnit のテスト名は `対象_条件_期待結果` を基本とする。[EmployeeTests](../../Assets/Tests/EditMode/EmployeeTests.cs) のように、成功・境界値・失敗時の状態を検証する。
- 例として、割当済みの時間を上限超過の値に変更した場合は、戻り値、変更前の割当、残り時間の3点を確認する。
- 不具合修正では再現条件をテストに残す。乱数が関わる場合はシードを固定し、保存テストにはテスト専用の保存先を使う。実行手順は[開発共通規約](development-common.md)を参照する。
