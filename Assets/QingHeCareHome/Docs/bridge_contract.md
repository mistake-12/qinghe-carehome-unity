# 「青禾养老院」Cross-End Bridge & Spatial Diorama Contract (`bridge_contract.md`)

> **Contract Version**: `1.0.0` (Frozen Phase 0 Specification)  
> **Status**: FROZEN — Single Source of Truth for Python ABM (`porbeagle`), Unity Core/Bridge/Simulation (`Assets/QingHeCareHome/Scripts/{Core,Bridge,Simulation}`), Blender 5.3 Diorama Pipeline (`tools/blender_assets/`), and Unity World/UI (`Assets/QingHeCareHome/Scripts/{World,UI}`).  
> **Security Redline**: NEVER read, log, commit, or transmit `Assets/Game/Resources/CareHomeDemoApi.txt` or any API keys/tokens (`QODER_ACCESS_TOKEN`, `DEEPSEEK_API_KEY`, etc.). All bridge communication binds strictly to localhost `127.0.0.1:8765`.

---

## 0. Canonical Domain Identifiers & Regime 2 Hooks

### 0.1 Experimental Arms (`arm_id`)
Aligned 1:1 with `porbeagle/src/porbeagle/config.py::ARM_CONFIGS`, plus reserved Regime 2 arms from the 7-day fieldwork whitepaper (`02_7天田野调研洞察与顶会选题白皮书.md`):

| `arm_id` | Regime | Display Name (ZH) | Batching | Rounding | Cue Card | Description |
| :--- | :--- | :--- | :---: | :---: | :---: | :--- |
| `Baseline` | `regime_1_scarcity` | 基线组（被动响应） | `false` | `false` | `false` | Status-quo reactive fragmented care (4:30 day shift, single-floor mixed) |
| `DirectionA_Full` | `regime_1_scarcity` | 方向 A 全套优化 | `true` | `true` | `true` | 2-opt spatial batching + observable-risk micro-rounds + bedside memory cue cards |
| `Ablation_NoBatching` | `regime_1_scarcity` | 消融：无路径批处理 | `false` | `true` | `true` | Removes 2-opt spatial batching |
| `Ablation_NoRounding` | `regime_1_scarcity` | 消融：无主动微巡访 | `true` | `false` | `true` | Removes proactive predictive micro-rounding |
| `Ablation_NoCueCard` | `regime_1_scarcity` | 消融：无床旁记忆卡 | `true` | `true` | `false` | Removes bedside resident memory cue card |
| `R2_FieldStratified` | `regime_2_stratified` | Regime 2：高配分层基线 | `true` | `false` | `false` | 7:30 3-floor acuity-stratified cohorting; Silence Burnout & Supervisor Matthew Effect |
| `Int_CrossFloorRotation` | `regime_2_stratified` | Regime 2：跨楼层周期微轮岗 | `true` | `false` | `false` | Configurable cross-floor rotation period $T_{\text{rot}}$ |
| `Int_MicroHybridCohort` | `regime_2_stratified` | Regime 2：小单元轻度混合 | `true` | `true` | `false` | Mild cross-acuity unit mixing |
| `Int_RoleBridge` | `regime_2_stratified` | Regime 2：护工-组长微桥接 | `true` | `true` | `false` | Bridges frontline physical & supervisor emotional roles |
| `Int_SociallyAwareAI` | `regime_2_stratified` | Regime 2：社会感知路由 AI | `true` | `true` | `true` | Equity routing for supervisors + dining/hall micro-icebreaker + non-verbal care visibility |

### 0.2 Regimes (`regime_id`) & `Regime2Params` Hook
- **`regime_1_scarcity`** (active default): `porbeagle` v1/v2 calibrated engine (`4:30` day shift, `3` evening, `2` night; `18` rooms, `30` residents, single floor `floor_index=0`). MUST remain 100% backward-compatible and bit-identical with existing `porbeagle` tests.
- **`regime_2_stratified`** (config-ready extension hook grounded in fieldwork whitepaper §四):
  ```json
  {
    "enabled": false,
    "stratified_floors": 3,
    "floor_acuity_map": {
      "0": "independent",
      "1": "semi_dependent",
      "2": "high_dependent_dementia"
    },
    "day_caregivers": 7,
    "floor_supervisors": 1,
    "initial_familiarity": 0.90,
    "peer_talk_restricted": true,
    "rotation_period_days": 0,
    "familiarity_switch_decay": 0.18,
    "silence_burnout": {
      "alpha_mono": 0.0045,
      "beta_recip": 0.025,
      "beta_peer": 0.030,
      "theta_sil": 0.35,
      "gamma_acc": 0.012,
      "gamma_rec": 0.080
    },
    "supervisor_matthew_beta": 1.60,
    "resident_hierarchy_exclusion": 0.35,
    "resident_face_defense_threshold": 0.55,
    "safety_redline_autonomy_decay": 0.0020,
    "socially_aware_ai_routing": false
  }
  ```
  - **Silence Burnout Core Equations** (active when `regime_id == "regime_2_stratified"`):
    - Caregiver bidirectional social energy $S_j(t) \in [0, 1]$:
      $$\Delta S_j(t) = -\alpha_{\text{mono}} \cdot (1 - v_i) \cdot \Delta t_{\text{care}} + \beta_{\text{recip}} \cdot v_i \cdot q_{\text{comm}} + \beta_{\text{peer}} \cdot \text{peer\_talk}_j(t)$$
    - Caregiver silence burnout $B^{\text{sil}}_j(t) \in [0, 1]$:
      $$B^{\text{sil}}_j(t+1) = \text{clip}\!\left(B^{\text{sil}}_j(t) + \gamma_{\text{acc}} \cdot \max(0, \theta_{\text{sil}} - S_j(t)) - \gamma_{\text{rec}} \cdot \mathbb{I}_{\text{off\_shift\_or\_rotation}},\; 0,\; 1\right)$$
  - In `regime_1_scarcity`, `silence_burnout` fields report `0.0` so all DTOs remain schema-identical across regimes.

### 0.3 Cross-End JSON Serialization Rules (Unity C# Compatibility)
- UTF-8 without BOM; strictly RFC 8259 JSON (`NaN`, `Infinity`, `-Infinity` are **FORBIDDEN** and rejected by Pydantic + C# validators).
- All floating-point conservation totals use double precision in Python and `double` in C# DTOs; display metrics may be rounded to 4–6 decimal places EXCEPT conservation buckets (`walk_min`, `care_min`, `dedicated_comm_min`, `idle_min`, `shift_elapsed_min`), which MUST preserve full IEEE-754 precision so `|sum - target| < 1e-9`.
- **Unity C# Parsing Note**: `CareHome_UnityProject/Packages/manifest.json` does not explicitly pin `com.unity.nuget.newtonsoft-json` (Unity's `JsonUtility` cannot parse `Dictionary<string, T>` or `float?`). Therefore:
  1. All core contract objects use **fixed named fields** (no arbitrary dynamic dictionary keys inside frame hot-paths; e.g., `senses_6d` uses explicit keys `security`, `belonging`, `continuity`, `purpose`, `achievement`, `significance`).
  2. Unity `Bridge` C# layer MUST use either a self-contained RFC-8259 JSON parser (or Newtonsoft if resolvable via Unity asmdef without breaking compile) to handle `null` optional fields cleanly, exposing strongly-typed `Core` DTO structs/classes to `World` and `UI`.

---

## 1. Section A: `replay_trace.jsonl` Schema (v1.0.0)

### 1.1 File Paths & Multi-Arm Index
- Python exporter output root: `porbeagle/outputs/unity_bridge/`
  - Default active trace: `outputs/unity_bridge/replay_trace.jsonl` (typically `DirectionA_Full`)
  - Named arm traces: `outputs/unity_bridge/replay_trace_Baseline.jsonl`, `outputs/unity_bridge/replay_trace_DirectionA_Full.jsonl`, `outputs/unity_bridge/replay_trace_Ablation_NoCueCard.jsonl` (and any additional arms)
  - Optional index: `outputs/unity_bridge/bridge_manifest.json` listing available `.jsonl` files, their `arm_id`, `regime_id`, `seed`, `sim_days`, `frame_count`, and summary KPIs.
- Unity offline search paths (checked in order):
  1. Configured CLI/PlayerPrefs/ScriptableObject path (e.g. `porbeagle/outputs/unity_bridge/replay_trace.jsonl`)
  2. `Application.streamingAssetsPath + "/QingHeCareHome/replay_trace.jsonl"`
  3. Built-in C# offline fallback simulator (`Scripts/Simulation/`) if no trace file or live server is present.

### 1.2 Line 1: Metadata Header (`"type": "metadata"`)
Line 1 of every `.jsonl` file MUST be a single JSON object with `"type": "metadata"`. Static room metadata and resident Bedside Cue Cards live here (not repeated per tick) to keep multi-day files compact.

```json
{
  "type": "metadata",
  "schema_version": "1.0.0",
  "generated_at": "2026-12-10T04:30:00Z",
  "arm_id": "DirectionA_Full",
  "regime_id": "regime_1_scarcity",
  "seed": 1000,
  "sim_days": 14,
  "warmup_days": 2,
  "tick_min": 1.0,
  "total_ticks": 20160,
  "sample_interval_ticks": 1,
  "shift_duration_min": 480.0,
  "shift_boundaries_min": {
    "Day": 420,
    "Evening": 900,
    "Night": 1380
  },
  "room_manifest_version": "1.0.0",
  "baseline_reference_kpis": {
    "deadheading_distance_m_per_shift": 1820.5,
    "random_call_bells_per_day": 41.2,
    "effective_comm_min_per_resident_day": 6.4,
    "mean_loneliness": 0.562,
    "caregiver_burnout_index": 0.495,
    "rtc_incidence_rate": 0.214,
    "default_comm_rate": 0.682
  },
  "rooms_static": [
    {
      "room_id": "R101",
      "porbeagle_node_id": "R101",
      "display_name": "R101 双人间",
      "room_type": "resident_double",
      "wing": "east",
      "floor_index": 0,
      "capacity": 2
    }
  ],
  "agents_static": [
    {
      "agent_id": "RES_01",
      "name": "张阿姨",
      "role": "resident",
      "archetype": "res_intact_elder_f",
      "home_room_id": "R101",
      "bed_slot": 0,
      "wing": "east",
      "floor_index": 0,
      "adl_level": "independent",
      "cognitive_stage": "intact",
      "dining_table_id": "T1",
      "is_sentinel": true,
      "qoder_agent_id": "mock_agent_RES_01",
      "cue_card": {
        "memory_card_id": "CARD_RES_01",
        "preferred_name": "张阿姨",
        "biographical_anchors": ["退休小学语文老师，教书三十五年", "喜爱宋词与毛笔字"],
        "soothing_topics": ["以前教过的学生近况", "书法和梅兰竹菊", "老家的桂花糕"],
        "communication_taboos": ["不要当众催促", "忌用哄小孩口吻"],
        "care_preferences": "穿衣前先轻声说明步骤，偏好温水洗脸"
      }
    },
    {
      "agent_id": "CG_Day_1",
      "name": "护工·林梅",
      "role": "caregiver",
      "archetype": "staff_caregiver",
      "home_room_id": "nurse_station",
      "bed_slot": -1,
      "wing": "east",
      "floor_index": 0,
      "adl_level": null,
      "cognitive_stage": null,
      "dining_table_id": null,
      "is_sentinel": true,
      "qoder_agent_id": "mock_agent_CG_Day_1",
      "cue_card": null
    }
  ]
}
```

### 1.3 Lines 2..N: Per-Tick Frame (`"type": "frame"`)
Every subsequent line is a self-contained tick snapshot (`tick` strictly ascending):

```json
{
  "type": "frame",
  "tick": 3360,
  "day": 3,
  "minute_of_day": 480,
  "clock_str": "08:00",
  "shift": "Day",
  "arm_id": "DirectionA_Full",
  "regime_id": "regime_1_scarcity",
  "conservation": {
    "shift_elapsed_min": 60.0,
    "shift_target_min": 480.0,
    "walk_min": 6.45,
    "care_min": 31.20,
    "dedicated_comm_min": 8.35,
    "idle_min": 14.00,
    "concurrent_comm_min": 5.10,
    "conservation_error_min": 0.0,
    "completed_shift_avg": {
      "shift_count": 16,
      "shift_target_min": 480.0,
      "walk_min": 54.12,
      "care_min": 216.88,
      "dedicated_comm_min": 61.40,
      "idle_min": 147.60,
      "concurrent_comm_min": 42.30,
      "max_conservation_error_min": 1.1368683772161603e-13
    }
  },
  "kpis": {
    "deadheading_distance_m_per_shift": 1042.6,
    "random_call_bells_today": 7,
    "random_call_bells_per_day": 21.5,
    "effective_comm_min_per_resident_day": 13.8,
    "mean_loneliness": 0.348,
    "caregiver_burnout_index": 0.312,
    "silence_burnout_index": 0.0,
    "rtc_incidence_rate": 0.094,
    "default_comm_rate": 0.145,
    "call_bell_interruption_rate": 0.042,
    "mean_call_bell_wait_min": 3.4,
    "passive_idle_rate": 0.41,
    "deltas_vs_baseline": {
      "deadheading_pct": -42.7,
      "call_bells_pct": -47.8,
      "effective_comm_pct": 115.6,
      "loneliness_delta": -0.214,
      "burnout_delta": -0.183,
      "rtc_delta_pct": -56.1
    }
  },
  "rooms": [
    {
      "room_id": "R101",
      "floor_index": 0,
      "call_bell": false,
      "call_bell_priority": 0,
      "door_light": "care_in_progress",
      "occupancy": 3,
      "occupant_ids": ["RES_01", "RES_02", "CG_Day_1"],
      "memory_card_lit": true,
      "active_event_type": "person_centered_care"
    }
  ],
  "agents": [
    {
      "agent_id": "RES_01",
      "name": "张阿姨",
      "role": "resident",
      "archetype": "res_intact_elder_f",
      "room_id": "R101",
      "floor_index": 0,
      "world_pos": [7.25, -4.75],
      "facing_deg": 0.0,
      "pose": "conversation",
      "action": "adl_care",
      "mood": 0.78,
      "loneliness": 0.28,
      "agitation": 0.09,
      "burnout": null,
      "silence_burnout": null,
      "fatigue": null,
      "time_pressure": null,
      "memory_card_id": "CARD_RES_01",
      "memory_card_active": true,
      "bubble_text": "谢谢你这么贴心，提起书法我就高兴，咱们开始吧。",
      "bubble_channel": "person_centered",
      "bubble_severity": "warm",
      "target_agent_id": "CG_Day_1"
    },
    {
      "agent_id": "CG_Day_1",
      "name": "护工·林梅",
      "role": "caregiver",
      "archetype": "staff_caregiver",
      "room_id": "R101",
      "floor_index": 0,
      "world_pos": [8.05, -4.25],
      "facing_deg": 240.0,
      "pose": "bedside_care",
      "action": "physical_care",
      "mood": 0.74,
      "loneliness": null,
      "agitation": null,
      "burnout": 0.27,
      "silence_burnout": 0.0,
      "fatigue": 0.24,
      "time_pressure": 0.31,
      "memory_card_id": "CARD_RES_01",
      "memory_card_active": true,
      "bubble_text": "张阿姨早上好，看提示卡知道您喜欢聊书法和梅兰竹菊，咱们慢慢穿衣。",
      "bubble_channel": "person_centered",
      "bubble_severity": "warm",
      "target_agent_id": "RES_01"
    }
  ],
  "events": [
    {
      "event_id": "EVT_3360_1",
      "type": "cue_card_used",
      "room_id": "R101",
      "floor_index": 0,
      "actors": ["CG_Day_1", "RES_01"],
      "summary": "护工·林梅在 R101 启用床旁记忆提示卡，以书法话题安抚张阿姨完成晨间照护",
      "severity": "warm",
      "timestamp": "Day 3 08:00",
      "tick": 3360
    }
  ]
}
```

### 1.4 Field Constraints & Conservation Mathematical Invariant
1. **4-Bucket Strict Conservation (`< 1e-9` min)**:
   - For every tick within a shift (`shift_elapsed_min ∈ (0, 480]`):
     $$\left|(\text{walk\_min} + \text{care\_min} + \text{dedicated\_comm\_min} + \text{idle\_min}) - \text{shift\_elapsed\_min}\right| < 10^{-9}$$
   - For every completed 8-hour shift (`completed_shift_avg` and every underlying `shift_record` in `porbeagle`):
     $$\left|(\text{walk\_min} + \text{care\_min} + \text{dedicated\_comm\_min} + \text{idle\_min}) - 480.0\right| < 10^{-9}$$
   - `concurrent_comm_min` occurs strictly **in parallel** with `care_min` (`0 <= concurrent_comm_min <= care_min`) and is **NEVER** added to the 480-min sum.
2. **Enumerated Domains**:
   - `shift`: `"Day"` (`420..899`) | `"Evening"` (`900..1379`) | `"Night"` (`1380..1439` and `0..419`).
   - `rooms[].door_light`: `"off"` | `"call_bell"` | `"critical_bell"` | `"proactive_round"` | `"care_in_progress"`.
   - `agents[].role`: `"resident"` | `"caregiver"` | `"nurse"` | `"supervisor"` | `"visitor"`.
   - `agents[].archetype` (canonical Blender 3D prefab keys):
     - Residents: `"res_intact_elder_f"`, `"res_intact_elder_m"`, `"res_intact_cane"`, `"res_mci_walker"`, `"res_dementia_wheelchair"`, `"res_high_dep_bed"`
     - Staff & Visitors: `"staff_caregiver"`, `"staff_caregiver_novice"`, `"staff_nurse"`, `"staff_supervisor"`, `"visitor_family"`
   - `agents[].pose`: `"idle"` | `"walk"` | `"sit"` | `"lying"` | `"bedside_care"` | `"conversation"` | `"wheelchair_sit"` | `"agitated"`.
   - `agents[].bubble_channel`: `"none"` | `"person_centered"` | `"task_only"` | `"elderspeak"` | `"nonverbal"` | `"rtc_alert"` | `"call_bell"` | `"proactive_round"` | `"supervisor_chat"`.
   - `agents[].bubble_severity` & `events[].severity`: `"info"` | `"warm"` | `"warn"` | `"alert"`.
   - `events[].type`: `"call_bell_triggered"` | `"call_bell_answered"` | `"proactive_round"` | `"cue_card_used"` | `"rtc_triggered"` | `"rtc_resolved"` | `"elderspeak_detected"` | `"preemption"` | `"shift_handoff"` | `"dream_consolidated"` | `"peer_session"` | `"turnover_shock"`.
3. **Shift Roster Visibility**:
   - `agents[]` includes all `30` residents plus ONLY the currently on-duty shift caregivers (and active floor supervisor in Regime 2), so off-shift staff do not clutter the 3D ward.
4. **Coordinate Space**:
   - `world_pos` is `[x, z]` in **Unity world meters** (identical to Blender `[X, Y]`, see Section 4.1). Vertical `y` is derived by Unity as `floor_index * 3.20` (or `0.0` in single-floor view).
   - `facing_deg` is Unity clockwise yaw around `+Y` in `[0.0, 360.0)`: `0° = +Z (North)`, `90° = +X (East)`, `180° = -Z (South)`, `270° = -X (West)`.

---

## 2. Section B: Local FastAPI + WebSocket Protocol (`127.0.0.1:8765`)

### 2.1 Transport & Lifecycle
- **Bind Address**: `127.0.0.1:8765` (localhost-only; configurable via `--host 127.0.0.1 --port 8765`).
- **Python Entrypoint**: `porbeagle serve --port 8765` (or `python -m porbeagle.bridge.server`).
- **CORS**: Allow origins matching `http://127.0.0.1:*` and `http://localhost:*`.
- **Two Modes**:
  - `live`: steps `SimulationEngine` incrementally tick-by-tick (1 tick = 1 sim minute) with live parameter/arm switching.
  - `replay`: serves pre-generated `outputs/unity_bridge/replay_trace_*.jsonl` with O(1) `seek` and instant arm switching.

### 2.2 REST Endpoints

| Method | Path | Query / Body | Response (`200 OK`) |
| :--- | :--- | :--- | :--- |
| `GET` | `/health` | — | `{"status":"ok","service":"porbeagle-bridge","schema_version":"1.0.0","engine_mode":"live\|replay","arm_id":"...","regime_id":"...","current_tick":0,"total_ticks":20160,"is_playing":false,"speed":1.0,"qoder_dreams_available":true,"ws_clients":1}` |
| `GET` | `/arms` | — | `{"schema_version":"1.0.0","active_arm_id":"...","active_regime_id":"...","arms":[{arm_id,display_name,regime_id,enable_batching,enable_rounding,enable_cue_card,description,replay_available}],"regimes":[{regime_id,display_name,description}]}` |
| `GET` | `/state` | `?include_static=false` | Current `frame` JSON (identical to §1.3). If `include_static=true`, wraps `{"metadata": <§1.2>, "frame": <§1.3>}`. |
| `GET` | `/dreams` | `?branch=all&day=` | `{"schema_version":"1.0.0","cohort_manifest": <§3.2>, "cow_comparison_report": <§3.6>}` (filtered optionally by `branch`/`day`). |
| `GET` | `/dreams/{agent_id}` | `?branch=all` | `{"agent_id":"RES_01","cohort_profile":{...},"consolidations":[<§3.4>],"interviews":[<§3.5>],"comparison":<per_agent_comparison>}`. Returns `404` `{"code":"NOT_FOUND","message":"..."}` if not a sentinel agent. |
| `GET` | `/config` | — | Active `{"arm_id","regime_id","seed","sim_days","day_caregivers","rounding_interval_min","enable_batching","enable_rounding","enable_cue_card","hybrid_llm_enabled","dry_run_budget","regime2_params":{...}}` |
| `POST` | `/config` | Partial JSON body of above keys | Validates via Pydantic (`422` on invalid bounds), applies to engine, resets if structural params changed, returns updated config + `initial_frame`. |

### 2.3 WebSocket `/ws` Envelope Protocol

- **Client -> Server Envelope**:
  ```json
  { "op": "<op_name>", "req_id": "optional-client-id", "payload": {} }
  ```
- **Server -> Client Envelope**:
  ```json
  { "type": "<msg_type>", "req_id": "echoed-or-null", "ts": "2026-12-10T04:30:01Z", "payload": {} }
  ```

#### Client -> Server Operations (`op`)
| `op` | `payload` Schema | Behavior & Server Response |
| :--- | :--- | :--- |
| `set_arm` | `{"arm_id": "DirectionA_Full", "seed": 1000, "reset": true}` | Switches experimental arm (and resets to tick 0 if `reset=true`). Broadcasts `arm_changed`. |
| `set_regime` | `{"regime_id": "regime_1_scarcity\|regime_2_stratified", "arm_id": null, "regime2_params": {}}` | Switches regime & optional Regime 2 parameters; selects default arm for that regime if `arm_id` omitted. Broadcasts `arm_changed`. |
| `set_params` | `{"day_caregivers": 4, "rounding_interval_min": 85, "enable_cue_card": true, "regime2_params": {}}` | Updates runtime parameters safely without violating 480-min conservation. Replies with `arm_changed` or `frame`. |
| `play` | `{"speed": 1.0}` (`speed` optional) | Starts playback loop. `speed = 1.0` equals **1 sim-minute (1 tick) per real second** (`1x` = 1 tick/s, `3x` = 3 ticks/s, `10x` = 10 ticks/s). |
| `pause` | `{}` | Pauses playback loop immediately; sends current `frame` ack. |
| `step` | `{"ticks": 1}` (`1 <= ticks <= 1440`) | Advances exactly `ticks` simulation minutes and sends resulting `frame`. |
| `set_speed` | `{"speed": 3.0}` (`0.25 <= speed <= 60.0`) | Updates tick push rate (`ticks_per_sec = speed`). |
| `seek` | `{"tick": 3360}` OR `{"day": 3, "minute_of_day": 480}` | Jumps to target tick (instant in `replay` mode; deterministic fast-forward or rewind-and-replay from seed in `live` mode) and sends `frame`. |
| `request_dream_diff` | `{"agent_id": "RES_01", "compare_branches": ["baseline", "direction_a"], "day": 14}` | Queries `outputs/qoder_dreams/` for `{agent_id}` and responds with `dream_update`. |

#### Server -> Client Message Types (`type`)
| `type` | Trigger | `payload` Schema |
| :--- | :--- | :--- |
| `hello` | Immediately on WS accept | `{"schema_version":"1.0.0","server_version":"0.1.0","engine_mode":"live\|replay","arm_id":"...","regime_id":"...","is_playing":false,"speed":1.0,"available_arms":[...],"qoder_cohort_ids":["RES_01",...],"metadata":<§1.2>,"initial_frame":<§1.3>}` |
| `frame` | Every tick during `play`, or after `step`/`seek` | Exact `frame` object from §1.3 |
| `arm_changed` | After `set_arm`, `set_regime`, or structural `set_params` | `{"arm_id":"...","regime_id":"...","seed":1000,"metadata":<§1.2>,"initial_frame":<§1.3>}` |
| `dream_update` | Response to `request_dream_diff`, or auto-emitted at Day 3/7/14 `23:59` | `{"agent_id":"RES_01","day":14,"branch":"direction_a","dream_record":<§3.4>,"interview_record":<§3.5>,"branch_comparison":<§3.6 per_agent>}` |
| `error` | Invalid op, unknown arm, bad payload, missing agent | `{"code":"INVALID_OP\|UNKNOWN_ARM\|VALIDATION_ERROR\|ENGINE_BUSY\|NOT_FOUND","message":"...","details":{}}` |

#### Client Thread-Safety & Resilience Contract (Unity `ABMLiveClient`)
- WebSocket receive runs on a background thread/task (`System.Net.WebSockets.ClientWebSocket`); incoming messages are pushed into a `ConcurrentQueue<string>` and drained strictly on Unity's main thread inside `Update()`.
- On disconnect/timeout, Unity retries with capped exponential backoff (`1s -> 2s -> 4s -> 8s`, max `10s`) and automatically falls back to `ABMReplayLoader` (`replay_trace.jsonl`) or offline C# simulation without blocking UI rendering.

---

## 3. Section C: `outputs/qoder_dreams/` JSON Schema (Slow-Timescale Memory & Copy-on-Write Experiment)

### 3.1 Directory Layout & Qoder API Integration Rules
- Output root: `porbeagle/outputs/qoder_dreams/` (and mirrored into Unity `StreamingAssets/QingHeCareHome/qoder_dreams/` for offline inspection).
  ```text
  outputs/qoder_dreams/
  ├── cohort_manifest.json
  ├── cow_comparison_report.json
  ├── logs/
  │   ├── base/{agent_id}/day_01.json ... day_07.json
  │   ├── baseline/{agent_id}/day_08.json ... day_14.json
  │   └── direction_a/{agent_id}/day_08.json ... day_14.json
  ├── consolidations/
  │   └── {agent_id}/
  │       ├── dream_day03_base.json
  │       ├── dream_day07_base.json
  │       ├── dream_day14_baseline.json
  │       └── dream_day14_direction_a.json
  └── interviews/
      └── {agent_id}/
          ├── interview_day07_base.json
          ├── interview_day14_baseline.json
          └── interview_day14_direction_a.json
  ```
- **Qoder Cloud Agents API**: `https://api.qoder.com/api/v1/cloud`, auth header `Authorization: Bearer $QODER_ACCESS_TOKEN` (NEVER hardcoded or logged). When `QODER_ACCESS_TOKEN` is unset or `--dry-run` is active, `src/porbeagle/llm/qoder_dream.py` executes the full deterministic mock pipeline (`mode: "deterministic_mock"`) producing 100% schema-identical JSON artifacts with genuine memory-store lineage (`parent_memory_store_id` -> `new_memory_store_id`), realistic first-person memory diffs, and seeded UCLA-3/Senses trajectories grounded in actual ABM state logs.

### 3.2 `cohort_manifest.json` (8 Canonical Sentinel Agents)
Fixed 8-agent sentinel cohort covering the full cognitive, ADL, and caregiver seniority spectrum (plus optional 9th `SUP_F1` in Regime 2):

| `agent_id` | Name | Role | Room | Archetype | Clinical / Work Focus |
| :--- | :--- | :--- | :--- | :--- | :--- |
| `RES_01` | 张阿姨 | `resident` | `R101` | `res_intact_elder_f` | Lucid retired teacher; observes ward dignity & rhythm |
| `RES_02` | 李大爷 | `resident` | `R101` | `res_mci_walker` | Mild MCI engineer; sensitive to rushed commands vs step-by-step respect |
| `RES_03` | 王奶奶 | `resident` | `R102` | `res_dementia_wheelchair` | Moderate dementia, high-dependent; high RTC & cue-card anchor beneficiary |
| `RES_04` | 赵伯伯 | `resident` | `R102` | `res_intact_cane` | Lucid veteran; high autonomy & face-saving defense against ADL takeover |
| `RES_06` | 刘爷爷 | `resident` | `R103` | `res_high_dep_bed` | Severe dementia, high-dependent; nonverbal RTC & agitation sentinel |
| `RES_07` | 周奶奶 | `resident` | `R104` | `res_dementia_wheelchair` | Moderate dementia music teacher; loneliness & soothing-topic sentinel |
| `CG_Day_1` | 护工·林梅 | `caregiver` | `nurse_station` | `staff_caregiver` | Veteran east-wing day caregiver; interruption fatigue & emotional exhaustion |
| `CG_Day_4` | 护工·小周 | `caregiver` | `nurse_station` | `staff_caregiver_novice` | Novice west-wing day caregiver; familiarity gap & cue-card scaffolding |

```json
{
  "schema_version": "1.0.0",
  "generated_at": "2026-12-10T04:30:00Z",
  "mode": "qoder_cloud | deterministic_mock",
  "seed": 1000,
  "shared_base_days": [1, 7],
  "divergent_branch_days": [8, 14],
  "dream_schedule_days": [3, 7, 14],
  "sentinels": [
    {
      "agent_id": "RES_03",
      "name": "王奶奶",
      "role": "resident",
      "archetype": "res_dementia_wheelchair",
      "room_id": "R102",
      "adl_level": "high_dependent",
      "cognitive_stage": "moderate_dementia",
      "qoder_agent_id": "mock_agent_RES_03",
      "persona_summary": "纺织厂劳模，巧手会织毛衣，怕冷，忌嫌弃动作慢或大声喊叫"
    }
  ]
}
```

### 3.3 Isolated First-Person Daily Event Log (`logs/{branch}/{agent_id}/day_{day:02d}.json`)
- **Anti-Sycophancy & Blinding Redline**: Every log sent to Qoder `/sessions` MUST strictly depict **only** lived first-person sensory/interpersonal episodes. The following forbidden terms MUST NEVER appear anywhere in `first_person_entries` or interview prompts (enforced by automated audit):
  `Baseline`, `DirectionA`, `DirectionA_Full`, `Ablation`, `实验组`, `对照组`, `优化组`, `干预组`, `基线组`, `消融`, `ABM`, `porbeagle`, `2-opt`, `算法`, `KPI`, `UCLA-3`, `Senses量表`, `提示卡干预`, `仿真`, `论文`, `反事实`.

```json
{
  "schema_version": "1.0.0",
  "log_id": "LOG_RES_03_D09_direction_a",
  "agent_id": "RES_03",
  "role": "resident",
  "day": 9,
  "branch": "direction_a",
  "first_person_entries": [
    {
      "time_str": "07:24",
      "location_label": "卧室床边",
      "sensory_event": "早上有位护理员先轻声叫了我名字，递来干暖毛巾搭在我肩上，聊起我外孙学工科的事，慢慢帮我穿好开衫。",
      "interpersonal_tone": "温和耐心",
      "self_feeling": "肩背暖和，心里踏实，没有被催着赶时间。"
    }
  ],
  "blinding_audit": {
    "passed": true,
    "banned_terms_found": []
  }
}
```

### 3.4 Qoder `/dreams` Consolidation Record (`consolidations/{agent_id}/dream_day{day:02d}_{branch}.json`)
Triggered asynchronously at Day 3 (`base`), Day 7 (`base` -> produces shared `M_base`), and Day 14 (`baseline` and `direction_a`, **both branching from Day 7's exact `M_base` `parent_memory_store_id`** via Copy-on-Write).

```json
{
  "schema_version": "1.0.0",
  "dream_id": "DRM_RES_03_D14_direction_a",
  "mode": "deterministic_mock",
  "agent_id": "RES_03",
  "qoder_agent_id": "mock_agent_RES_03",
  "day": 14,
  "branch": "direction_a",
  "parent_memory_store_id": "ms_RES_03_D07_base",
  "new_memory_store_id": "ms_RES_03_D14_direction_a",
  "qoder_dream_status": "mock_completed",
  "consolidated_at": "2026-12-10T04:32:10Z",
  "files_touched": [
    "memories/daily_rhythm.md",
    "memories/caregiver_trust.md",
    "memories/self_narrative.md"
  ],
  "diff_summary": "从前一周“清晨总被催促着穿衣、怕冷不敢多说”转变为“护理员记得先备暖毛巾、常顺路来看看，心里不再发慌”。",
  "before_excerpt": "早上大家都很忙，有时还没缓过神就被拉起来穿衣服，我动作慢总怕耽误别人，只好少按铃少开口。",
  "after_excerpt": "这几天早上护工进来会先递暖毛巾，还记得我爱织毛衣和外孙的事，中午也有人顺路探头问我冷不冷，夜里睡得安稳多了。",
  "memory_diff_hunks": [
    {
      "file_path": "memories/caregiver_trust.md",
      "removed_lines": ["- 护理员总是风风火火，催着抬手穿衣让我发慌"],
      "added_lines": ["+ 护理员会提前备好干毛巾护肩，并顺着毛衣花样聊两句再动手"]
    }
  ]
}
```

### 3.5 Blind Semi-Structured Interview & Clinical Self-Rating (`interviews/{agent_id}/interview_day{day:02d}_{branch}.json`)

```json
{
  "schema_version": "1.0.0",
  "interview_id": "INT_RES_03_D14_direction_a",
  "agent_id": "RES_03",
  "role": "resident",
  "day": 14,
  "branch": "direction_a",
  "memory_store_id": "ms_RES_03_D14_direction_a",
  "mode": "deterministic_mock",
  "qa_pairs": [
    {
      "question_id": "Q1_rhythm",
      "question_zh": "这几天院里早晚照顾您的节奏怎么样？您觉得顺心吗？",
      "answer_zh": "这几天慢下来了，早上不那么赶，有人先问我冷不冷、讲几句话再帮我穿衣，心里踏实。"
    },
    {
      "question_id": "Q2_heard",
      "question_zh": "最近有没有觉得有人记得您的习惯、愿意听您慢慢说完？",
      "answer_zh": "有的，小周和林梅都记得我怕冷，还问我外孙学校的事，我觉得自己没被当成麻烦。"
    },
    {
      "question_id": "Q3_loneliness",
      "question_zh": "平时一个人在房间里的时候，您会觉得孤单或被晾在一边吗？",
      "answer_zh": "下午偶尔还是静悄悄的，但隔一阵子有人探头打招呼递口温水，就不觉得被忘了。"
    }
  ],
  "subjective_quote": "这几天早上不那么赶，护理员记得我怕冷先备好干毛巾，还肯听我聊聊外孙，觉得自己没被当成麻烦。",
  "ucla3": {
    "total": 4,
    "lack_companionship": 2,
    "left_out": 1,
    "isolated": 1,
    "normalized_0_1": 0.1667
  },
  "senses_6d": {
    "security": 4.4,
    "belonging": 4.2,
    "continuity": 4.3,
    "purpose": 3.7,
    "achievement": 3.8,
    "significance": 4.5
  },
  "emotional_valence": "positive",
  "abm_ground_truth": {
    "loneliness": 0.241,
    "agitation": 0.085,
    "burnout": null
  }
}
```
*(Note: For caregiver sentinels, `ucla3` is `null` while `senses_6d` [1.0–5.0] and `abm_ground_truth.burnout` are populated; `abm_ground_truth` is appended strictly post-interview and never exposed in the blind prompt.)*

### 3.6 Copy-on-Write Branch Comparison Report (`cow_comparison_report.json`)

```json
{
  "schema_version": "1.0.0",
  "experiment_id": "COW_SEED1000_D1_7_BASE_D8_14_SPLIT",
  "generated_at": "2026-12-10T04:33:00Z",
  "mode": "deterministic_mock",
  "seed": 1000,
  "shared_base_days": [1, 7],
  "divergent_branch_days": [8, 14],
  "branches": ["baseline", "direction_a"],
  "cohort_summary": {
    "sentinel_count": 8,
    "resident_sentinel_count": 6,
    "caregiver_sentinel_count": 2,
    "mean_ucla3_day7_base": 6.33,
    "mean_ucla3_day14_baseline": 6.67,
    "mean_ucla3_day14_direction_a": 4.50,
    "ucla3_delta_direction_a_vs_baseline": -2.17,
    "mean_senses_day7_base": {
      "security": 3.10, "belonging": 2.85, "continuity": 2.90,
      "purpose": 2.75, "achievement": 2.80, "significance": 2.85
    },
    "mean_senses_day14_baseline": {
      "security": 2.95, "belonging": 2.70, "continuity": 2.75,
      "purpose": 2.65, "achievement": 2.70, "significance": 2.68
    },
    "mean_senses_day14_direction_a": {
      "security": 4.25, "belonging": 4.10, "continuity": 4.20,
      "purpose": 3.80, "achievement": 3.90, "significance": 4.30
    },
    "dual_track_pearson_r": 0.89,
    "blinding_audit_all_passed": true
  },
  "per_agent_comparisons": [
    {
      "agent_id": "RES_03",
      "name": "王奶奶",
      "role": "resident",
      "archetype": "res_dementia_wheelchair",
      "base_memory_store_id": "ms_RES_03_D07_base",
      "baseline_memory_store_id": "ms_RES_03_D14_baseline",
      "direction_a_memory_store_id": "ms_RES_03_D14_direction_a",
      "cow_lineage_verified": true,
      "day7_ucla3": 7,
      "day14_baseline_ucla3": 7,
      "day14_direction_a_ucla3": 4,
      "day7_senses": {"security": 2.9, "belonging": 2.7, "continuity": 2.8, "purpose": 2.6, "achievement": 2.7, "significance": 2.6},
      "day14_baseline_senses": {"security": 2.8, "belonging": 2.6, "continuity": 2.6, "purpose": 2.5, "achievement": 2.6, "significance": 2.5},
      "day14_direction_a_senses": {"security": 4.4, "belonging": 4.2, "continuity": 4.3, "purpose": 3.7, "achievement": 3.8, "significance": 4.5},
      "baseline_quote": "大家都很忙，我动作慢总怕惹人不高兴，能忍着就少按铃。",
      "direction_a_quote": "这几天早上不那么赶，护理员记得我怕冷先备好干毛巾，还肯听我聊聊外孙，觉得自己没被当成麻烦。",
      "baseline_diff_summary": "长期记忆固化了“护工匆忙、尽量少添麻烦”的退缩认知。",
      "direction_a_diff_summary": "从“怕催促不敢开口”演进为“被记住偏好、安心配合晨间照护”。",
      "narrative_divergence_summary": "同一 M_base 分叉 7 天后，Direction A 显著扭转了失智老人的退缩记忆与孤独体验（UCLA-3: 7 -> 4）。"
    }
  ]
}
```

---

## 4. Section D: Pseudo-3D Floor Plan & Spatial Coordinate Contract (`RoomManifest.json`)

### 4.1 Metric Scale & Blender 5.3 -> Unity 2022.3 Axis Conversion (Verified Live)
- **Metric Scale**: `1.0 unit = 1.0 meter` in both Blender and Unity (`global_scale = 1.0`).
- **World Coordinate Conventions**:
  - **Blender (Right-Handed, Z-Up)**: `+X = East`, `+Y = North`, `+Z = Up` (ground plane is `Z = 0`).
  - **Unity (Left-Handed, Y-Up)**: `+X = East`, `+Z = North`, `+Y = Up` (ground plane is `Y = 0`).
- **Mandatory Blender 5.3 FBX Export Settings** (verified against Blender 5.3.1 `io_scene_fbx.ExportFBX.execute`):
  ```python
  bpy.ops.export_scene.fbx(
      filepath=out_path,
      use_selection=True,
      global_scale=1.0,
      apply_scale_options="FBX_SCALE_ALL",
      axis_forward="Z",
      axis_up="Y",
      bake_space_transform=True,
      use_mesh_modifiers=True,
      mesh_smooth_type="FACE",
      add_leaf_bones=False,
      path_mode="COPY",
      embed_textures=True,
  )
  ```
- **Verified Exact Mapping**:
  1. Blender `axis_conversion(to_forward='Z', to_up='Y')` maps `(X_b, Y_b, Z_b) -> (-X_b, Z_b, Y_b)` in RH FBX.
  2. Unity FBX Importer (default RH -> LH conversion negating X) maps FBX `(-X_b, Z_b, Y_b)` to Unity **`(X_u, Y_u, Z_u) = (+X_b, +Z_b, +Y_b)`**.
  3. **Result**:
     - `X_unity == +X_blender` (East/West preserved, zero mirror!)
     - `Z_unity == +Y_blender` (North/South preserved, zero 180° flip!)
     - `Y_unity == +Z_blender` (Height preserved!)
     - Imported Unity root transform has `position = (0,0,0)`, `rotation = (0,0,0)`, `localScale = (1,1,1)`.
     - All 2D ground coordinates `[x, z]` in `replay_trace.jsonl` and `RoomManifest.json` equal Blender `(X, Y)` directly!
- **Unity Built-in RP Material Rule**:
  - Blender materials MUST use Principled BSDF (`n.type == "BSDF_PRINCIPLED"`) with explicit `Base Color`, `Roughness`, `Metallic`, and optional `Emission Color`/`Emission Strength` (e.g. for bedside memory card glow & door lamps), exporting cleanly to Unity Built-in `Standard` shader (ZERO URP/HDRP shaders, ZERO pink materials!).

### 4.2 Architectural Cutaway & Multi-Floor Standards
| Architectural Parameter | Value (meters) | Notes |
| :--- | :---: | :--- |
| Overall Single-Floor Footprint | `49.60 × 19.40` | `X ∈ [-24.8, +24.8]`, `Z ∈ [-8.0, +11.4]` (2.56:1 fits 16:9 diorama viewport cleanly between top & bottom HUD) |
| Floor Slab Thickness | `0.20` | `Y ∈ [-0.20, 0.00]`; top walk surface is strictly `Y = 0.00` |
| Exterior Cutaway Wall Height | `1.55` | Plaster cream `#F3EDE2` with darker matte charcoal-warm top cut cap `#8E857A` |
| Interior Partition Cutaway Height | `1.35` | Clean architectural section cut; preserves unobstructed 38°–45° orthographic sightlines |
| Wall Thickness | `0.18` | Centered on shared room boundaries; inner usable room clear bounds inset by `0.09m` |
| Resident Room Door Clear Width | `1.10` | Wheelchair accessible (JGJ 450-2018); full-height open cut to `1.35m` |
| Public Pavilion Opening Width | `2.20` | Wide framed archways (`nurse_station <-> dining_room <-> activity_room`) |
| Exterior Window Bays | sill `0.55`, top `1.45` | Placed on outer N/S/E/W facades so warm directional sunlight casts soft interior floor pools |
| Corridor Width | `2.60` | `Z ∈ [-1.30, +1.30]` across East & West wings |
| Corridor Dual Handrails | heights `0.75` & `0.95` | Warm oak rail (`Ø 0.04m`), standoff `0.06m` from corridor walls (`Z = ±1.22`), segmented cleanly at doors |
| Corridor Night Footlights | height `0.30`, spacing `3.60` | Recessed warm-amber wall washers (`2700K`) along corridor baseboards |
| Multi-Floor Stack Height (`floor_height_m`) | `3.20` | Floor `f` sits at `Y_base = f * 3.20` in exploded/stacked Regime 2 mode (`floor_index`: `0=1F`, `1=2F`, `2=3F`) |

### 4.3 Complete Zero-Overlap Floor Plan Bounding Boxes (`floor_index = 0`)
Every room is defined in Unity world meters `(x_min, x_max, z_min, z_max)` (= Blender `(X_min, X_max, Y_min, Y_max)`). Adjacent rooms share exact boundary planes with **0.00m overlap**.

#### Central Hub (`X ∈ [-6.4, +6.4]`)
| `room_id` | `porbeagle_node_id` | Display Name (ZH) | `room_type` | `wing` | Bounds `[x_min, x_max, z_min, z_max]` | Size (m) | Center `[x, z]` | Primary Door `[x, z]` |
| :--- | :--- | :--- | :--- | :--- | :--- | :---: | :---: | :---: |
| `nurse_station` | `nurse_station` | 中央护士站 | `nurse_station` | `central` | `[-6.4, 6.4, -3.0, 3.0]` | `12.8 × 6.0` | `[0.0, 0.0]` | `[0.0, 0.0]` (open atrium) |
| `dining_room` | `dining_room` | 暖光餐厅 | `dining_hall` | `central` | `[-6.4, 1.2, 3.0, 11.4]` | `7.6 × 8.4` | `[-2.6, 7.2]` | `[-2.2, 3.0]` (S), `[1.2, 7.2]` (E) |
| `activity_room` | `activity_room` | 活动与影音室 | `activity_cinema` | `central` | `[1.2, 6.4, 3.0, 11.4]` | `5.2 × 8.4` | `[3.8, 7.2]` | `[1.2, 7.2]` (W) |
| `utility_room` | `utility_room` | 配药与护理配给室 | `utility` | `central` | `[-6.4, 0.0, -8.0, -3.0]` | `6.4 × 5.0` | `[-3.2, -5.5]` | `[-3.2, -3.0]` (N) |
| `assisted_bath` | `utility_room` | 无障碍助浴间 | `assisted_bath` | `central` | `[0.0, 6.4, -8.0, -3.0]` | `6.4 × 5.0` | `[3.2, -5.5]` | `[3.2, -3.0]` (N) |

#### East Wing (`X ∈ [+6.4, +24.8]`, Double-Loaded Corridor)
| `room_id` | `porbeagle_node_id` | Display Name | `room_type` | Capacity | Bounds `[x_min, x_max, z_min, z_max]` | Center `[x, z]` | Door `[x, z]` |
| :--- | :--- | :--- | :--- | :---: | :--- | :---: | :---: |
| `corridor_east` | `nurse_station` | 东翼连廊 | `corridor` | — | `[6.4, 24.8, -1.3, 1.3]` | `[15.6, 0.0]` | `[6.4, 0.0]` |
| `R101` | `R101` | R101 双人间 | `resident_double` | 2 | `[6.4, 10.4, -6.3, -1.3]` | `[8.4, -3.8]` | `[8.4, -1.3]` |
| `R102` | `R102` | R102 双人间 | `resident_double` | 2 | `[6.4, 10.4, 1.3, 6.3]` | `[8.4, 3.8]` | `[8.4, 1.3]` |
| `R103` | `R103` | R103 双人间 | `resident_double` | 2 | `[10.4, 14.4, -6.3, -1.3]` | `[12.4, -3.8]` | `[12.4, -1.3]` |
| `R104` | `R104` | R104 双人间 | `resident_double` | 2 | `[10.4, 14.4, 1.3, 6.3]` | `[12.4, 3.8]` | `[12.4, 1.3]` |
| `R105` | `R105` | R105 双人间 | `resident_double` | 2 | `[14.4, 18.4, -6.3, -1.3]` | `[16.4, -3.8]` | `[16.4, -1.3]` |
| `R106` | `R106` | R106 双人间 | `resident_double` | 2 | `[14.4, 18.4, 1.3, 6.3]` | `[16.4, 3.8]` | `[16.4, 1.3]` |
| `R107` | `R107` | R107 单人间 | `resident_single` | 1 | `[18.4, 21.6, -6.3, -1.3]` | `[20.0, -3.8]` | `[20.0, -1.3]` |
| `R108` | `R108` | R108 单人间 | `resident_single` | 1 | `[18.4, 21.6, 1.3, 6.3]` | `[20.0, 3.8]` | `[20.0, 1.3]` |
| `R109` | `R109` | R109 单人间 | `resident_single` | 1 | `[21.6, 24.8, -6.3, -1.3]` | `[23.2, -3.8]` | `[23.2, -1.3]` |
| `sunroom_east` | `R108` | 东翼阳光花角 | `lounge_alcove` | — | `[21.6, 24.8, 1.3, 6.3]` | `[23.2, 3.8]` | `[23.2, 1.3]` |

#### West Wing (`X ∈ [-24.8, -6.4]`, Exact X-Mirror of East Wing)
| `room_id` | `porbeagle_node_id` | Display Name | `room_type` | Capacity | Bounds `[x_min, x_max, z_min, z_max]` | Center `[x, z]` | Door `[x, z]` |
| :--- | :--- | :--- | :--- | :---: | :--- | :---: | :---: |
| `corridor_west` | `nurse_station` | 西翼连廊 | `corridor` | — | `[-24.8, -6.4, -1.3, 1.3]` | `[-15.6, 0.0]` | `[-6.4, 0.0]` |
| `R201` | `R201` | R201 双人间 | `resident_double` | 2 | `[-10.4, -6.4, -6.3, -1.3]` | `[-8.4, -3.8]` | `[-8.4, -1.3]` |
| `R202` | `R202` | R202 双人间 | `resident_double` | 2 | `[-10.4, -6.4, 1.3, 6.3]` | `[-8.4, 3.8]` | `[-8.4, 1.3]` |
| `R203` | `R203` | R203 双人间 | `resident_double` | 2 | `[-14.4, -10.4, -6.3, -1.3]` | `[-12.4, -3.8]` | `[-12.4, -1.3]` |
| `R204` | `R204` | R204 双人间 | `resident_double` | 2 | `[-14.4, -10.4, 1.3, 6.3]` | `[-12.4, 3.8]` | `[-12.4, 1.3]` |
| `R205` | `R205` | R205 双人间 | `resident_double` | 2 | `[-18.4, -14.4, -6.3, -1.3]` | `[-16.4, -3.8]` | `[-16.4, -1.3]` |
| `R206` | `R206` | R206 双人间 | `resident_double` | 2 | `[-18.4, -14.4, 1.3, 6.3]` | `[-16.4, 3.8]` | `[-16.4, 1.3]` |
| `R207` | `R207` | R207 单人间 | `resident_single` | 1 | `[-21.6, -18.4, -6.3, -1.3]` | `[-20.0, -3.8]` | `[-20.0, -1.3]` |
| `R208` | `R208` | R208 单人间 | `resident_single` | 1 | `[-21.6, -18.4, 1.3, 6.3]` | `[-20.0, 3.8]` | `[-20.0, 1.3]` |
| `R209` | `R209` | R209 单人间 | `resident_single` | 1 | `[-24.8, -21.6, -6.3, -1.3]` | `[-23.2, -3.8]` | `[-23.2, -1.3]` |
| `sunroom_west` | `R208` | 西翼阳光书角 | `lounge_alcove` | — | `[-24.8, -21.6, 1.3, 6.3]` | `[-23.2, 3.8]` | `[-23.2, 1.3]` |

### 4.4 Furniture & Interaction Anchor Slot Conventions
For any resident room centered at `(cx, cz)`, let `s = +1` for North rooms (`R102, R104, R106, R108, R202, R204, R206, R208`; window at `+Z`, door at `-Z`) and `s = -1` for South rooms (`R101, R103, R105, R107, R109, R201, R203, R205, R207, R209`; window at `-Z`, door at `+Z`). World anchor = `(cx + dx, y, cz + dz)`:

| Anchor Type (`slot_id`) | Double Room (`4.0 × 5.0m`) `[dx, y, dz]` | Single Room (`3.2 × 5.0m`) `[dx, y, dz]` | Purpose / Unity Binding |
| :--- | :--- | :--- | :--- |
| `bed_0` | `[-1.15, 0.0, s * 0.95]` | `[-0.45, 0.0, s * 0.95]` | Resident bed 0 (head toward exterior window) |
| `nightstand_0` | `[-0.35, 0.0, s * 1.55]` | `[+0.45, 0.0, s * 1.45]` | Beside bed 0 |
| `memory_card_stand_0` | `[-0.35, 0.62, s * 1.55]` | `[+0.45, 0.62, s * 1.45]` | Dedicated emissive sub-mesh `MemoryCard_Glow_0` (lights warm amber/sage when `memory_card_lit=true`) |
| `call_bell_0` | `[-0.42, 0.62, s * 1.42]` | `[+0.38, 0.62, s * 1.32]` | Bedside call-bell ripple anchor |
| `bed_1` | `[+1.15, 0.0, s * 0.95]` | *(none)* | Resident bed 1 |
| `nightstand_1` | `[+0.35, 0.0, s * 1.55]` | *(none)* | Beside bed 1 |
| `memory_card_stand_1` | `[+0.35, 0.62, s * 1.55]` | *(none)* | Dedicated emissive sub-mesh `MemoryCard_Glow_1` |
| `call_bell_1` | `[+0.42, 0.62, s * 1.42]` | *(none)* | Bedside call-bell ripple anchor |
| `chair_0` | `[-1.25, 0.0, -s * 1.05]` | `[+0.85, 0.0, -s * 0.85]` | Daytime passive-idle / seated visit chair |
| `chair_1` | `[+1.25, 0.0, -s * 1.05]` | *(none)* | Second resident seated chair |
| `wheelchair_park` | `[0.00, 0.0, -s * 1.65]` | `[-0.85, 0.0, -s * 1.55]` | Wheelchair / walker parking bay |
| `caregiver_stand_0` | `[-0.35, 0.0, s * 0.40]` | `[+0.40, 0.0, s * 0.35]` | Caregiver bedside stance for resident 0 |
| `caregiver_stand_1` | `[+0.35, 0.0, s * 0.40]` | *(none)* | Caregiver bedside stance for resident 1 |
| `door_lamp` | `[+0.75, 1.25, -s * 2.59]` | `[+0.72, 1.25, -s * 2.59]` | Corridor-side status lamp (`off` / amber `call_bell` / terracotta `critical_bell` / sage `proactive_round`) |
| `room_plaque` | `[-0.75, 1.15, -s * 2.59]` | `[-0.72, 1.15, -s * 2.59]` | Crisp architectural room number plaque facing corridor |

#### Public Room Special Anchors
- **`dining_room` tables (`T1..T5`)**:
  - `T1: [-4.4, 0.0, 5.2]`, `T2: [-1.0, 0.0, 5.2]`, `T3: [-4.4, 0.0, 9.2]`, `T4: [-1.0, 0.0, 9.2]`, `T5: [-2.7, 0.0, 7.2]` (round table radius `0.65m`, seat ring radius `0.95m`).
- **`nurse_station` hub**:
  - `counter_center: [0.0, 0.0, -0.9]` (`4.4m × 1.2m` curved warm birch desk), `med_cart_bay: [-4.6, 0.0, -1.6]`, `nursing_cart_bay: [+4.6, 0.0, -1.6]`, `elevator_core: [-5.5, 0.0, 2.2]` (Regime 2 multi-floor hook), `cg_idle_0..6` spaced along `[-2.4..+2.4, 0.0, -1.8]`.
- **`activity_room`**:
  - `tv_wall: [3.8, 0.0, 10.8]`, `lounge_sofa: [3.8, 0.0, 7.8]`, `tea_table: [3.8, 0.0, 9.2]`, `bookshelf: [5.8, 0.0, 5.6]`, `activity_seat_0..7` arranged facing `tv_wall` / `tea_table`.
- **`assisted_bath`**:
  - `assisted_tub: [3.6, 0.0, -6.2]`, `dressing_bench: [1.3, 0.0, -5.2]`, `wheelchair_park: [1.5, 0.0, -3.8]`.
- **`utility_room`**:
  - `med_cabinet: [-5.4, 0.0, -6.8]`, `linen_rack: [-1.4, 0.0, -6.8]`, `prep_counter: [-3.2, 0.0, -5.5]`.

### 4.5 Corridor-Safe Transit Polyline Rule (Zero Wall Clipping)
When an agent moves from node `u` to node `v` with transit progress $\alpha \in [0, 1]$ (`1 - remaining_transit_min / total_transit_min`), BOTH Python (`replay_trace.jsonl` exporter) and Unity (`World` locomotion fallback) compute `world_pos [x, z]` along the piecewise-linear orthogonal polyline:
1. Start inside `u` -> `u.door_pos`
2. Step perpendicularly onto corridor spine `Z = 0.0` (for wing rooms `R1xx`/`R2xx`: `(u.door_pos.x, 0.0)`; for central pavilions: pass through `(u.door_pos.x, 0.0)` inside `nurse_station`; for `dining_room <-> activity_room`: pass directly through archway `(1.2, 7.2)`)
3. Walk along spine `(u.door_pos.x, 0.0) -> (v.door_pos.x, 0.0)`
4. Step perpendicularly into `v.door_pos` -> target slot inside `v`.
- `facing_deg` during transit aligns smoothly to the active polyline segment heading (`atan2(dx, dz) * 180 / pi`, normalized to `[0, 360)`).

### 4.6 `RoomManifest.json` File Schema
- Exported by `blender-artist` to `Assets/QingHeCareHome/Art/RoomManifest.json` (and mirrored to `porbeagle/outputs/unity_bridge/RoomManifest.json` or shared path so Python and Unity verify identical bounds).
- Loaded by Unity `World` scene assembler at startup to position cutaway architecture, interactive room hover colliders, room plaques, door lamps, bedside memory card glow references, and character anchors.

```json
{
  "schema_version": "1.0.0",
  "units": "meters",
  "coordinate_system": "unity_left_handed_y_up",
  "blender_export_axes": {
    "axis_forward": "Z",
    "axis_up": "Y",
    "bake_space_transform": true,
    "global_scale": 1.0
  },
  "architecture": {
    "footprint_bounds": { "x_min": -24.8, "x_max": 24.8, "z_min": -8.0, "z_max": 11.4 },
    "wall_thickness_m": 0.18,
    "interior_wall_height_m": 1.35,
    "exterior_wall_height_m": 1.55,
    "floor_slab_thickness_m": 0.20,
    "floor_height_m": 3.20,
    "corridor_handrail_heights_m": [0.75, 0.95]
  },
  "floors": [
    {
      "floor_index": 0,
      "floor_code": "1F",
      "label_zh": "一层综合照护区",
      "regime2_acuity_tier": "independent",
      "y_offset_m": 0.0,
      "shell_prefab_path": "Assets/QingHeCareHome/Art/Architecture/WardFloor_1F.fbx"
    }
  ],
  "rooms": [
    {
      "room_id": "R101",
      "porbeagle_node_id": "R101",
      "display_name": "R101 双人间",
      "room_type": "resident_double",
      "wing": "east",
      "floor_index": 0,
      "capacity": 2,
      "bounds": { "x_min": 6.4, "x_max": 10.4, "z_min": -6.3, "z_max": -1.3 },
      "center": [8.4, -3.8],
      "doors": [
        { "door_id": "door_main", "pos": [8.4, -1.3], "width_m": 1.10, "connects_to": "corridor_east" }
      ],
      "anchors": [
        { "slot_id": "bed_0", "asset_key": "furniture_nursing_bed", "pos": [7.25, 0.0, -4.75], "facing_deg": 0.0 },
        { "slot_id": "nightstand_0", "asset_key": "furniture_nightstand", "pos": [8.05, 0.0, -5.35], "facing_deg": 0.0 },
        { "slot_id": "memory_card_stand_0", "asset_key": "prop_memory_card_stand", "pos": [8.05, 0.62, -5.35], "facing_deg": 0.0, "emissive_mesh": "MemoryCard_Glow_0" },
        { "slot_id": "call_bell_0", "asset_key": "prop_call_bell", "pos": [7.98, 0.62, -5.22], "facing_deg": 0.0 },
        { "slot_id": "bed_1", "asset_key": "furniture_nursing_bed", "pos": [9.55, 0.0, -4.75], "facing_deg": 0.0 },
        { "slot_id": "nightstand_1", "asset_key": "furniture_nightstand", "pos": [8.75, 0.0, -5.35], "facing_deg": 0.0 },
        { "slot_id": "memory_card_stand_1", "asset_key": "prop_memory_card_stand", "pos": [8.75, 0.62, -5.35], "facing_deg": 0.0, "emissive_mesh": "MemoryCard_Glow_1" },
        { "slot_id": "call_bell_1", "asset_key": "prop_call_bell", "pos": [8.82, 0.62, -5.22], "facing_deg": 0.0 },
        { "slot_id": "chair_0", "asset_key": "furniture_armchair", "pos": [7.15, 0.0, -2.75], "facing_deg": 45.0 },
        { "slot_id": "chair_1", "asset_key": "furniture_armchair", "pos": [9.65, 0.0, -2.75], "facing_deg": 315.0 },
        { "slot_id": "wheelchair_park", "asset_key": "prop_wheelchair", "pos": [8.40, 0.0, -2.15], "facing_deg": 180.0 },
        { "slot_id": "caregiver_stand_0", "asset_key": null, "pos": [8.05, 0.0, -4.20], "facing_deg": 270.0 },
        { "slot_id": "caregiver_stand_1", "asset_key": null, "pos": [8.75, 0.0, -4.20], "facing_deg": 90.0 },
        { "slot_id": "door_lamp", "asset_key": "prop_door_lamp", "pos": [9.15, 1.25, -1.21], "facing_deg": 0.0, "emissive_mesh": "DoorLamp_Bulb" },
        { "slot_id": "room_plaque", "asset_key": "prop_room_plaque", "pos": [7.65, 1.15, -1.21], "facing_deg": 0.0 }
      ]
    }
  ],
  "asset_catalog": {
    "furniture_nursing_bed": "Assets/QingHeCareHome/Art/Furniture/NursingBed.fbx",
    "furniture_nightstand": "Assets/QingHeCareHome/Art/Furniture/Nightstand.fbx",
    "prop_memory_card_stand": "Assets/QingHeCareHome/Art/Props/MemoryCardStand.fbx",
    "prop_call_bell": "Assets/QingHeCareHome/Art/Props/CallBell.fbx",
    "prop_door_lamp": "Assets/QingHeCareHome/Art/Props/DoorLamp.fbx",
    "prop_room_plaque": "Assets/QingHeCareHome/Art/Props/RoomPlaque.fbx",
    "prop_wheelchair": "Assets/QingHeCareHome/Art/Props/Wheelchair.fbx",
    "prop_walker": "Assets/QingHeCareHome/Art/Props/Walker.fbx",
    "furniture_armchair": "Assets/QingHeCareHome/Art/Furniture/Armchair.fbx",
    "furniture_dining_table": "Assets/QingHeCareHome/Art/Furniture/DiningTable.fbx",
    "furniture_dining_chair": "Assets/QingHeCareHome/Art/Furniture/DiningChair.fbx",
    "furniture_lounge_sofa": "Assets/QingHeCareHome/Art/Furniture/LoungeSofa.fbx",
    "furniture_nurse_desk": "Assets/QingHeCareHome/Art/Furniture/NurseDesk.fbx",
    "prop_nursing_cart": "Assets/QingHeCareHome/Art/Props/NursingCart.fbx",
    "prop_med_cart": "Assets/QingHeCareHome/Art/Props/MedCart.fbx",
    "furniture_assisted_tub": "Assets/QingHeCareHome/Art/Furniture/AssistedTub.fbx",
    "furniture_bookshelf_tv": "Assets/QingHeCareHome/Art/Furniture/BookshelfTV.fbx",
    "prop_potted_plant": "Assets/QingHeCareHome/Art/Props/PottedPlant.fbx"
  },
  "character_catalog": {
    "res_intact_elder_f": "Assets/QingHeCareHome/Art/Characters/Res_Intact_ElderF.fbx",
    "res_intact_elder_m": "Assets/QingHeCareHome/Art/Characters/Res_Intact_ElderM.fbx",
    "res_intact_cane": "Assets/QingHeCareHome/Art/Characters/Res_Intact_Cane.fbx",
    "res_mci_walker": "Assets/QingHeCareHome/Art/Characters/Res_MCI_Walker.fbx",
    "res_dementia_wheelchair": "Assets/QingHeCareHome/Art/Characters/Res_Dementia_Wheelchair.fbx",
    "res_high_dep_bed": "Assets/QingHeCareHome/Art/Characters/Res_HighDep_Bed.fbx",
    "staff_caregiver": "Assets/QingHeCareHome/Art/Characters/Staff_Caregiver.fbx",
    "staff_caregiver_novice": "Assets/QingHeCareHome/Art/Characters/Staff_CaregiverNovice.fbx",
    "staff_nurse": "Assets/QingHeCareHome/Art/Characters/Staff_Nurse.fbx",
    "staff_supervisor": "Assets/QingHeCareHome/Art/Characters/Staff_Supervisor.fbx",
    "visitor_family": "Assets/QingHeCareHome/Art/Characters/Visitor_Family.fbx"
  }
}
```

### 4.7 Synchronized Palette Tokens (Blender Diorama × Swiss-Paper HUD)
| Role | Hex | Usage |
| :--- | :---: | :--- |
| Warm Plaster Cutaway Wall | `#F3EDE2` | Interior/exterior walls |
| Warm Paper HUD Surface | `#FAF8F4` | Floating capsule bar (~92% alpha), right drawer, bottom data bar |
| Warm Grey Hairline Stroke | `#E4DFD5` | 1px UI borders & table rules |
| Warm Birch / Oak Wood | `#D9BE9B` | Floors, handrails, dining tables, nurse station counter |
| Deep Slate-Green Ink | `#1F2A28` | Primary UI typography & room plaques |
| Secondary Muted Ink | `#64706C` | Secondary labels & subtitles |
| Accent 1 — Sage Green | `#3D7A63` | Person-centered care, proactive round, Direction A positive delta, bed/sofa upholstery (`#5A8A76`) |
| Accent 2 — Terracotta Warm Orange | `#C96D3B` | Call bell, RTC alert, bedside memory card warm glow, accent blankets (`#C97A53`) |
| Accent 3 — Muted Slate Indigo | `#4A607A` | Caregiver/nursing uniforms (`#5A728A`), Baseline comparison line, Regime 2 controls |

---

## 5. Cross-End Ownership & Phase 5 Acceptance Checklist

| Team / Worker | Owned Paths | Contract Dependencies |
| :--- | :--- | :--- |
| **Codex Task A** (`porbeagle` Python) | `porbeagle/src/`, `porbeagle/tests/`, `porbeagle/outputs/{unity_bridge,qoder_dreams}/` | Implements §0.2 Regime 2 config hook, §1 `replay_trace.jsonl` exporter, §2 FastAPI+WS `127.0.0.1:8765`, §3 `qoder_dream.py` + CoW artifacts. Preserves `|4-bucket - 480.0| < 1e-9` and 100% `pytest -v`. |
| **Codex Task B** (Unity Core/Bridge/Sim) | `Assets/QingHeCareHome/Scripts/{Core,Bridge,Simulation}/` | Implements pure C# DTOs (§1–§4), `ABMReplayLoader`, thread-safe `ABMLiveClient`, `QoderDreamStore`, offline fallback simulator. `<= 350` lines/file, 0 single-line compression, 0 compile errors. |
| **`blender-artist`** | `porbeagle/tools/blender_assets/`, `Assets/QingHeCareHome/Art/` | Generates all FBX models using §4.1 verified Blender 5.3 export flags + §4.3 exact zero-overlap room geometry + §4.6 `RoomManifest.json`. Built-in Standard Shader only. |
| **`unity-ui-artist`** | `Assets/QingHeCareHome/Scripts/{World,UI}/`, `Assets/QingHeCareHome/UI/`, `Assets/QingHeCareHome/Scenes/QingHeCareHome.unity` | Consumes ONLY `Core` DTOs, `Bridge` events, and `RoomManifest.json`. Implements warm directional day/night lighting, 38°–45° orthographic 3/4 camera, Swiss-Paper HUD (§4.7 palette), ZERO `OnGUI`. |
| **`architect`** (Verifier) | `porbeagle/docs/bridge_contract.md` (mirrored to `Assets/QingHeCareHome/Docs/bridge_contract.md`) | Audits conservation math, blinding compliance, zero-overlap coordinates, schema parity, and Unity compile/runtime verification in Phase 5. |
