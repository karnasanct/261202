using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Game.Simulation.Core;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Simulation.Unity
{
    public sealed class CognitiveResearchInspector : MonoBehaviour
    {
        [SerializeField] private TMP_Text label;
        private static readonly string[] Tabs = { "상태", "행동 이력", "판단 과정", "기억·학습", "LLM 통신", "통계" };
        private TMP_FontAsset korean;
        private int tab, resident, selection, listOffset, detailOffset;
        private long pinnedId;
        private bool expanded, follow = true, export;
        private long renderedTick = -1;
        private float renderAt;
        private string exportStatus = "";
        private string session;
        public string DisplayText => label.text;
        public bool KoreanFontReady => korean != null && korean.HasCharacter('한');

        internal void ReadInput(Keyboard keyboard, Mouse mouse, R8Host host)
        {
            if (keyboard != null)
            {
                int selectedTab = keyboard.digit1Key.wasPressedThisFrame ? 0 : keyboard.digit2Key.wasPressedThisFrame ? 1 :
                    keyboard.digit3Key.wasPressedThisFrame ? 2 : keyboard.digit4Key.wasPressedThisFrame ? 3 :
                    keyboard.digit5Key.wasPressedThisFrame ? 4 : keyboard.digit6Key.wasPressedThisFrame ? 5 : -1;
                if (keyboard.f6Key.wasPressedThisFrame) selectedTab = (tab + 1) % Tabs.Length;
                if (selectedTab >= 0) { tab = selectedTab; ResetView(); }
                if (keyboard.homeKey.wasPressedThisFrame) ResetView();
                if (keyboard.endKey.wasPressedThisFrame) { follow = !follow; renderedTick = -1; }
                if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)
                {
                    expanded = !expanded;
                    follow = false;
                    detailOffset = 0;
                    renderedTick = -1;
                }
                if (keyboard.f7Key.wasPressedThisFrame && host != null)
                    host.ToggleObservatory();
                export = keyboard.f8Key.wasPressedThisFrame;
            }
            int move = keyboard != null && (keyboard.upArrowKey.wasPressedThisFrame || keyboard.leftArrowKey.wasPressedThisFrame) ? -1 :
                keyboard != null && (keyboard.downArrowKey.wasPressedThisFrame || keyboard.rightArrowKey.wasPressedThisFrame) ? 1 : 0;
            float wheel = mouse?.scroll.ReadValue().y ?? 0;
            if (move == 0 && Math.Abs(wheel) >= 1) move = wheel > 0 ? -3 : 3;
            if (move != 0)
            {
                follow = false;
                if (expanded) detailOffset = Math.Max(0, detailOffset + move);
                else { selection += move; pinnedId = 0; }
                renderedTick = -1;
            }
        }

        internal void Hide()
        {
            label.transform.parent.gameObject.SetActive(false);
            resident = 0;
        }

        private void ResetView()
        {
            selection = listOffset = detailOffset = 0;
            pinnedId = 0;
            expanded = false;
            follow = true;
            renderedTick = -1;
        }

        internal void Present(SimulationWorld world, AgentState current, R8Host host)
        {
            var archive = host?.Observatory;
            if (resident != current.Id || session != archive?.Session)
            {
                resident = current.Id;
                session = archive?.Session;
                ResetView();
                exportStatus = "";
                label.transform.parent.gameObject.SetActive(true);
                PreparePanel();
            }
            if (!export && renderedTick == world.Tick && Time.unscaledTime < renderAt) return;
            renderedTick = world.Tick;
            renderAt = Time.unscaledTime + 0.15f;
            int capacity = Mathf.Clamp((int)(label.rectTransform.rect.height / 26) - 8, 5, 25);
            var text = new StringBuilder();
            text.AppendLine($"인지 관측소  |  NPC {resident:00}  |  {world.ElapsedSeconds:F1}초 · t{world.Tick}  |  {world.ResearchMode}");
            text.AppendLine(string.Join("   ", Tabs.Select((name, i) => i == tab ? $"[{i + 1} {name}]" : $"{i + 1} {name}")));
            text.AppendLine("F3 나가기 · F6 탭 · 휠 / ↑↓ 이동 · Enter 상세 · End 고정 · Home 최신");
            text.AppendLine($"F7 기록 {(archive == null ? "꺼짐" : "켜짐")} · F8 내보내기 · {(follow ? "최신 추적" : "읽는 위치 고정")}");
            text.AppendLine(host?.Reasoning == null ? "LLM 꺼짐 · 다음 Play 전에 R10_LLM_ENABLED=1 설정" :
                $"LLM · {host.Reasoning.Status(resident)} · 요청 {Count(archive, "Sent")} / 응답 {Count(archive, "Completed")}");
            if (export)
            {
                export = false;
                var path = archive?.ExportResident(resident);
                exportStatus = string.IsNullOrEmpty(path) ? "내보낼 기록이 없거나 내보내기 진행 중" : $"내보내기 요청 · {Path.GetFileName(path)}";
            }
            if (!string.IsNullOrEmpty(exportStatus)) text.AppendLine(exportStatus);
            if (archive != null && (archive.Dropped > 0 || archive.Error != null))
                text.AppendLine($"파일 기록 누락 {archive.Dropped} · {archive.Error}");
            text.AppendLine();
            if (tab == 0) State(world, current, text);
            else if (tab == 5) Statistics(archive, text);
            else
            {
                if (tab == 4 && host?.Reasoning == null)
                    text.AppendLine("LLM 켜기: R10_LLM_ENABLED=1 · 서버 주소 R10_LLM_ENDPOINT · 키 R10_LLM_API_KEY");
                else if (tab == 4 && archive?.LatestExchange(resident) is ReasoningExchange latest)
                    text.AppendLine($"최근 통신 · {ObservatoryText.Stage(latest.Stage)} · {latest.RequestId} · t{latest.Tick}");
                DrawTimeline(archive, text, capacity);
            }
            label.text = text.ToString();
        }

        private void PreparePanel()
        {
            if (korean == null)
            {
                string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                string malgun = Path.Combine(windows, "Fonts", "malgun.ttf");
                if (File.Exists(malgun))
                    korean = TMP_FontAsset.CreateFontAsset(malgun, 0, 48, 5,
                        UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 1024, 1024);
                else
                    korean = TMP_FontAsset.CreateFontAsset("Noto Sans CJK KR", "Regular", 48);
                if (korean != null)
                {
                    label.font = korean;
                    label.fontSharedMaterial = korean.material;
                    korean.TryAddCharacters("한글 인지 관측소 행동 이력 판단 과정 기억 학습 통신 통계");
                }
            }
            var panel = (RectTransform)label.transform.parent;
            float width = Mathf.Clamp(Screen.width * 0.61f, 470f, 1050f);
            float height = Mathf.Clamp(Screen.height - 55f, 360f, 760f);
            panel.sizeDelta = new Vector2(width, height);
            label.rectTransform.sizeDelta = new Vector2(width - 30, height - 24);
            label.fontSize = 20;
            label.richText = false;
            label.overflowMode = TextOverflowModes.Truncate;
        }

        private static void State(SimulationWorld world, AgentState current, StringBuilder text)
        {
            text.AppendLine($"허기 {current.Needs.Hunger:P1}    피로 {current.Needs.Fatigue:P1}    지각 안전 {current.Needs.PerceivedSafety:P1}");
            text.AppendLine($"현재 행동 · {ObservatoryText.Action(current.CurrentAction)}");
            text.AppendLine($"가방 · 식량 {current.Inventory.Food} / 연료 {current.Inventory.Fuel}");
            var recent = world.GetLatestCognitiveTrace(current.Id);
            if (recent == null) return;
            text.AppendLine($"최근 판단 {recent.Id} · {ObservatoryText.Action(recent.Decision.Action)}/{recent.Decision.TargetEntityId}");
            text.AppendLine($"목표 {ObservatoryText.Goal(recent.GoalAfter.Kind)} · {ObservatoryText.Outcome(recent.Outcome)}");
        }

        private void DrawTimeline(CognitiveObservatory archive, StringBuilder text, int capacity)
        {
            if (archive == null) { text.AppendLine("F7로 새 연구 기록 시작"); return; }
            var collection = archive.Rows(resident, tab == 4);
            var items = (tab == 2 ? collection.Where(row => row.Activity.DecisionChanged || row.Activity.Discrete) :
                tab == 3 ? collection.Where(row => row.Activity.ObservationChanged || row.Detail?.AfterBelief != null) :
                collection).ToArray();
            if (items.Length == 0) { text.AppendLine("이 탭에 기록된 사건이 없습니다."); return; }
            if (!follow && pinnedId != 0)
            {
                int index = Array.FindIndex(items, row => row.Id == pinnedId);
                if (index >= 0) selection = index;
            }
            selection = follow ? items.Length - 1 : Mathf.Clamp(selection, 0, items.Length - 1);
            var picked = items[selection];
            pinnedId = picked.Id;
            if (expanded)
            {
                text.AppendLine(Summary(picked));
                IEnumerable<string> details = picked.Exchange != null
                    ? new[] { picked.Exchange.Summary, picked.Exchange.Payload ?? "" }
                    : picked.Detail != null ? ObservatoryText.Details(picked.Detail) : new[] { "이 구간은 동일 상태로 묶였으며 상세 평가를 채집하지 않았습니다." };
                int columns = Math.Max(32, (int)(label.rectTransform.rect.width / 12));
                var lines = details.SelectMany(line => Wrap(line, columns)).ToArray();
                detailOffset = Mathf.Clamp(detailOffset, 0, Math.Max(0, lines.Length - 1));
                text.AppendLine($"상세 {detailOffset + 1}/{lines.Length} · Enter 목록 복귀");
                foreach (string line in lines.Skip(detailOffset).Take(Math.Max(3, capacity - 2)))
                    text.AppendLine(line);
                return;
            }
            if (selection < listOffset) listOffset = selection;
            if (selection >= listOffset + capacity - 1) listOffset = selection - capacity + 2;
            listOffset = Mathf.Clamp(listOffset, 0, Math.Max(0, items.Length - capacity + 1));
            text.AppendLine($"최근 {items.Length}건 · {selection + 1} 선택 · 전체 세션은 JSONL");
            for (int i = listOffset; i < Math.Min(items.Length, listOffset + capacity - 1); ++i)
                text.AppendLine($"{(i == selection ? "▶" : " ")} {Summary(items[i])}");
        }

        private static IEnumerable<string> Wrap(string text, int columns)
        {
            foreach (var line in text.Replace("\r", "").Split('\n'))
            {
                if (line.Length == 0) continue;
                for (int start = 0; start < line.Length; start += columns)
                    yield return line.Substring(start, Math.Min(columns, line.Length - start));
            }
        }

        private static string Summary(CognitiveObservatory.Row row)
        {
            var stamp = row.Start == row.End ? $"{row.Start / 10d:F1}초 · t{row.Start}" : $"t{row.Start}–{row.End} · {row.Count}틱";
            if (row.Exchange != null)
                return $"{stamp} · #{row.Id} · {ObservatoryText.Stage(row.Exchange.Stage)} · {row.Exchange.RequestId} · {row.Exchange.Source}";
            string intent = row.Activity.Intent != row.Activity.Action ? $"{ObservatoryText.Action(row.Activity.Intent)} → " : "";
            return $"{stamp} · #{row.Id} · {intent}{ObservatoryText.Action(row.Activity.Action)}/{row.Activity.Target} · {ObservatoryText.Outcome(row.Activity.Outcome)}";
        }

        private static int Count(CognitiveObservatory archive, string stage) =>
            archive != null && archive.Counts.TryGetValue(stage, out int value) ? value : 0;

        private static void Statistics(CognitiveObservatory archive, StringBuilder text)
        {
            if (archive == null) { text.AppendLine("활성 기록 없음"); return; }
            text.AppendLine($"세션 {archive.Session} · 주민 {archive.ResidentCoverage}/50");
            text.AppendLine($"기록 구간 및 사건 {archive.TotalEvents}건 · 파일 기록 누락 {archive.Dropped}건");
            text.AppendLine($"트리거 {Count(archive, "Trigger")} · 요청 {Count(archive, "Sent")} · 응답 {Count(archive, "Completed")}");
            text.AppendLine($"검증 통과 {Count(archive, "Validated")} · 적용 {Count(archive, "Applied")} · 거절 {Count(archive, "Rejected")}");
            text.AppendLine($"생략 {Count(archive, "Suppressed")} · 만료 {Count(archive, "Expired")} · 시간 초과 {Count(archive, "Timeout")}");
            text.AppendLine($"통신 오류 {Count(archive, "Error")} · 잘못된 응답 {Count(archive, "Invalid")} · 취소 {Count(archive, "Canceled")}");
            foreach (var reason in archive.RejectionCounts.OrderByDescending(item => item.Value))
                text.AppendLine($"거절 · {ObservatoryText.Rejection(reason.Key)} · {reason.Value}건");
            text.AppendLine($"보관 파일 · {Path.GetFileName(archive.ArchivePath)}");
        }

        private void OnDestroy()
        {
            if (korean != null) Destroy(korean);
        }
    }
}
