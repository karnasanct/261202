# Notion Workspace Tree & Documentation Protocol

> **Core Principle (Split SSOT):**
> - **Git Repo (`docs/*.md`)** = 구현, 기술 사양, 검증의 **실행 SSOT**.
> - **Notion** = 기획, 설계 결정, Director 결정, AI 협업의 **SSOT**.
> - 구현 증거와 마일스톤 상태는 Director 승인 및 로컬 커밋 이후 명시적으로 승인된 동기화에서 일괄 갱신한다.

---

## 1. Canonical 5-Page Workspace Tree

아래 5개 정규 페이지(+ 루트 홈)를 기본 탐색 구조로 유지한다. 승인된 상세 설계 및 AI 협업 기록은 관련 하위 페이지에 둘 수 있다.

```text
홈
└── [PROJECT_ID] (Project Home — Active Dashboard Only)
    ├── 01 · Roadmap & Gates           # 전체 마일스톤 누적 기록, 완료 증거(커밋/테스트), 인수 기준
    ├── 02 · Design Decisions          # D01~Dn 결정 원장 (Approved / Proposed / Superseded / Scrapped)
    ├── 03 · Technical References & Known Issues  # 외부 레퍼런스, ThirdParty 감사표, 이연된 폴리싱·알려진 이슈
    ├── 04 · Execution & QA Log        # (구 Codex 작업 지시 및 독립 QA) 마일스톤별 핵심 지시·승인 증적 링크
    └── 90 · Archive                   # 과거 핸드오프, 구버전 계획서, 종료된 태스크 아카이브
```

---

## 2. Page-by-Page Ownership & Content Schema

### A. `[PROJECT_ID]` (Project Home — 경량 유지 필수)
**규칙:** 홈에는 **현재 살아있는 정보만** 둔다. 완료된 과거 마일스톤(`P1`~`Pn`)의 상세 텍스트를 홈에 누적하지 않는다.

1. **Top Status Callout (최대 4줄):**
   - `현재 단계:` `[Px-y] 완료 / 진행 중 (테스트 수 · 로컬 커밋 해시)`
   - `활성 씬 / 빌드 기준:` `[SceneName.unity]`
   - `다음 마일스톤:` `[Next-ID] — 한 줄 요약`
   - `Last consolidated:` `YYYY-MM-DD` · `Git HEAD:` `[7자리 해시]`
2. **Active & Next Table (최대 3행):**
   - `직전 완료 마일스톤` (1줄 요약 + 커밋 해시)
   - `현재 진행 / 다음 마일스톤` (목표 + 승인/블로커 상태)
   - `보류(ON HOLD)` 항목이 있다면 1행
3. **Project Navigation:** 하위 5개 페이지 링크 + GitHub 저장소 링크.
4. **Collaboration Rule:** 아래 5줄 고정 규칙.
   > Git은 구현·기술 사양·검증의 SSOT이며, Notion은 설계·Director 결정·AI 협업의 SSOT다. 에이전트 지시문과 기술 식별자·코드는 영문, 사용자 의사결정·요약은 한국어를 사용한다. 구현 완료는 실제 테스트 결과·커밋 해시·Director 승인으로 증명한다. 설계 승인은 Director 결정 기록으로 증명한다. 폐기된 기능은 삭제하지 않고 `02 · Design Decisions`에 `SCRAPPED`로 기록한다.

---

### B. `01 · Roadmap & Gates` (마일스톤 누적 원장)
**역할:** 기존 `홈 - 261128`에 길게 쌓여 있던 `P1a-1` ~ `P5` 완료 내역이 실제로 살아야 할 자리.

| Phase | Status | Commit | Test Evidence | Scope & Acceptance Summary (1~2줄) | Deferred Items |
| :--- | :--- | :--- | :--- | :--- | :--- |
| `P5` | `APPROVED` | `69403b0` | `121/121 PASS` | `P5_UrbanSlice.unity` 수직 슬라이스, 풀 씬 리로드 리셋, 제자리 클리어 | — |
| `P7-0` | `APPROVED` | `[hash]` | `66 EM / 9 P7 PM` | `Left Ctrl` 파쿠르·낙하방지, `C` 은신, 듀얼 경로 엄폐 이동 | 전용 Vault/Climb Mixamo 클립 |
| `P7-1` | `APPROVED` | `[hash]` | `73 EM / 12 P7 PM` | uGUI+TMP HUD/인벤토리, 탑다운 미니맵, ISAC Detection Meter, 3D WorldSpace 다이제틱 HUD | — |
| `P7-2` | `NEXT` | — | — | 옵션 `3A` VFX/SFX 통합, ISAC UI 틱 사운드, 카메라 반동/쉐이크, ChamferZone 3D 탄약 | — |

---

### C. `02 · Design Decisions` (의사결정 & 폐기 원장)
**역할:** "왜 이렇게 만들었는가"와 **"무엇을 절대 다시 만들지 말아야 하는가"**를 보존.

| ID | Topic | Status | Decision & Rationale | Superseded / Note |
| :--- | :--- | :--- | :--- | :--- |
| `D07` | Parkour Input | `APPROVED` | `Left Ctrl` 전용(디비전 방식). `Space`(엄폐/구르기)와 완전 분리 | — |
| `D08` | Diegetic HUD | `APPROVED` | `RenderMode.WorldSpace` 프레임리스 홀로그램, TPP/True FPP 모두 총기 리시버 밀착 | 2D `ScreenSpaceOverlay` 박스 대체 |
| `D09` | True FPP Bodycam `REC` | `SCRAPPED` | 우상단 `● REC` / 타임스탬프 / 코너 브래킷 제거 (비주얼 이질감) | **재도입 금지** |

---

### D. `03 · Technical References & Known Issues`
**역할:** 기술 제약, 외부 에셋 감사 표, 의도적으로 뒤로 미룬 폴리싱 목록 관리.
- **Third-Party Asset Audit Table:** 패키지명 · 라이선스/출처 · 사용 중인 리소스 · 금지 영역(컨트롤러/입력 배제) · 누락 슬롯.
- **Known Issues & Deferred Polish:**
  - `[Open]` 상태와 `[Resolved in Px-y]` 상태를 명확히 구분 (예: 발끝 1~2cm 침투 Foot IK 이연, 에디터 비녹화 시 VSync/GPU P-State 세팅 메모).

---

### E. `04 · Execution & QA Log` & `90 · Archive`
- **`04 · Execution & QA Log`:** 마일스톤 단위 핵심 지시 기준과 사용자 실플레이 승인 기록. 세부 QA 패치 로그까지 전부 복사하지 않고 **최종 승인 요약 + 커밋 해시**만 남긴다.
- **`90 · Archive`:** 종료된 초기 태스크 트래커 행, 구버전 로드맵 초안, 이전 프로젝트 핸드오프 문서를 보존(삭제 금지, 격리 보관).

---

## 3. Notion MCP Safe-Edit & Anti-Scramble Protocol

노션 API/MCP로 페이지를 수정할 때 블록 순서가 뒤섞이거나 기존 내용이 날아가는 사고를 막기 위한 5대 규칙이다.

1. **구현 증거 일괄 동기화 (Batch Sync):**
   - 구현 증거와 상태는 사용자 승인 및 로컬 커밋 이후 명시적으로 허가된 경우 일괄 동기화한다. 설계 및 인수인계 기록은 각 역할과 승인 범위에 따라 갱신한다.
2. **읽기 → 최소 범위 교체 (Read-Before-Patch):**
   - 수정 전 반드시 대상 페이지의 블록 구조를 먼저 읽고, **변경할 섹션/행만 최소 단위로 패치**한다. 대형 표 전체를 한 번에 덮어쓰지 않는다.
3. **고유 식별자 보존:**
   - 기존 `P1a`, `D01`, 커밋 해시, 과거 승인 기록을 임의로 요약 삭제하거나 번호를 재부여하지 않는다. 과거 내역을 홈에서 뺄 때는 반드시 `01 · Roadmap & Gates` 또는 `90 · Archive`로 **먼저 옮긴 뒤** 홈에서 정리한다.
4. **증거 없는 완료 금지:**
   - `APPROVED` / `COMPLETE` 상태 변경 시 반드시 **커밋 해시 + EditMode/PlayMode 통과 수치 + 사용자 승인 여부** 3요소를 함께 기록한다. 설계 승인은 Director 결정으로 별도 기록한다.
5. **실패 시 즉시 보고:**
   - MCP 응답에 블록 정렬 오류나 부분 실패가 보이면 재시도 폭주를 멈추고, 수정된 페이지·미반영 항목을 사용자에게 즉시 보고한다.

---

## 4. Reusable Notion Milestone Sync Prompt (실행 에이전트용)

마일스톤 마감 시(예: 이번 `P7` 최종 승인 후) 실행 에이전트에게 그대로 넘기는 초경량 노션 동기화 지시문이다.

```markdown
Recommended Tier: Medium (Reuse the relevant session unless a split is justified — Docs-Only Notion Milestone Sync, ZERO code/Unity edits)

# Notion Milestone Sync — [PROJECT_ID] ([Milestone IDs])

Local milestone commit `[COMMIT_HASH]` is verified and user-approved. Synchronize our Notion workspace (`홈 - [PROJECT_ID]`) strictly from Git SSOT (`docs/PROJECT_STATUS.md`, `docs/PROGRESS.md`, `docs/GAME_DESIGN.md`, `docs/ROADMAP.md`).

## Strict Anti-Scramble & Scope Guardrails
1. **ZERO Code / Unity Edits:** Do NOT open/modify Unity files, run tests, or run `git commit`/`git push`.
2. **Preserve History:** NEVER delete historical milestone records or decision IDs (`D01..`). If decluttering the Project Home page, move older completed rows into `01 · Roadmap & Gates` (or `90 · Archive`) FIRST before trimming Home.
3. **Minimal Patch Only:** Read each target page before editing and apply minimal targeted updates only.

## Required Notion Updates
1. **`[PROJECT_ID]` (Project Home):**
   - Update Top Status Callout (`현재 단계`, `Last consolidated`, `Local checkpoint commit: [COMMIT_HASH]`, `다음 마일스톤`).
   - Keep only the latest completed + active/next milestone rows on Home (keep completed history cleanly in `01 · Roadmap & Gates`).
2. **`01 · Roadmap & Gates`:**
   - Append/update `[Milestone IDs]` rows with `APPROVED`, commit `[COMMIT_HASH]`, exact verified EditMode/PlayMode pass counts, 1–2 line Korean summary, and deferred items.
3. **`02 · Design Decisions`:**
   - Record new `APPROVED` decisions and explicitly mark any cancelled features as `SCRAPPED` (do not silently omit scrapped items).
4. **`03 · Technical References & Known Issues`:**
   - Update Third-Party asset audit status, newly resolved issues (`Resolved in [Milestone ID]`), and remaining open deferred polish items.

## Required Handoff Output
Return a concise Korean summary listing every Notion page updated, new decision IDs added, and confirmation that zero historical records were lost or scrambled.
```