using System.Collections.Generic;
using System.Text.RegularExpressions;
using Game.Simulation.Core;

namespace Game.Simulation.Unity
{
    internal static class ObservatoryText
    {
        private static readonly Regex Auth = new Regex(@"(?i)\bBearer\s+[^\s""\\,}]+", RegexOptions.CultureInvariant);
        internal static string Redact(string value, string secret)
        {
            if (value == null) return null;
            if (!string.IsNullOrEmpty(secret)) value = value.Replace(secret, "[redacted]");
            return Auth.Replace(value, "Bearer [redacted]");
        }

        internal static string Action(AgentActionType action) => action switch
        {
            AgentActionType.Idle => "대기", AgentActionType.Explore => "탐색", AgentActionType.SeekFood => "식량 찾기",
            AgentActionType.Eat or AgentActionType.EatFromInventory => "먹기", AgentActionType.SeekRest => "휴식처로 이동",
            AgentActionType.Rest => "휴식", AgentActionType.Flee => "회피", AgentActionType.GatherFood => "식량 채집",
            AgentActionType.SeekFuel => "연료 찾기", AgentActionType.GatherFuel => "연료 채집",
            AgentActionType.ApproachPeer => "주민에게 접근", AgentActionType.Trade => "거래", _ => action.ToString()
        };

        internal static string Outcome(CognitiveOutcome value) => value switch
        {
            CognitiveOutcome.NotObserved => "결과 관측 없음", CognitiveOutcome.Progress => "진행",
            CognitiveOutcome.Success => "성공", CognitiveOutcome.Partial => "일부 성공", CognitiveOutcome.Failed => "실패",
            CognitiveOutcome.Refused => "거절", CognitiveOutcome.Interrupted => "중단", CognitiveOutcome.Blocked => "이동 막힘",
            CognitiveOutcome.Waiting => "재시도 대기", _ => value.ToString()
        };

        internal static string Goal(CognitiveGoalKind kind) => kind switch
        {
            CognitiveGoalKind.None => "없음", CognitiveGoalKind.Safety => "안전",
            CognitiveGoalKind.Food => "식량", CognitiveGoalKind.Fuel => "연료",
            CognitiveGoalKind.Rest => "휴식", CognitiveGoalKind.Exchange => "교환",
            CognitiveGoalKind.Explore => "탐색", _ => kind.ToString()
        };

        internal static string Stage(string stage) => stage switch
        {
            "Trigger" => "트리거", "Queued" => "대기열 등록", "Sent" => "요청", "Completed" => "응답",
            "RequestBody" => "요청 본문", "Validated" => "형식 검증 통과", "Invalid" => "형식 또는 응답 오류",
            "Applied" => "제안 적용", "Rejected" => "제안 거절", "Suppressed" => "요청 생략",
            "Expired" => "만료", "Timeout" => "시간 초과", "Error" => "통신 오류",
            "NoChange" => "변경 없음", "Canceled" => "취소", _ => stage
        };

        internal static string Rejection(string reason) => reason switch
        {
            "EvidenceMismatch" => "후보와 근거 번호 불일치", "UnknownOption" => "실제 후보 범위 밖",
            "PriorEpoch" => "이전 세션 요청", "ContextMismatch" => "인지 입력이 현재 월드와 불일치",
            "Superseded" => "이미 처리한 요청보다 오래됨", "AlreadyPending" => "적용 대기 중인 제안 있음",
            "FutureRequest" => "현재 틱보다 이후의 요청", "ResidentMissing" => "주민을 찾을 수 없음",
            "NotAssisted" => "보조 모드가 아님", "ApplyQueueFull" => "적용 대기열 한도",
            "Expired" => "유효 시간 초과", "GoalChanged" => "목표 변경", "SafetyChanged" => "지각 안전 저하",
            "PackFull" => "가방 공간 부족", "OutOfReach" => "대상과 상호작용 불가",
            "MissingEvidence" => "현재 기억에 근거 없음", "ContradictoryEvidence" => "현재 근거와 불일치",
            _ => reason
        };

        internal static IEnumerable<string> Details(CognitiveTrace record)
        {
            yield return $"판단 ID {record.Id} · 의도 {Action(record.Decision.Action)}/{record.Decision.TargetEntityId} ({record.Decision.Reason})";
            yield return $"실행 {Action(record.Executed)} · 결과 {Outcome(record.Outcome)}";
            if (record.MovementEvidence != null) yield return $"이동 근거 · {Movement(record.MovementEvidence)}";
            yield return $"목표 {Goal(record.GoalBefore.Kind)}/{record.GoalBefore.Target} → {Goal(record.GoalAfter.Kind)}/{record.GoalAfter.Target}";
            yield return record.Forecast == CognitiveExpectation.NotImplemented ? "예상 기능 미구현" :
                $"예상 {record.Forecast} · 수량 {record.ExpectedAmount} → 실제 {record.ActualAmount}";
            yield return $"허기 {record.NeedBefore.Hunger:P1} → {record.NeedAfter.Hunger:P1} · 피로 {record.NeedBefore.Fatigue:P1} → {record.NeedAfter.Fatigue:P1}";
            yield return $"가방 식량 {record.InventoryBefore.Food} → {record.InventoryAfter.Food} · 연료 {record.InventoryBefore.Fuel} → {record.InventoryAfter.Fuel}";
            if (record.AfterBelief.HasValue)
                yield return $"믿음 {record.BeforeBelief?.ToString() ?? "초기 추정 0.75"} → {record.AfterBelief}";
            if (record.HelpRequestId != 0) yield return $"도움 요청 #{record.HelpRequestId} · 대상 {record.HelpPeer}";
            if (record.TradeEventId != 0) yield return $"거래 #{record.TradeEventId} · {record.TradeReason}";
            foreach (var evt in record.SocialEvents) yield return $"사회 사건 {evt.Kind} #{evt.Id} · 주민 {evt.Peer} · {Outcome(evt.Outcome)}";
            foreach (var entry in record.Memory)
                yield return $"{(entry.LastObservedTick == record.Tick ? "관측" : "기억")} {entry.Kind}/{entry.EntityId}@{entry.LastObservedTick} · 값 {entry.LastKnownValue:F2} · 신뢰 {entry.Confidence:F2}";
            foreach (var score in record.Alternatives)
                yield return $"{ScoreStage(score.Stage)} {Action(score.Action)}/{score.Target} · {(score.Score.HasValue ? score.Score.Value.ToString("F3") : "점수 없음")} · Δ{score.Adjustment:F3} · 근거 t{score.EvidenceTick} / {score.Reference}";
            if (record.ScoresOmitted > 0) yield return $"기록 한도에 걸린 평가 {record.ScoresOmitted}건";
        }

        private static string ScoreStage(string stage) => stage switch
        {
            "Last observed offer" => "마지막으로 본 교환 제안",
            "Route deferred after failed recovery" => "복구 실패로 경로 보류",
            "Target evaluation" => "대상 평가", "Action arbitration" => "행동 비교",
            "Applied model proposal" => "모델 제안 반영", "Observed source empty" => "빈 자원 관측",
            "No pack capacity" => "가방 공간 부족", "Offer expired" => "제안 만료",
            "Net utility below threshold" => "효용 기준 미달",
            _ => stage
        };

        private static string Movement(string evidence) => evidence switch
        {
            "Resident obstructs the attempted step" => "이동 시도 경로에 다른 주민이 있음",
            "Movement did not advance the current route leg" => "이동했으나 현재 경로 구간의 진전 없음",
            "No legal advance toward the current waypoint" => "현재 경유점 방향으로 이동할 수 없음",
            "Retrying with an alternate crossing point" => "같은 통로의 다른 통과 지점 시도",
            "Replanning from the stalled waypoint" => "정체된 경유점에서 이동 경로 재검토",
            "Route progress recovered" => "경로 진전 회복",
            "Explore waypoint abandoned after failed recovery" => "복구 실패 후 탐색 경유점 변경",
            "Destination deferred after failed recovery" => "복구 실패 후 해당 목적지 보류",
            _ => evidence
        };
    }
}
