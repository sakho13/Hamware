# Employee

Employee は会社に所属する社員を表します。

- 社員は週ごとの通常枠(`WeeklyAvailableHours`)を持つ。契約勤務時間や、疲労が増えない稼働量を意味する値ではない。
- `TryPreviewSchedule`で今週の計画を検証する。`AvailableHours`は`Schedule.Capacity`から`AssignedHours`を引く。変更のたびに残り時間を再計算し、未使用の残業枠を実勤務に含めない。
- 一人の社員を複数のタスクへ割り当てることができる。
- 複数社員を同じタスクへ割り当てることもできる。
- 社員は基本スキル(種類とレベル)を保有できる。詳細は [Skill](./Skill.md) を参照。
- `TryGetSkill(SkillType, out Skill)`で最新の登録済みスキルを取得できる。未習得・未定義種別ならfalse、出力はnullとなる。
- 利用可能工数と消費工数は実際の勤務時間を表し、生産性倍率によって増減しない。未習得スキルを計算上0として扱う処理は生産性計算側が担当する。
- 疲労(`Fatigue`)を`decimal`の0〜100で保持する。初期値は0。コンストラクタ末尾の`initialFatigue`で指定でき、範囲外の初期値は`ArgumentOutOfRangeException`となる。公開setterは持たない。
- `internal CompleteWeek()`で、今週の消費勤務時間から疲労を更新した後、翌週の利用可能工数へ戻す。シミュレーションは共通の`PrepareWeekCompletion`を使い、全タスクと社員の変更を検証してから確定する。
- `TryConsumeHours`はinternalで、シミュレーションの割当処理から呼ぶ。`ResetWeeklyHours`はprivateで、週末の疲労更新後にのみ呼ぶ。外部からの工数消費は`TryAllocateHours`または`TrySetAllocatedHours`、週次進行は`AdvanceWeek`を使う。
- 疲労は基本スキルと独立しており、スキルの種類・レベルを変更しない。増減式と倍率は[Fatigue](./Fatigue.md)を参照。

## 経験値

`GetExperience(type)` は次のレベルへ向けた残量を返す。未習得も対象で、蓄積がなければ0。[成長規則](Skill.md)に従い、週末に勤務記録の合計と消費時間の一致を検証して、スキル・経験値・疲労・工数を一緒に確定する。準備後のスキル変更は検出して古い確定を拒否する。明示的な `AddSkill` は同じレベルなら経験を維持し、別レベルへの変更・新規登録ならその種類の経験を消去する。

## 採用からの加入

[採用](Recruitment.md)の手続きが確定した次の週から、候補の社員IDと初期スキルを持つ通常の社員として参加する。初期の疲労・経験値は0、通常枠は週40h。職種ラベルは候補者にだけ持たせる。
