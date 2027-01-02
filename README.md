# Hamware: Software Development Simulator

かわいいハムスターたちが、実在する技術を使って、毎週発生する仕様変更・問い合わせ・障害などに対応しながらプロダクトを育てる開発現場シミュレーションゲーム。

ハムスター社員2名でスタートし、法人契約の履行で最大5名まで増やせる。毎週の仕事を割り当て、機能の公開後も障害対応・問い合わせ・品質改善を続けられる。業務を任せると、社員の関連スキルが週末に成長する。1ターンは1週間。24週は試験区間で、クリア条件は設けていない。

## 試作版を遊ぶ

Unity 6000.5.10f1 の `Hamware > Open Playable Prototype` から `Assets/Scenes/Hamware.unity` を開いて Play を押す。日本語フォントのある Windows が検証対象。

1. 家計簿アプリ（収支入力・月別グラフ・入力補助）か業務サービス（CSV取込・権限管理・監査ログ）を選ぶ。負債100の実績を狙う場合は、初期負債92の家計簿アプリ「引き継ぎ案件」も選べる。
2. オフィスのハムスター、机、下の名簿からなかまを選び、「今週のおしごと」のバーをドラッグする。数値入力、±1h、「完了まで」「残り全部」も使える。空き時間・進み具合・来週のつかれを比べ、1件ずつ「決定」を押す。「取消」で仮入力を戻し、「外す」か0hを選んで「決定」で残りの予定を外す。あいた時間はおやすみになる。
3. 左下の時計で「1倍」「3倍」「10倍」を選ぶか、「週末まで進む」でスキップする。今週が期限の未公開の要望・契約があるときは「期限の確認へ」で金曜朝に止まる。週末に予定を確定して週報を読む。前提作業が終わると翌週から後続作業を選べる。
4. カンバンの「次のリリース」で機能を追加し、「公開内容を確認」から「今すぐ公開」を押す。日時を選ぶときは「リリースカレンダー」から予約し、予約時刻に内容を確認して公開する。未完了の機能も下書きに残せる。「公開・運用」から1件だけ公開する場合も確認画面を通る。週末に顧客の反応が決まり、次週に復旧や個別回答の仕事が届く。テストで品質を上げ、設計改善で負債を減らし、FAQで同じ話題の問い合わせを減らせる。
5. 「メニュー」で手動保存・読込・やり直し・演出切替ができる。週末は週報を開いた状態で別枠に自動保存する。新規ゲームで次の週を確定すると自動保存は上書きされる。

**障害まで試す手順**　シードを `1972` にして家計簿を開始する。第1週はハム田に収支の登録API、ハム川に収支の入力画面を各40h設定する。第2週に収支入力を公開し、そのまま週を進める。第3週から復旧と問い合わせ対応を試せる。

| 仕様 | 対応Issue |
|---|---|
| [初期条件・依存関係・公開・改善](Assets/Docs/Domains/ProductCatalog.md) | [#19](https://github.com/sakho13/Hamware/issues/19)・[#20](https://github.com/sakho13/Hamware/issues/20) |
| [品質と本番障害](Assets/Docs/Domains/Incidents.md) | [#21](https://github.com/sakho13/Hamware/issues/21) |
| [問い合わせ・FAQ・満足度](Assets/Docs/Domains/Customers.md) | [#22](https://github.com/sakho13/Hamware/issues/22) |
| [保存と復元](Assets/Docs/Domains/GameSave.md)・[継続プレイ検証](Assets/Docs/Domains/CampaignTests.md) | [#23](https://github.com/sakho13/Hamware/issues/23) |
| [実務による基本スキルの成長](Assets/Docs/Domains/Skill.md) | [#24](https://github.com/sakho13/Hamware/issues/24) |
| [候補比較・面談・採用](Assets/Docs/Domains/Recruitment.md) | [#25](https://github.com/sakho13/Hamware/issues/25) |
| [技術構成・習熟・監視](Assets/Docs/Domains/Technology.md) | [#26](https://github.com/sakho13/Hamware/issues/26) |
| [開発工程・会議・顧客の声](Assets/Docs/Domains/DevelopmentProcess.md) | [#30](https://github.com/sakho13/Hamware/issues/30) |
| [AI方針とレビュー](Assets/Docs/Domains/AiPolicy.md) | [#29](https://github.com/sakho13/Hamware/issues/29) |
| [営業・提携契約](Assets/Docs/Domains/Sales.md) | [#28](https://github.com/sakho13/Hamware/issues/28) |
| [見積もり・仕様変更・納期](Assets/Docs/Domains/ChangeRequest.md) | [#27](https://github.com/sakho13/Hamware/issues/27) |

保存形式v24はv1〜v23も読み込める。旧データは確定済みの週報を保ち、再開週からインフラ費用を集計する。v19以前のNode.js + PostgreSQLはEC2同居として扱い、移行途中の工数も引き継ぐ。旧版で発生済みの月別グラフの報告は、選択肢と必要量を維持する。昼休みをまたぐ営業の外出状態も復元する。過去に通過した判断はやり直さず、未決定の報告は同じ時刻に開く。旧版でCSV取込APIにすでに8人時以上使っていた場合は、過去の判断を追加せずに続けられる。v14以前の公開時刻は不明のまま残す。v13は保存時の予定から使った時間を復元する。再開時は保存した時刻で停止し、v12以前は月曜9時から始める。v11から下書きを引き継ぎ、v10以前では空から始める。v11以前に公開した機能の版は不明のまま残す。現在週の上限は10,000、データ本体の上限は32 MiB。ロード時に同じ規則で全履歴を再構成するため、将来の係数・シナリオ変更時は保存版の互換性を確認する。詳細は[画面操作](Assets/Docs/PrototypeUI.md)と[保存仕様](Assets/Docs/Domains/GameSave.md)を参照。

## 3Dオフィスと週の成果

[カンバン #56](https://github.com/sakho13/Hamware/issues/56)　オフィスで「カンバン」を開き、未着手・進行中・完了を見渡せる。件名・機能名で検索し、担当・機能・種別で絞り込む。下のなかまをカードへドラッグするか「担当を選ぶ」から時間を調整し、「決定」で反映。担当者はなかまごとに色が違う顔アイコンと名前で確認できる。前提や承認を待つ作業はカードのボタンから確認できる。

[週内時計 #59](https://github.com/sakho13/Hamware/issues/59)　通常の週は1倍で約2分半。時計を止めてもカメラやハムちゃんのしぐさは動く。

[週内の進捗 #60](https://github.com/sakho13/Hamware/issues/60)　「今週のおしごと」から「おしごと順」を開くと、なかまごとの実行順と使った時間が分かる。実働1時間ごとに進み、停止してこれからの分だけを振り替えられる。月曜に8h働いたら火曜朝に動かせるのは通常32h。成長・疲労・完了効果は週末に一度だけ反映する。

[技術による判断の違い #66](https://github.com/sakho13/Hamware/issues/66)　月別グラフの問題は技術構成で変わる。報告したなかまのDB経験が40h以上なら調査で修正範囲を絞れる。技術的負債が50以上だと関連箇所にも修正が必要になる。公開前にはAIレビューの持ち越しを確認できる。[条件と工数](Assets/Docs/Domains/DevelopmentProcess.md)・[試し方](Assets/Docs/PrototypeUI.md)

[工程ごとの判断 #65](https://github.com/sakho13/Hamware/issues/65)　月別グラフのAPI仕様差、権限チェックの長い関数、収支入力の二重計上、入力補助の日付コピーに対応する。追加作業と範囲縮小などの影響を比べて選び、カンバン・公開候補・ふりかえりで追える。[発生条件と対応](Assets/Docs/Domains/DevelopmentProcess.md)と[試遊手順](Assets/Docs/PrototypeUI.md)を参照。

[開発中の報告 #64](https://github.com/sakho13/Hamware/issues/64)　業務サービスでCSV取込APIに累計8人時使うと、ハムちゃんが文字コードの混在を報告する。「次の判断へ」でも同じ時刻に止まる。UTF-8限定、ライブラリ導入、自動判別の自作から選ぶ。追加作業の担当と時間は自分で決める。[選択ごとの影響](Assets/Docs/Domains/ProductCatalog.md)は週報でも確認できる。

[週のふりかえり #54](https://github.com/sakho13/Hamware/issues/54)　今週の成果・できごと・来週の注意をまとめて確認する。注意を選ぶと翌週の復旧作業、追加要望、契約、なかまの休暇設定に移る。「詳細を見る」で全員の内訳や実績を確認できる。「先週のふりかえり」は閲覧専用。詳しくは[画面操作](Assets/Docs/PrototypeUI.md)を参照。

[リリースカレンダー #61](https://github.com/sakho13/Hamware/issues/61)　次の1件を平日9〜18時の1時間刻みで予約できる。未完了でも予約でき、時計が止まったときに版と対象・完了・承認を再確認する。予約中はオフィス左上から日時の変更や取消もできる。実際の公開日時は週報とリリース履歴に残る。

[本番バージョン #58](https://github.com/sakho13/Hamware/issues/58)　左上のプロダクト名で本番の版を確認できる。初回は v1.0.0。次の公開では機能追加と大きな変更のどちらかを選ぶ。同時に公開した機能は同じ版になり、カンバンやふりかえりからリリースノートを開ける。

[カメラ操作 #52](https://github.com/sakho13/Hamware/issues/52)　オフィス上で右ドラッグして回転、中ドラッグで移動、ホイールか「＋」「−」でズーム。ハムちゃんや机をダブルクリックすると、その子を追いかける。「注目」で選択中の子に寄り、「全景」で視点を戻せる。モニターは各席のハムちゃんを向き、復旧中は上端に赤いランプが付く。

[全景とパネル #51](https://github.com/sakho13/Hamware/issues/51)　新しい週は3Dオフィスの全景から始まる。右上から「今週のおしごと」「公開・運用」「なかま探し」を開ける。左上の本番障害・追加要望・契約の通知から対応先へ移り、「閉じる」で全景に戻る。下の名簿には全員の残り時間を表示する。

- [オフィスの一日](Assets/Docs/PrototypeUI.md#オフィスの一日)（[#62](https://github.com/sakho13/Hamware/issues/62)）　9時に出社し、営業に出ている間は空席になる。名簿で帰社予定を確認できる。12〜13時はひまわりの種をかじったり、机でお昼寝したりする。時計を止めて「注目」で眺められる。
- [オフィスの光と時計](https://github.com/sakho13/Hamware/issues/102)　朝から夕方にかけて窓枠の影が動き、西日が差す。日が暮れると机のライトが灯る。壁掛け時計の針は左下のゲーム内時刻と同じ分を指す。
- ローポリの開発室を斜め上から見渡せる。待機中はコーヒーを飲んだり本を読んだりし、仕事を設定すると机に戻る。歩いているハムスターや机を選ぶと頭上に目印が付き、机が点灯する。復旧は赤いPC、疲労60以上は眠そうな姿勢で識別できる。採用が確定した翌週に手前のフロアが広がり、3人目は左、4人目は右の席に加わる。5人目はさらに手前左に増築する。最大5人まで全員を同時に表示し、社員を選んでも席は切り替わらない。全員の残り時間は常時表示する。「プロフィール」で担当・休養・成長を確認できる。
- 仕事カードでは同じ仕事の他の担当者を含めた週末の進捗と、選択中の社員の翌週疲労を試算する。上限を超えた進捗は持ち越さない。未調査の追加要望は見積幅を使い、隠れた必要量を表示しない。障害や顧客の抽選は予測しない。
- 机の間の端末で公開済み機能の見本を開ける。画面例の金額・グラフ・CSVはサンプル。右側の「公開・運用」で公開や仕様変更の判断を行う。
- 週報で成果と成長、新しい仲間の加入を確認できる。「実績」では[10種類のメダル](Assets/Docs/Domains/PlanningAndReports.md)を初達成週の新しい順に表示する。週の確定で初達成週・根拠・累計公開件数・通知週を記録し、週報の再表示やロードで二重通知しない。累計3機能を公開する「三つ星リリース」、初公開の翌週以降に全員で丸1週休む「お昼寝日和」も狙える。初採用と4人のチーム達成は週を確定したときに記録し、次週から増築した席で働ける。ゲームの終了条件や報酬倍率は追加しない。
- 社員を選ぶと、今週の工数や休みたい気持ちを本人が伝える。「メニュー」の演出は通常・短縮・オフから選べる。短縮では全員が机にとどまり、オフでは動きを止める。

[表示と判定の詳細](Assets/Docs/PrototypeUI.md)　[社員演出 #33](https://github.com/sakho13/Hamware/issues/33)　[週次実績 #31](https://github.com/sakho13/Hamware/issues/31)

## 開発の進め方

1. 1つの機能を1つの Issue にまとめ、実装前に計画と受け入れ条件に合意する。
2. [C#・Unity のコーディング規約](.claude/rules/csharp-unity.md) に沿って実装し、テストと関連仕様を更新する。
3. [開発共通規約](.claude/rules/development-common.md) に沿って検証し、コミット・プッシュして対象 Issue に紐づく PR を作成する。マージは開発者が行う。

コミットの書式・Issue の分類・変更内容に応じたテストの選び方は開発共通規約にまとめている。

## 設計方針

### 自己管理型ドメインオブジェクト

`Employee`や`DevelopmentTask`のような各ドメインオブジェクトは、自分自身の状態を自分で管理する。

- `Employee`は自分の週あたり残り利用可能工数(`AvailableHours`)を持つ。通常業務の工数は`GameSimulation.TryAllocateHours` / `TrySetAllocatedHours`で管理する。採用・営業活動は専用操作で検証し、同じ割当処理を使う。リセットは社員の週末処理内からのみ行う
- `Employee`は自分が保有する基本スキル(`Skill`の集合)も自分で管理する(`AddSkill`)
- `Employee`は疲労(`Fatigue`)を保持し、週末に消費勤務時間から疲労更新と勤務時間のリセットを行う(`CompleteWeek`)
- `DevelopmentTask`は自分の補正後の累積進捗工数(`CompletedProgressHours`)を自分で持つ
- `ProductState`は技術的負債・品質を保持し、週次の完了効果を有効範囲内で反映する

上位クラス(`GameSimulation`)は個々のオブジェクトの内部状態を直接書き換えず、各オブジェクトが提供するメソッド経由でのみ操作する。シミュレーション内部用の工数消費・週末更新・タスク進捗反映は外部へ公開しない。

### Try*パターン

不正な操作は例外ではなくbool戻り値で表現し、失敗時は状態を変更しない。

- `Employee.TryConsumeHours(hours)`（内部用）
- `GameSimulation.TryAllocateHours(employee, task, hours)`
- `GameSimulation.TrySetAllocatedHours(employee, task, hours)`：合計時間の設定。0で当週の割当を削除する

一方、コンストラクタでの不正な初期値(範囲外のスキルレベルなど)は`ArgumentOutOfRangeException`をスローする。

### フォルダ構成

- `Assets/Scripts/Company/` : 社員・組織に関するドメインモデル(`Employee`, `Skill`, `SkillType`)
- `Assets/Scripts/Product/` : プロダクトの状態と負債倍率(`ProductState`, `ProductHealthCalculator`)
- `Assets/Scripts/Simulation/` : シミュレーション進行に関するドメインモデル(`DevelopmentTask`, `WeekProcessor`, `GameSimulation`)
- `Assets/Scripts/UI/` : 別アセンブリ`Hamware.UI`。画面・セッション・シナリオ選択を持ち、`Hamware.Game`の公開APIだけを参照する

`Employee`が`Simulation/`ではなく`Company/`に置かれているのは意図的な構造判断で、「誰が」を表す概念と「何を進めるか」を表す概念を分離している。

## ドメインモデル

### Company

| クラス | 役割 |
|---|---|
| `Employee` | 社員。名前・週あたり利用可能工数・保有スキル・疲労を持つ。職種は固定属性としては持たない。採用時の表示ラベルは候補者側で管理する |
| `Skill` | 基本スキルを表す値オブジェクト。種類(`SkillType`)とレベル(1〜5)を持ち、生成後は不変 |
| `SkillType` | 基本スキルの種類を表すenum(Frontend / Backend / Database / Infrastructure / Testing / Security / Architecture / Planning / Management / Communication / Sales / CustomerSupport) |
| `FatigueCalculator` | 稼働率による疲労増減と疲労による生産性倍率を返す、副作用のない計算クラス |

`Employee.AddSkill`は同一`SkillType`のスキルを上書き更新(upsert)する。同一レベルなら経験値を保ち、明示的なレベル変更ではその種類の経験値をリセットする。

### Simulation

| クラス | 役割 |
|---|---|
| `DevelopmentTask` | 開発タスク。タスク種別・必要進捗工数・スキル補正後の累積進捗工数を持ち、進捗が必要量に達すると完了扱いになる。進捗の単位は時間相当で、実勤務時間とは区別する |
| `TaskType` | タスクの種類。FrontendImplementation / BackendImplementation / Database / Infrastructure / Testing / Security / Architecture / Planning / Management / CustomerSupport / Sales |
| `TaskSkillProfile` / `TaskSkillProfiles` | タスクが参照する基本スキルと重みの不変な定義、および種別ごとの初期対応表 |
| `ProductivityCalculator` | 実勤務工数をスキルと疲労に応じた進捗工数へ変換する、副作用のない計算サービス |
| `TaskProductProfile` / `TaskProductProfiles` | タスク種別ごとの完了効果と、負債による進捗低下の対象を表す不変な定義と対応表 |
| `GameSimulation` | 自身のプロダクトを所有し、社員・タスクの登録、工数割り当て(`TryAllocateHours`)、週送り(`AdvanceWeek`)を管理する入口 |
| `WeekProcessor` | スキル・疲労・開始時の負債で進捗を補正し、新規完了によるプロダクトの変化を合算して反映する |

`GameSimulation.AdvanceWeek()`が内部の`WeekProcessor`と各社員へ処理を委譲し、不変の`WeekResult`を返す。`History`と`LastWeekResult`から確定済み結果を参照できる。週次順序・状態変化の反映時期は[ProductHealth](Assets/Docs/Domains/ProductHealth.md#週次順序)を参照。

### Product

| クラス | 役割 |
|---|---|
| `ProductState` | プロダクト全体の技術的負債と品質を保持し、初期値検証・増減時の上下限制御を行う |
| `ProductHealthCalculator` | 技術的負債から進捗倍率を返す、副作用のない計算クラス |

### 開発プロセス（R15、Issue #30）

新規ゲームで自由進行・Scrum・Waterfallを選ぶ。途中での切替は不可。従来のセーブは自由進行で再開する。Scrumでは計画4h、開発1週、レビュー4hと振り返り2hを繰り返し、未完のままでも試作への声が届く。Waterfallでは設計12hの後、少なくとも1機能を完成させて検証8hに進む。設計時点で受けた追加要望の工数は確定し、その後は変更に手戻りが生じる。

会議・工程作業も勤務時間を使う。進行中の工程を押すと次の条件と公開待ちの機能を確認できる。復旧・サポート・品質改善などは工程外でも進められる。[係数・受付条件・対象外](Assets/Docs/Domains/DevelopmentProcess.md)

### AI方針とレビュー（R14、Issue #29）

「AI方針」で毎週、AIなし・補助・エージェントを選ぶ。週の費用は順に0・2・5、画面とAPIの実装速度は1倍・1.2倍・1.6倍。予算は最大6で毎週1回復する。経験の浅い担当者ほど確認が必要になり、レビューを省くと品質が下がって翌週以降の障害確率も上がる。Testingが得意な社員にレビューを任せるか、実装を優先するかを選べる。数値はゲーム内の設定で、実際のAI利用・課金はない。[係数と反映時期](Assets/Docs/Domains/AiPolicy.md)

### 営業・提携契約（R13、Issue #28）

「営業」で提案に時間を使い、2件から1件を受注する。法人向けと利用者向けの作業を終えて納期までに公開すると、翌週から採用枠が1つ増える。延期・縮小・遅延で公開便益が下がる。縮小して利用者向けの改善を後回しにすると、改善が反映されるまで毎週10%の利用者が離れる。週報で両者の満足度を別々に確認できる。係数・反映時期・対象外は[営業・提携契約](Assets/Docs/Domains/Sales.md)を参照。

### 追加要望に応える（R12、Issue #27）

自由進行では収支入力またはCSV取込を公開した翌週に、1件の仕様変更が届く。例えば第2週に収支入力を公開すると、第3週に「定期入力＋祝日の振替」を依頼される。公開期限は第5週。実装完了の翌週から公開できるので、第4週末までに実装を終える必要がある。

- 見積もりは60±12h相当。任意の要件調査（Planning）が8h相当進むと、週報で必要量が分かる。実装を先に進めてもよい。
- 「公開・運用」の「仕様変更」で2週の延期、または追加部分を外すスコープ削減を選べる。両方とも各1回。縮小は実装進捗が24h相当未満の間に限り、必要量が24h相当減る。
- 公開便益は通常4、縮小時2。延期または遅延でさらに1下がる。法人契約の納期とは独立している。調整箇所と判定時期は[追加要望の仕様](Assets/Docs/Domains/ChangeRequest.md)を参照。

### 技術構成・習熟と実行基盤（R11・[#26](https://github.com/sakho13/Hamware/issues/26)、R31・[#67](https://github.com/sakho13/Hamware/issues/67)）

[構成図と移行計画 #68](https://github.com/sakho13/Hamware/issues/68)　「技術構成」で「構成図を開く」を選び、利用者からDBまでをたどる。第2週からEC2・ECSでMySQLへの変更やRedisの追加・撤去を試せる。稼働中と変更案を見比べ、工数を確認して1件の移行作業にまとめる。費用は #70 で扱う。

[インフラ費用 #70](https://github.com/sakho13/Hamware/issues/70)　「公開・運用」で4週分のインフラ予算と月末見込みを確認し、構成図で月額差と工数を比較できる。ゲーム内の仮想価格を使い、移行完了の翌週から新しい料金を適用する。[料金表](Assets/Docs/Domains/Technology.md)

[API・DBの負荷 #69](https://github.com/sakho13/Hamware/issues/69)　「公開・運用」で応答の状態を確認する。API監視の導入後はCPU・空きメモリ・DB接続・リクエスト・応答時間・エラー率を5分ごとのグラフで確認し、構成図で変更後の見込みと比較できる。ECSのAPI増設、DB増強、クエリ最適化、Redis導入を組み合わせて翌週以降の負荷に備える。

[技術アイコンと習熟表 #55](https://github.com/sakho13/Hamware/issues/55)　「技術構成」と「サービスの状況」では、同じ技術を共通の図記号・名称・役割で表示する。基盤の比較欄から下にスクロールすると、なかまごとに技術別の習熟時間と倍率を見比べられる。

第1週の工数割当前に「技術構成」を開く。画面はすべてReact。初期構成は準備済みで構築0h。アプリと実行基盤の組み合わせを選び、運用の手間と拡張性を比べられる。以下はゲーム内の調整値で、実製品の性能や料金を表すものではない。

| アプリ | 実行基盤 | API・DB開発 | 復旧 | 監視導入 | 構築を含む移行 |
| --- | --- | ---: | ---: | ---: | --- |
| Node.js + PostgreSQL | EC2同居（初期値） | ×1.0 | ×1.0 | 12h | ECSから16h、Firebaseから48h |
| Node.js + PostgreSQL | ALB + ECS Fargate + RDS | ×1.0 | ×1.0 | 12h | EC2から24h、Firebaseから72h |
| Firebase | Firebase専用基盤 | ×1.2 | ×0.8 | 20h | EC2・ECSから32h |

第2週以降は移行作業に実勤務を割り当てる。移行中は元の構成で開発と運用を続け、完了の翌週に切り替える。監視導入後は障害の原因が分かる。技術別の習熟は担当社員の実勤務40hごとに＋5%、上限＋20%。基本スキルとは別に、翌週から対象業務に掛かる。[適用範囲・係数と保存の注意点](Assets/Docs/Domains/Technology.md)を参照。

### 採用（R10、Issue #25）

「なかま探し」で候補3人の初期スキルを比較する。「おはなし」は合計8hで、分担や週をまたぐ計画が可能。面談が終わった翌週以降に、1人の担当者が4hを使って「なかまに誘う」を選ぶ。週末に加入が確定し、翌週から週40h働ける。採用枠は基本2人＋契約履行で1人。面談と採用の時間は開発に使える時間から差し引く。

例として第1週にハム森の面談を8h、第2週に採用を4h設定すると、第3週にチームは3人・120hになる。候補の肩書きで担当業務や成長が制限されることはない。係数と対象外の機能は[採用仕様](Assets/Docs/Domains/Recruitment.md)を参照。

### 実務による成長（R09、Issue #24）

- 週末に実勤務1hにつき1 XPを業務の関連スキルへ重みどおりに配分する。例えばバックエンド開発10hならBackendに7、Databaseに2、Testingに1。疲労や技術的負債が増えても、同じ実勤務で得る経験は変わらない。
- 未習得から順に40、80、120、160、200 XPで次のレベルへ進む。余りは引き継ぎ、Lv5では超過分を破棄する。全業務の生産性に新レベルを使うのは翌週から。社員カードと週報で成長の内訳を確認できる。
- 調整箇所は `SkillGrowth.Threshold` と既存の `TaskSkillProfiles`。詳細は[成長規則](Assets/Docs/Domains/Skill.md)と[保存形式](Assets/Docs/Domains/GameSave.md)を参照。研修、職種別の上限、スキルツリーは対象外。

### 基本スキルによる生産性

`DevelopmentTask`の生成時にはタスク種別が必須となる。

```csharp
var task = new DevelopmentTask("API実装", 40, TaskType.BackendImplementation);
```

基本スキル倍率と疲労倍率を組み合わせて、実勤務工数から進捗工数を計算する。未習得は計算上0として扱い、未習得分の重みを他のスキルへ再配分しない。基本スキル倍率の式と例は[TaskSkillProfile](Assets/Docs/Domains/TaskSkillProfile.md)を参照。`Skill`自体のレベル範囲は1〜5のまま。

- BackendImplementationはBackend 70% / Database 20% / Testing 10%。他の9種は対応する単一スキル100%。詳細は[TaskSkillProfile](Assets/Docs/Domains/TaskSkillProfile.md)を参照。
- 営業はSales 70%、CustomerSupport 20%、Planning 10%。Communicationは現時点では参照しない。
- `AvailableHours` / `AllocatedHours`は実勤務工数を整数で扱い、倍率の影響を受けない。
- `CompletedProgressHours`は補正後の進捗を`decimal`で蓄積し、週をまたいで端数を保持する。`RequiredProgressHours`は基準となる必要進捗工数で、整数のまま。
- スキルは週送り時点の値を参照する。必要進捗を超えた分は破棄し、勤務時間を返却・再配分しない。

### 今週の残業・休暇とつかれ

「今週のおしごと」でなかまを選び、「残業・休暇」を開く。通常は週40h。1人ずつ今週だけ、残業枠を最大8h追加するか、休暇を最大40h確保できる。既に入れたおしごとが新しい上限を超える場合は、先に割当を減らす。来週は全員が通常枠に戻る。

- 30h（通常枠の75%）でつかれは変わらず、40hで＋10。残業枠を増やしても、実際に40hを超えた分だけ1hにつき＋2。48h働くと計＋26。
- 休暇8hなら上限32h。同じ28h働いても、つかれ10なら翌週は通常の8から休暇ありの4に下がる。下限は0。
- 上限は WeeklySchedule.MaxOvertimeHours、負担と回復は FatigueCalculator で調整する。

- 社員は勤務の稼働率に応じて疲労が蓄積・回復し、疲労が高いほど進捗が下がる。基本スキル自体の値は変えない。
- 全タスクの進捗反映後に疲労を更新し、当週の負荷は翌週から効く。無割当の社員も回復する。
- 疲労の値域・増減式・数値例・精度と調整方法は[Fatigue](Assets/Docs/Domains/Fatigue.md)を参照。給与、法定休暇、日次勤怠は扱わない。

### 技術的負債と品質

- プロダクトは負債・品質を継続保持する。機能開発を続けると後続の開発効率が下がり、TestingやArchitectureへ投資すると健全性が改善する。
- 値域・初期値・係数表・計算式・週次順序・対象外は[ProductHealth](Assets/Docs/Domains/ProductHealth.md)を参照。

## テスト

Unity Test Runner で EditMode と PlayMode を実行し、XMLの件数と成否を確認する。`Hamware > Tests` からモードを選ぶと `Library/Hamware-EditMode.xml` または `Library/Hamware-PlayMode.xml` に結果を保存する。

- `Assets/Tests/EditMode/` では基礎計算、週次処理の失敗時の状態保護、依存関係・公開・顧客・復旧・保存を検証する。ドメインの内部操作にはテストアセンブリだけがアクセスできる。
- `CampaignTests` では2シナリオそれぞれで26週の保存・再開、250週の運用、固定した3シードと3方針の24週比較を実施する。比較結果はテスト出力にCSV形式で残る。
- `Assets/Tests/UIEditMode/` はセッションの操作制限や読込失敗時の保持、`Assets/Tests/PlayMode/` は実際のシーンで選択、割当、公開、運用、週報、再開などを検証する。業務サービスでは第3週に手動保存を読み戻し、第12週に自動保存から再開して第26週まで進める。画面テストはUI ToolkitのClickEventを使用する。
- `HAMWARE_CAPTURE_DIR` に出力先を設定すると、PlayModeで画面を画像として保存し、主要な表示領域を確認する。
