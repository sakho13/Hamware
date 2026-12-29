# 採用（R10、Issue #25）

ゲーム開始時に両シナリオ共通で候補3人を生成する。基本の採用枠は2人。[契約](Sales.md)の公開翌週から1人分が追加される。候補の入れ替え、給与・会計、退職・解雇、会社設備は対象外。

| 候補ID | 名前 | 表示 | Lv3〜4 | Lv2〜3 | Lv1〜2 |
| --- | --- | --- | --- | --- | --- |
| engineer | ハム森 | Engineer | Frontend | Backend | Testing |
| pm | ハム島 | PM | Planning | Management | Architecture |
| cs | ハム野 | CS | CustomerSupport | Testing | Communication |

`GameSimulation.InitializeRecruitment` がシードと固定値 `0x52454352` の排他的論理和から専用の `WeekRandom` を作り、表の上から順に左のスキルから1回ずつ、計9回抽選する。障害や顧客の抽選状態は進めない。候補IDは業務の発生元。社員・面談・手続きのIDは既存の `CampaignId` に種別3・4・5と候補番号を渡す。開発タスクの採番には影響しない。

## 勤務と加入のタイミング

1. `TrySetInterviewHours` で担当者ごとに今週の残りの予定を設定する。0で未消費の分だけ取消。確定済みの時間と全員の割当を合わせて8hを超えないこと、他の業務を含め残り時間が足りることを確認する。8hに達した週の確定で面談が完了する。
2. 翌週以降に `TryHire` で1人の担当者から4hと採用枠1人分を確保する。同じ候補への重複、枠や時間の不足、面談未完了は拒否する。最後の枠を使う週にほかの面談予定があれば、先に取り消す。準備の最初の1hが終わる前の `TryCancelHire` で担当者の時間と枠を戻せる。
3. 当週の進捗、疲労、経験値、抽選と週報の検証が成功した場合だけ手続きと加入を確定する。週報の勤務者一覧は加入前の社員に限る。新入社員は次の計画から週40h、疲労0、経験値0で働ける。採用時のスキルを初期値に使い、以降は通常の社員と同じ規則で担当・成長できる。

面談・採用手続きは `TaskPurpose.Interview` と `Hiring` の固定時間業務。開発一覧からは分離し、通常の割当・勤務記録・週末確定・週報を共用する。実勤務1hで1h進み、スキル・疲労・負債で所要時間は変わらない。品質と負債への影響はない。実勤務は疲労の対象で、R09の成長が有効ならManagementに経験値が入る。

## 調整と保存

採用枠は `GameSimulation.HiringCapacity`、工数は `RecruitmentCandidate.InterviewHours`・`HiringHours`・`WeeklyHours`、候補と分布は `InitializeRecruitment` で調整する。変更時には[保存仕様](GameSave.md)に沿って、旧版の操作記録を再現できるか確認する。
