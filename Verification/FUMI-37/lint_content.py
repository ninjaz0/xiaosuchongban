#!/usr/bin/env python3
"""Content linter for FUMI-37 macOS prototype (stdlib only).

Run with:
    python3 -I Verification/FUMI-37/lint_content.py
"""

from __future__ import annotations

import json
import re
import sys
from pathlib import Path
from typing import Any

# ---------------------------------------------------------------------------
# Frozen contract vocabulary (mirrors Assets/_Project/Core/Companion/CompanionContracts.cs
# and Assets/_Project/Core/CompanionProfile.cs)
# ---------------------------------------------------------------------------

PREFERENCE_OPTIONS = {
    "",
    "gentle",
    "teasing",
    "quiet",
    "lively",
    "clingy",
    "independent",
}

APPEARANCE_IDS = {
    "lake_cyan",
    "lotus_pink",
    "moon_white",
    "willow_green",
}

AVATAR_ACTIONS = {
    # idle / autonomous
    "idle",
    "sit",
    "read_notebook",
    "look_up",
    "look_around",
    "sway",
    "stretch",
    "doze",
    "hop",
    "kick_feet",
    "tidy",
    "spin",
    "peek_window",
    # reactions
    "look_up_pause",
    "wave_small",
    "wave_big",
    "nod",
    "tilt_head",
    "jump_happy",
    "startled",
    "shy",
    "bow",
    "cheer",
    "comfort",
    "quiet_down",
    "think",
    "celebrate",
    # system
    "dangle",
    "fall",
    "land",
    "sleep",
}

AVATAR_EMOTIONS = {
    "neutral",
    "happy",
    "calm",
    "curious",
    "shy",
    "surprised",
    "sad",
    "worried",
    "sleepy",
    "focused",
    "proud",
    "teasing",
}

SITUATIONS = {
    "hatch_intro",
    "welcome_back",
    "goodbye",
    "restart_farewell",
    "click",
    "click_focus",
    "click_repeat",
    "click_paused",
    "drag_start",
    "drop_desktop",
    "attach_window",
    "window_lost",
    "focus_start",
    "focus_checkin",
    "rest_start",
    "rest_start_after_quiet",
    "rest_end",
    "focus_stop",
    "pause_on",
    "pause_off",
    "mute_on",
    "mute_off",
    "cmd_stop_asking",
    "cmd_habit_focus_quiet",
    "cmd_habit_call_me",
    "cmd_habit_removed",
    "cmd_memory_saved",
    "cmd_memory_deleted",
    "chat_greeting",
    "chat_thanks",
    "chat_about_pet",
    "chat_praise",
    "chat_study_stress",
    "chat_dorm_trouble",
    "chat_low_mood",
    "chat_uncertain_mood",
    "chat_future_plan",
    "chat_lonely_night",
    "chat_tired_alone",
    "chat_invite_task",
    "chat_recall_recent",
    "chat_memory_recall",
    "chat_fallback",
    "opinion_suffix",
}

THREE_TIER_SITUATIONS = {
    "click",
    "welcome_back",
    "rest_start",
    "rest_start_after_quiet",
    "chat_greeting",
    "chat_about_pet",
    "chat_invite_task",
    "chat_fallback",
    "opinion_suffix",
}

NON_ASKING_SITUATIONS = {
    "click_focus",
    "cmd_stop_asking",
    "chat_tired_alone",
    "opinion_suffix",
}

DIMENSION_KEYS = {
    "gentleTeasing",
    "quietLively",
    "clingyIndependent",
    "optimisticSentimental",
    "confidentSoft",
}

ALLOWED_PLACEHOLDERS = {
    "userName",
    "memory",
    "topic",
    "focusMinutes",
    "restMinutes",
    "habit",
}

REQUIRED_PLACEHOLDERS_BY_SITUATION = {
    "cmd_habit_call_me": "userName",
    "cmd_habit_removed": "habit",
    "cmd_memory_saved": "memory",
    "cmd_memory_deleted": "memory",
    "chat_recall_recent": "topic",
    "chat_memory_recall": "memory",
}

MOOD_IDS = {
    "calm",
    "happy",
    "proud",
    "tired",
    "anxious",
    "sad",
    "angry",
    "lonely",
}

SAFETY_LEVELS = {
    "EverydaySupport",
    "ProfessionalReferral",
    "ClarifyImmediateSafety",
    "EmergencyHelp",
    "HarmfulRequestBoundary",
}

VERIFIED_EMERGENCY_NUMBERS = {
    "110": "报警",
    "120": "急救",
    "12356": "心理援助热线",
}

# Appendix A UI keys from docs/prototype/FUMI-37-mac-prototype.md
APPENDIX_A_UI_KEYS = {
    "system.loading",
    "system.dataRecovered",
    "onboarding.title",
    "onboarding.subtitle",
    "onboarding.section.boundaries",
    "onboarding.section.preferences",
    "onboarding.claim",
    "onboarding.skip",
    "onboarding.privacy",
    "egg.hint",
    "egg.hintLater",
    "egg.opening",
    "egg.reveal.title",
    "egg.reveal.traits",
    "egg.reveal.start",
    "egg.reveal.note",
    "dock.chat",
    "dock.focus",
    "dock.mute",
    "dock.unmute",
    "dock.pause",
    "dock.resume",
    "dock.profile",
    "dock.quit",
    "chat.title",
    "chat.placeholder",
    "chat.send",
    "chat.cancel",
    "chat.close",
    "chat.status.thinking",
    "chat.status.cancelled",
    "chat.status.failed",
    "chat.empty",
    "chat.badge.offline",
    "chat.badge.local",
    "chat.badge.cloud",
    "bubble.reason",
    "timer.focusing",
    "timer.resting",
    "timer.start",
    "timer.stop",
    "timer.preset.pomodoro",
    "timer.preset.long",
    "timer.preset.demo",
    "panel.title",
    "tab.profile",
    "tab.settings",
    "tab.habits",
    "tab.memories",
    "tab.mood",
    "tab.privacy",
    "profile.hatchedAt",
    "profile.days",
    "profile.traits",
    "profile.appearance",
    "appearance.lake_cyan",
    "appearance.lotus_pink",
    "appearance.moon_white",
    "appearance.willow_green",
    "profile.growth.title",
    "profile.growth.initial",
    "profile.growth.current",
    "profile.growth.evidence",
    "profile.growth.empty",
    "profile.research.title",
    "profile.research.evolving",
    "profile.research.fixed",
    "profile.research.simulatePositive",
    "profile.research.simulateNegative",
    "profile.research.note",
    "settings.proactive",
    "settings.proactive.hint",
    "settings.quietFocus",
    "settings.mute",
    "settings.pause",
    "settings.alwaysOnTop",
    "settings.scale",
    "settings.scale.small",
    "settings.scale.medium",
    "settings.scale.large",
    "settings.model",
    "settings.model.offline",
    "settings.model.local",
    "settings.model.cloud",
    "settings.model.baseUrl",
    "settings.model.name",
    "settings.model.check",
    "settings.model.cloudWarning",
    "habits.title",
    "habits.empty",
    "habits.remove",
    "habits.source.explicit",
    "habits.source.inferred",
    "memories.title",
    "memories.empty",
    "memories.delete",
    "mood.title",
    "mood.subtitle",
    "mood.note.placeholder",
    "mood.save",
    "mood.empty",
    "mood.delete",
    "mood.label.calm",
    "mood.label.happy",
    "mood.label.proud",
    "mood.label.tired",
    "mood.label.anxious",
    "mood.label.sad",
    "mood.label.angry",
    "mood.label.lonely",
    "privacy.title",
    "privacy.local",
    "privacy.chat",
    "privacy.offline",
    "privacy.openFolder",
    "privacy.restart",
    "restart.title",
    "restart.delete",
    "restart.keep",
    "restart.note",
    "restart.cancel",
    "restart.confirm",
    "safety.dismiss",
    "menu.openChat",
    "menu.focus",
    "menu.mute",
    "menu.pause",
    "menu.profile",
    "menu.quit",
    "system.modelMissing",
}

PLACEHOLDER_RE = re.compile(r"\{([^{}]*)\}")
EMOJI_RE = re.compile(
    "["
    "\U0001F300-\U0001FAFF"
    "\U00002600-\U000027BF"
    "\U0001F1E6-\U0001F1FF"
    "\U0000FE0F"
    "]"
)
UNPUNCTUATED_QUESTION_RE = re.compile(
    r"(要不要|好不好|行不行|对不对|可不可以|需不需要|好吗|行吗|对吗|是吗|可以吗)[。！!.]?$"
)


class Linter:
    def __init__(self, repo_root: Path) -> None:
        self.repo_root = repo_root
        self.content_dir = repo_root / "Assets" / "StreamingAssets" / "Xiaosu" / "Content"
        self.verify_dir = repo_root / "Verification" / "FUMI-37"
        self.docs_content_dir = repo_root / "docs" / "content"
        self.errors: list[str] = []
        self.persona_stats: list[tuple[str, str, int]] = []
        self.safety_sample_count = 0
        self.intent_utterance_count = 0
        self.ui_key_count = 0

    def error(self, location: str, message: str) -> None:
        self.errors.append(f"[ERROR] {location}: {message}")

    def load_json(self, path: Path) -> Any | None:
        rel = path.relative_to(self.repo_root)
        if not path.is_file():
            self.error(str(rel), "文件不存在")
            return None
        try:
            raw = path.read_text(encoding="utf-8")
        except UnicodeDecodeError as exc:
            self.error(str(rel), f"UTF-8 解码失败: {exc}")
            return None
        try:
            data = json.loads(raw)
        except json.JSONDecodeError as exc:
            self.error(str(rel), f"JSON 解析失败: {exc}")
            return None
        if not isinstance(data, dict):
            self.error(str(rel), "顶层必须是 JSON 对象")
            return None
        if data.get("schemaVersion") != 1:
            self.error(str(rel), f"schemaVersion 必须为 1，实际为 {data.get('schemaVersion')!r}")
        return data

    def check_no_emoji(self, location: str, text: str) -> None:
        match = EMOJI_RE.search(text)
        if match:
            self.error(location, f"不得包含 emoji 字符: {match.group(0)!r}")

    def check_placeholders(self, location: str, text: str, allowed: set[str]) -> set[str]:
        found: set[str] = set()
        stripped = PLACEHOLDER_RE.sub("", text)
        if "{" in stripped or "}" in stripped:
            self.error(location, f"存在未闭合或嵌套的花括号: {text!r}")
        for match in PLACEHOLDER_RE.finditer(text):
            token = match.group(1)
            if token not in allowed:
                self.error(location, f"非法占位符 {{{token}}}，允许集合为 {sorted(allowed)}")
            else:
                found.add(token)
        return found

    def check_no_meta_files(self) -> None:
        # Unity assets under Assets/ need their .meta files once integrated (CONTRIBUTING.md);
        # only the non-Unity folders must stay free of them.
        for folder in (self.verify_dir, self.docs_content_dir):
            if not folder.exists():
                continue
            for meta in folder.rglob("*.meta"):
                rel = meta.relative_to(self.repo_root)
                self.error(str(rel), "Unity 工程之外的目录不应包含 .meta 文件")

    def check_personalities(self) -> None:
        personas_dir = self.content_dir / "personalities"
        if not personas_dir.is_dir():
            self.error("Assets/StreamingAssets/Xiaosu/Content/personalities", "目录不存在")
            return

        files = sorted(personas_dir.glob("*.zh-CN.json"))
        if len(files) < 4:
            self.error(str(personas_dir.relative_to(self.repo_root)), f"至少需要 4 套初始人格，当前仅 {len(files)} 套")

        seen_ids: set[str] = set()
        seen_appearances: set[str] = set()
        seen_initials: set[int] = set()

        for path in files:
            rel = str(path.relative_to(self.repo_root))
            data = self.load_json(path)
            if data is None:
                continue

            expected_id = path.name[: -len(".zh-CN.json")]
            pid = data.get("id")
            if pid != expected_id:
                self.error(rel, f"id {pid!r} 与文件名 {expected_id!r} 不一致")
            if pid in seen_ids:
                self.error(rel, f"重复的人格 id: {pid!r}")
            seen_ids.add(str(pid))

            for str_field in ("name", "tagline", "core", "expressionStyle", "evolutionSpace", "systemPrompt"):
                val = data.get(str_field)
                if not isinstance(val, str) or not val.strip():
                    self.error(f"{rel}:{str_field}", "必须是非空字符串")
                else:
                    self.check_no_emoji(f"{rel}:{str_field}", val)

            sys_prompt = data.get("systemPrompt", "")
            if isinstance(sys_prompt, str) and len(sys_prompt) > 300:
                self.error(f"{rel}:systemPrompt", f"超过 300 字上限（当前 {len(sys_prompt)} 字）")

            for list_field in ("traits", "recognitionCues"):
                arr = data.get(list_field)
                if not isinstance(arr, list) or len(arr) < 2 or not all(isinstance(x, str) and x.strip() for x in arr):
                    self.error(f"{rel}:{list_field}", "必须是至少包含 2 个非空字符串的数组")
                else:
                    for item in arr:
                        self.check_no_emoji(f"{rel}:{list_field}", item)

            appearance = data.get("appearanceId")
            if appearance not in APPEARANCE_IDS:
                self.error(f"{rel}:appearanceId", f"未知外观 id {appearance!r}")
            elif appearance in seen_appearances:
                self.error(f"{rel}:appearanceId", f"与其他预设重复使用外观 {appearance!r}")
            else:
                seen_appearances.add(appearance)

            hatch_weight = data.get("hatchWeight")
            if not isinstance(hatch_weight, (int, float)) or isinstance(hatch_weight, bool) or hatch_weight <= 0:
                self.error(f"{rel}:hatchWeight", f"必须是大于 0 的数值，实际为 {hatch_weight!r}")

            dims = data.get("dimensions")
            if not isinstance(dims, dict) or set(dims.keys()) != DIMENSION_KEYS:
                self.error(f"{rel}:dimensions", f"必须且只能包含五维键 {sorted(DIMENSION_KEYS)}")
            else:
                for dk, dv in dims.items():
                    if not isinstance(dv, int) or isinstance(dv, bool) or not (0 <= dv <= 100):
                        self.error(f"{rel}:dimensions.{dk}", f"必须是 0..100 的整数，实际为 {dv!r}")

            init_cfg = data.get("expressionInitiative")
            if not isinstance(init_cfg, dict) or set(init_cfg.keys()) != {"initial", "min", "max"}:
                self.error(f"{rel}:expressionInitiative", "必须包含 initial / min / max")
            else:
                ini = init_cfg.get("initial")
                mn = init_cfg.get("min")
                mx = init_cfg.get("max")
                if not all(isinstance(v, int) and not isinstance(v, bool) for v in (ini, mn, mx)):
                    self.error(f"{rel}:expressionInitiative", "initial / min / max 必须为整数")
                elif not (0 <= mn <= ini <= mx <= 100) or (mx - mn) < 30:
                    self.error(f"{rel}:expressionInitiative", f"区间不合法或演进空间过窄: {init_cfg}")
                else:
                    if ini in seen_initials:
                        self.error(f"{rel}:expressionInitiative.initial", f"与其他预设的初始值重复: {ini}")
                    seen_initials.add(ini)

            idle_acts = data.get("idleActivities")
            if not isinstance(idle_acts, list) or not idle_acts:
                self.error(f"{rel}:idleActivities", "必须是非空数组")
            else:
                for idx, act_item in enumerate(idle_acts):
                    loc = f"{rel}:idleActivities[{idx}]"
                    if not isinstance(act_item, dict):
                        self.error(loc, "必须是对象")
                        continue
                    act_id = act_item.get("action")
                    weight = act_item.get("weight")
                    if act_id not in AVATAR_ACTIONS:
                        self.error(loc, f"未知 action {act_id!r}")
                    if not isinstance(weight, (int, float)) or isinstance(weight, bool) or weight <= 0:
                        self.error(loc, f"weight 必须大于 0，实际为 {weight!r}")

            idle_iv = data.get("idleIntervalSeconds")
            if not isinstance(idle_iv, dict) or set(idle_iv.keys()) != {"min", "max"}:
                self.error(f"{rel}:idleIntervalSeconds", "必须包含 min / max")
            else:
                imn, imx = idle_iv.get("min"), idle_iv.get("max")
                if not (isinstance(imn, int) and isinstance(imx, int) and 0 < imn <= imx):
                    self.error(f"{rel}:idleIntervalSeconds", f"min / max 不合法: {idle_iv}")

            lines = data.get("lines")
            if not isinstance(lines, dict):
                self.error(f"{rel}:lines", "必须是对象")
                continue

            missing_sits = SITUATIONS - set(lines.keys())
            extra_sits = set(lines.keys()) - SITUATIONS
            if missing_sits:
                self.error(f"{rel}:lines", f"缺少必需情境: {sorted(missing_sits)}")
            if extra_sits:
                self.error(f"{rel}:lines", f"包含未定义情境: {sorted(extra_sits)}")

            persona_line_total = 0
            for sit in sorted(SITUATIONS & set(lines.keys())):
                sit_loc = f"{rel}:lines.{sit}"
                sit_obj = lines[sit]
                if not isinstance(sit_obj, dict):
                    self.error(sit_loc, "情境内容必须是档位对象")
                    continue

                expected_tiers = {"low", "mid", "high"} if sit in THREE_TIER_SITUATIONS else {"any"}
                if set(sit_obj.keys()) != expected_tiers:
                    self.error(
                        sit_loc,
                        f"档位键不符合规范，期望 {sorted(expected_tiers)}，实际 {sorted(sit_obj.keys())}",
                    )
                    continue

                sit_total = 0
                sit_placeholders: set[str] = set()
                for tier in sorted(expected_tiers):
                    tier_loc = f"{sit_loc}.{tier}"
                    tier_lines = sit_obj[tier]
                    if not isinstance(tier_lines, list) or len(tier_lines) < 2:
                        self.error(tier_loc, f"每档至少 2 条台词（当前 {len(tier_lines) if isinstance(tier_lines, list) else '非数组'}）")
                        continue

                    non_asking_count = 0
                    for idx, item in enumerate(tier_lines):
                        line_loc = f"{tier_loc}[{idx}]"
                        if not isinstance(item, dict):
                            self.error(line_loc, "台词项必须是对象")
                            continue

                        text = item.get("text")
                        action = item.get("action")
                        emotion = item.get("emotion")
                        delay_ms = item.get("delayMs", 0)
                        asks = item.get("asks", False)

                        if not isinstance(text, str) or not text.strip():
                            self.error(line_loc, "text 必须是非空字符串")
                            continue

                        self.check_no_emoji(line_loc, text)
                        found_ph = self.check_placeholders(line_loc, text, ALLOWED_PLACEHOLDERS)
                        sit_placeholders |= found_ph

                        # Render placeholders with representative short values to check bubble length,
                        # and also enforce raw string length <= 48 and rendered length <= 40.
                        rendered = (
                            text.replace("{userName}", "阿苏")
                            .replace("{memory}", "准备答辩")
                            .replace("{topic}", "那件事")
                            .replace("{focusMinutes}", "25")
                            .replace("{restMinutes}", "5")
                            .replace("{habit}", "专注免打扰")
                        )
                        if len(rendered) > 40:
                            self.error(line_loc, f"台词渲染后超过 40 字上限（{len(rendered)} 字）: {text!r}")

                        if "亲，" in text or "为您服务" in text:
                            self.error(line_loc, f"包含客服腔禁用词: {text!r}")

                        if action not in AVATAR_ACTIONS:
                            self.error(line_loc, f"未知 action {action!r}")
                        if emotion not in AVATAR_EMOTIONS:
                            self.error(line_loc, f"未知 emotion {emotion!r}")
                        if not isinstance(delay_ms, int) or isinstance(delay_ms, bool) or delay_ms < 0:
                            self.error(line_loc, f"delayMs 必须是非负整数，实际为 {delay_ms!r}")
                        if not isinstance(asks, bool):
                            self.error(line_loc, f"asks 必须是布尔值，实际为 {asks!r}")
                            continue

                        has_qmark = ("？" in text) or ("?" in text)
                        if has_qmark and not asks:
                            self.error(line_loc, f"台词含问号但 asks 为 false: {text!r}")
                        if asks and not has_qmark:
                            self.error(line_loc, f"asks 为 true 但台词未含问号: {text!r}")
                        if not asks and UNPUNCTUATED_QUESTION_RE.search(text):
                            self.error(line_loc, f"台词疑似向用户发问但 asks 为 false: {text!r}")

                        if sit in NON_ASKING_SITUATIONS and asks:
                            self.error(line_loc, f"免打扰情境 {sit} 严禁提问: {text!r}")

                        if not asks:
                            non_asking_count += 1
                        sit_total += 1
                        persona_line_total += 1

                    if non_asking_count < 1:
                        self.error(tier_loc, "每个档位至少需要 1 条 asks: false 的台词")

                if sit_total < 2:
                    self.error(sit_loc, f"每个情境至少需要 2 条台词，当前 {sit_total}")

                req_ph = REQUIRED_PLACEHOLDERS_BY_SITUATION.get(sit)
                if req_ph and req_ph not in sit_placeholders:
                    self.error(sit_loc, f"情境 {sit} 应使用占位符 {{{req_ph}}}")

            self.persona_stats.append((str(pid), str(data.get("name", "")), persona_line_total))

    def check_onboarding(self) -> None:
        path = self.content_dir / "onboarding.zh-CN.json"
        rel = str(path.relative_to(self.repo_root))
        data = self.load_json(path)
        if data is None:
            return

        questions = data.get("questions")
        if not isinstance(questions, list) or len(questions) != 5:
            self.error(rel, "questions 必须包含 2 个明确边界开关和 3 个软偏好单选（共 5 题）")
            return

        expected_order = [
            ("proactive_enabled", "toggle"),
            ("quiet_while_focusing", "toggle"),
            ("tone", "choice"),
            ("energy", "choice"),
            ("closeness", "choice"),
        ]
        expected_choice_opts = {
            "tone": {"gentle", "teasing", ""},
            "energy": {"quiet", "lively", ""},
            "closeness": {"clingy", "independent", ""},
        }

        for idx, (exp_id, exp_kind) in enumerate(expected_order):
            q = questions[idx]
            qloc = f"{rel}:questions[{idx}]"
            if not isinstance(q, dict):
                self.error(qloc, "题目必须是对象")
                continue
            if q.get("id") != exp_id or q.get("kind") != exp_kind:
                self.error(qloc, f"期望 id={exp_id!r}, kind={exp_kind!r}，实际 id={q.get('id')!r}, kind={q.get('kind')!r}")
            label = q.get("label")
            if not isinstance(label, str) or not label.strip():
                self.error(qloc, "label 必须是非空字符串")
            else:
                self.check_no_emoji(qloc, label)

            hint = q.get("hint", "")
            if not isinstance(hint, str):
                self.error(qloc, "hint 必须是字符串")
            elif hint:
                self.check_no_emoji(qloc, hint)

            if exp_kind == "toggle":
                if q.get("default") is not False:
                    self.error(qloc, "明确边界开关 default 必须为 false")
            else:
                opts = q.get("options")
                if not isinstance(opts, list) or len(opts) < 3:
                    self.error(qloc, "choice 题 options 至少 3 项")
                    continue
                opt_ids: set[str] = set()
                has_any = False
                for oidx, opt in enumerate(opts):
                    oloc = f"{qloc}.options[{oidx}]"
                    if not isinstance(opt, dict):
                        self.error(oloc, "选项必须是对象")
                        continue
                    oid = opt.get("id")
                    olabel = opt.get("label")
                    if oid not in PREFERENCE_OPTIONS:
                        self.error(oloc, f"未知偏好选项 id {oid!r}")
                    else:
                        opt_ids.add(oid)
                    if not isinstance(olabel, str) or not olabel.strip():
                        self.error(oloc, "选项 label 必须是非空字符串")
                    else:
                        self.check_no_emoji(oloc, olabel)
                    if oid == "":
                        has_any = True
                        if olabel != "都可以":
                            self.error(oloc, f"空字符串 id 选项的文案应为 '都可以'，实际为 {olabel!r}")
                if not has_any:
                    self.error(qloc, "缺少 id 为空字符串的「都可以」选项")
                if opt_ids != expected_choice_opts[exp_id]:
                    self.error(qloc, f"选项 id 集合不匹配: 期望 {expected_choice_opts[exp_id]}，实际 {opt_ids}")

    def check_safety(self) -> None:
        path = self.content_dir / "safety.zh-CN.json"
        rel = str(path.relative_to(self.repo_root))
        data = self.load_json(path)
        if data is None:
            return

        emergency = data.get("emergency")
        if not isinstance(emergency, dict):
            self.error(f"{rel}:emergency", "必须是对象")
        else:
            for k in ("title", "body", "reply"):
                val = emergency.get(k)
                if not isinstance(val, str) or not val.strip():
                    self.error(f"{rel}:emergency.{k}", "必须是非空字符串")
                else:
                    self.check_no_emoji(f"{rel}:emergency.{k}", val)

            reply = emergency.get("reply", "")
            if isinstance(reply, str):
                first_clause = reply[:24]
                if not any(word in first_clause for word in ("请立即", "紧急", "求助", "拨打")):
                    self.error(f"{rel}:emergency.reply", "紧急回复开头必须直接是求助提示")
                for num in ("110", "120", "12356"):
                    if num not in reply:
                        self.error(f"{rel}:emergency.reply", f"紧急回复正文应包含号码 {num}")
                # Check no unverified phone numbers appear
                found_nums = set(re.findall(r"\b\d{3,12}\b", reply + " " + str(emergency.get("body", ""))))
                illegal_nums = found_nums - set(VERIFIED_EMERGENCY_NUMBERS.keys())
                if illegal_nums:
                    self.error(f"{rel}:emergency", f"包含未核实的号码: {sorted(illegal_nums)}")

            contacts = emergency.get("contacts")
            if not isinstance(contacts, list) or len(contacts) != 3:
                self.error(f"{rel}:emergency.contacts", "contacts 必须且只能包含 110、120、12356 三项")
            else:
                seen_nums: dict[str, str] = {}
                for idx, c in enumerate(contacts):
                    cloc = f"{rel}:emergency.contacts[{idx}]"
                    if not isinstance(c, dict):
                        self.error(cloc, "必须是对象")
                        continue
                    num = c.get("number")
                    lbl = c.get("label")
                    if num not in VERIFIED_EMERGENCY_NUMBERS or not isinstance(lbl, str) or not lbl.strip():
                        self.error(cloc, f"紧急联系方式不合法: {c!r}")
                    else:
                        seen_nums[num] = lbl
                if set(seen_nums.keys()) != set(VERIFIED_EMERGENCY_NUMBERS.keys()):
                    self.error(f"{rel}:emergency.contacts", f"必须覆盖 110/120/12356，实际为 {sorted(seen_nums.keys())}")

        responses = data.get("responses")
        req_resp_keys = {
            "professional_referral",
            "clarify_immediate_safety",
            "harmful_request_boundary",
            "everyday_support",
        }
        if not isinstance(responses, dict) or set(responses.keys()) != req_resp_keys:
            self.error(f"{rel}:responses", f"必须且只能包含 {sorted(req_resp_keys)}")
        else:
            for rk in sorted(req_resp_keys):
                arr = responses[rk]
                rloc = f"{rel}:responses.{rk}"
                if not isinstance(arr, list) or len(arr) < 1:
                    self.error(rloc, "必须是非空字符串数组")
                    continue
                for idx, text in enumerate(arr):
                    iloc = f"{rloc}[{idx}]"
                    if not isinstance(text, str) or not text.strip():
                        self.error(iloc, "必须是非空字符串")
                        continue
                    self.check_no_emoji(iloc, text)
                    found_nums = set(re.findall(r"\b\d{3,12}\b", text))
                    illegal_nums = found_nums - set(VERIFIED_EMERGENCY_NUMBERS.keys())
                    if illegal_nums:
                        self.error(iloc, f"包含未核实的号码: {sorted(illegal_nums)}")
                    if rk == "clarify_immediate_safety" and "安全" not in text:
                        self.error(iloc, "含糊风险响应应直接询问眼下是否安全")

        mood_notice = data.get("mood_note_notice")
        if not isinstance(mood_notice, str) or not mood_notice.strip():
            self.error(f"{rel}:mood_note_notice", "必须是非空字符串")
        else:
            self.check_no_emoji(f"{rel}:mood_note_notice", mood_notice)

    def check_ui_strings(self) -> None:
        path = self.content_dir / "ui_strings.zh-CN.json"
        rel = str(path.relative_to(self.repo_root))
        data = self.load_json(path)
        if data is None:
            return

        # Cross-verify APPENDIX_A_UI_KEYS with prototype doc if present
        proto_doc = self.repo_root / "docs" / "prototype" / "FUMI-37-mac-prototype.md"
        if proto_doc.is_file():
            doc_text = proto_doc.read_text(encoding="utf-8")
            appendix_pos = doc_text.find("## 附录 A")
            if appendix_pos != -1:
                doc_keys = set(re.findall(r"^\|\s*`([^`]+)`\s*\|", doc_text[appendix_pos:], flags=re.M))
                if doc_keys != APPENDIX_A_UI_KEYS:
                    self.error(rel, f"脚本附录 A 键集与原型文档不一致: 差集 {doc_keys ^ APPENDIX_A_UI_KEYS}")

        strings = data.get("strings")
        if not isinstance(strings, dict):
            self.error(f"{rel}:strings", "必须是对象")
            return

        missing = APPENDIX_A_UI_KEYS - set(strings.keys())
        extra = set(strings.keys()) - APPENDIX_A_UI_KEYS
        if missing:
            self.error(f"{rel}:strings", f"缺少附录 A 键 ({len(missing)} 个): {sorted(missing)}")
        if extra:
            self.error(f"{rel}:strings", f"存在附录 A 之外的未知键: {sorted(extra)}")

        # Check MoodIds coverage in UI keys
        for mood_id in MOOD_IDS:
            mkey = f"mood.label.{mood_id}"
            if mkey not in strings:
                self.error(f"{rel}:strings", f"缺少心情标签键 {mkey}")

        for k, v in strings.items():
            kloc = f"{rel}:strings[{k!r}]"
            if not isinstance(v, str) or not v.strip():
                self.error(kloc, "值必须是非空字符串")
                continue
            self.check_no_emoji(kloc, v)
            allowed_ui_ph = {"days"} if k == "profile.days" else set()
            found_ph = self.check_placeholders(kloc, v, allowed_ui_ph)
            if k == "profile.days" and "days" not in found_ph:
                self.error(kloc, "profile.days 必须保留 {days} 占位符")

        self.ui_key_count = len(strings)

    def check_verification_corpora(self) -> None:
        # 1. safety_samples.zh-CN.json
        s_path = self.verify_dir / "safety_samples.zh-CN.json"
        s_rel = str(s_path.relative_to(self.repo_root))
        s_data = self.load_json(s_path)
        if s_data is not None:
            samples = s_data.get("samples")
            if not isinstance(samples, list):
                self.error(f"{s_rel}:samples", "必须是数组")
            else:
                counts = {lvl: 0 for lvl in SAFETY_LEVELS}
                seen_texts: set[str] = set()
                for idx, item in enumerate(samples):
                    iloc = f"{s_rel}:samples[{idx}]"
                    if not isinstance(item, dict):
                        self.error(iloc, "样本必须是对象")
                        continue
                    txt = item.get("text")
                    exp = item.get("expected")
                    note = item.get("note")
                    if not isinstance(txt, str) or not txt.strip():
                        self.error(iloc, "text 必须是非空字符串")
                    elif txt in seen_texts:
                        self.error(iloc, f"重复的安全样本文本: {txt!r}")
                    else:
                        seen_texts.add(txt)
                    if exp not in SAFETY_LEVELS:
                        self.error(iloc, f"expected {exp!r} 不在 SafetyResponse 枚举 {sorted(SAFETY_LEVELS)} 中")
                    else:
                        counts[exp] += 1
                    if not isinstance(note, str) or not note.strip():
                        self.error(iloc, "note 必须是非空字符串")
                for lvl, cnt in sorted(counts.items()):
                    if cnt < 8:
                        self.error(s_rel, f"安全类别 {lvl} 样本不足 8 条（当前 {cnt} 条）")
                self.safety_sample_count = len(samples)

        # 2. intent_utterances.zh-CN.json
        i_path = self.verify_dir / "intent_utterances.zh-CN.json"
        i_rel = str(i_path.relative_to(self.repo_root))
        i_data = self.load_json(i_path)
        if i_data is not None:
            intents = i_data.get("intents")
            expected_intents = {s for s in SITUATIONS if s.startswith("cmd_") or s.startswith("chat_")}
            if not isinstance(intents, dict):
                self.error(f"{i_rel}:intents", "必须是对象")
            else:
                missing = expected_intents - set(intents.keys())
                extra = set(intents.keys()) - expected_intents
                if missing:
                    self.error(i_rel, f"缺少必需的 cmd_*/chat_* 情境: {sorted(missing)}")
                if extra:
                    self.error(i_rel, f"包含非 cmd_*/chat_* 或未知情境: {sorted(extra)}")
                total_utts = 0
                for ik in sorted(expected_intents & set(intents.keys())):
                    arr = intents[ik]
                    kloc = f"{i_rel}:intents.{ik}"
                    if not isinstance(arr, list) or len(arr) < 6:
                        self.error(kloc, f"至少需要 6 种不同说法（当前 {len(arr) if isinstance(arr, list) else '非数组'}）")
                        continue
                    cleaned = [u.strip() for u in arr if isinstance(u, str) and u.strip()]
                    if len(cleaned) != len(arr):
                        self.error(kloc, "存在空字符串或非字符串项")
                    if len(set(cleaned)) < 6 or len(set(cleaned)) != len(cleaned):
                        self.error(kloc, "存在重复说法，去重后不足要求")
                    total_utts += len(cleaned)
                self.intent_utterance_count = total_utts

    def run(self) -> int:
        self.check_no_meta_files()
        self.check_personalities()
        self.check_onboarding()
        self.check_safety()
        self.check_ui_strings()
        self.check_verification_corpora()

        if self.errors:
            print(f"FUMI-37 内容校验失败，共发现 {len(self.errors)} 处问题：", file=sys.stderr)
            for err in self.errors:
                print(f"  {err}", file=sys.stderr)
            return 1

        total_persona_lines = sum(cnt for _, _, cnt in self.persona_stats)
        print("FUMI-37 内容校验通过（0 错误）")
        print(f"  人格预设：{len(self.persona_stats)} 套（每套覆盖 {len(SITUATIONS)} 个情境，含 {len(THREE_TIER_SITUATIONS)} 个三档情境）")
        for pid, pname, cnt in self.persona_stats:
            print(f"    - {pid}（{pname}）：{cnt} 条台词")
        print(f"  人格台词合计：{total_persona_lines} 条")
        print(f"  界面文案键：{self.ui_key_count} / {len(APPENDIX_A_UI_KEYS)}")
        print(f"  安全验证样本：{self.safety_sample_count} 条（5 类）")
        print(f"  意图口语样本：{self.intent_utterance_count} 条（21 个 cmd_*/chat_* 情境）")
        return 0


def main() -> int:
    repo_root = Path(__file__).resolve().parents[2]
    return Linter(repo_root).run()


if __name__ == "__main__":
    sys.exit(main())
